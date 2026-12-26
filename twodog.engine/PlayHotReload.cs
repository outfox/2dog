using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Runtime.Loader;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Environment = System.Environment;

[assembly: MetadataUpdateHandler(typeof(twodog.PlayHotReload))]

namespace twodog;

// Experimental. Only editor hosts launched under dotnet watch opt into this local relay.
internal sealed class PlayHotReload : IDisposable
{
    private const string Session = "TWODOG_PLAY_SESSION";
    private const PipeOptions Options = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;
    private const int MaxBytes = 32 * 1024 * 1024;
    private static PlayHotReload? _editor;
    private readonly CancellationTokenSource _stop = new();
    private readonly ConcurrentQueue<Delta> _pending = new();
    private readonly Assembly? _game;
    private readonly Guid _module;
    // Each player follows the same ordered updates from generation one, even if it connects mid-edit.
    private readonly TaskCompletionSource<Delta> _first = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private TaskCompletionSource<Delta> _next;
    private int _generation;
    private readonly int _parameters;
    private readonly int _attributes;
    private readonly Dictionary<EntityHandle, (ConstantTypeCode Type, byte[] Value)> _defaults = new();
    private readonly byte[]? _minimum;
    private int _blobOffset;

    private sealed record Delta(byte[] Metadata, byte[] IL, byte[] Pdb)
    {
        internal readonly TaskCompletionSource<Delta> Next = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private unsafe PlayHotReload(Assembly project, bool editor)
    {
        _module = project.ManifestModule.ModuleVersionId;
        // The editor must never keep the collectible project assembly alive.
        _game = editor ? null : project;
        if (editor && project.TryGetRawMetadata(out var data, out int length))
        {
            var baseline = new MetadataReader(data, length);
            _parameters = baseline.GetTableRowCount(TableIndex.Param);
            _attributes = baseline.CustomAttributes.Count;
            _blobOffset = baseline.GetHeapSize(HeapIndex.Blob);
            for (int i = 1; i <= baseline.GetTableRowCount(TableIndex.Constant); i++)
            {
                var constant = baseline.GetConstant(MetadataTokens.ConstantHandle(i));
                if (constant.Parent.Kind == HandleKind.Parameter)
                    _defaults.Add(constant.Parent, (constant.TypeCode, baseline.GetBlobBytes(constant.Value)));
            }
            foreach (var handle in baseline.GetAssemblyDefinition().GetDeclarativeSecurityAttributes())
            {
                var request = baseline.GetDeclarativeSecurityAttribute(handle);
                if (request.Action == DeclarativeSecurityAction.RequestMinimum)
                    _minimum = baseline.GetBlobBytes(request.PermissionSet);
            }
        }
        _next = _first;
    }

    internal static PlayHotReload? TryStart(string[] args)
    {
        if (OperatingSystem.IsBrowser() || !MetadataUpdater.IsSupported ||
            Environment.GetEnvironmentVariable("DOTNET_WATCH") != "1")
            return null;
        // The SDK freezes a thread that calls code an edit removed, like a stored lambda. Let the call throw instead.
        var (agent, freeze) = AgentField("_hotReloadExceptionCreateHandler");
        freeze?.SetValue(agent, null);
        if (Environment.GetEnvironmentVariable("TWODOG_PLAY_HOT_RELOAD") != "1") return null;

        bool editor = Godot.Engine.Singleton.IsEditorHint();
        var session = Environment.GetEnvironmentVariable(Session);
        int pid = Array.IndexOf(args, "--editor-pid");
        if (!editor && (pid < 0 || pid + 1 >= args.Length || session == null ||
            !session.StartsWith(args[pid + 1] + "-", StringComparison.Ordinal)))
            return null;

        string name = ProjectSettings.GetSetting("dotnet/project/assembly_name", "").AsString();
        var project = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a =>
            a.IsCollectible == editor && a.GetName().Name == name);
        if (project == null) return null;

        var relay = new PlayHotReload(project, editor);
        if (editor)
        {
            session = $"{Environment.ProcessId}-{Guid.NewGuid():N}";
            NativeEnvironment.SetVariable(Session, session);
            Volatile.Write(ref _editor, relay);
            AssemblyLoadContext.GetLoadContext(project)!.Unloading += relay.OnUnload;
            _ = relay.Listen(session, relay._stop.Token);
        }
        else
            _ = relay.Receive(session!, relay._stop.Token);
        return relay;
    }

    private void OnUnload(AssemblyLoadContext context) => StopEditor("The editor rebuilt the game.");

    private void StopEditor(string reason)
    {
        if (Interlocked.CompareExchange(ref _editor, null, this) != this) return;
        Console.WriteLine($"2dog: {reason} Restart the watch session to resume Play updates.");
        _stop.Cancel();
    }

    public void Dispose()
    {
        Interlocked.CompareExchange(ref _editor, null, this);
        _stop.Cancel();
        if (_game == null) NativeEnvironment.SetVariable(Session, "");
    }

    // Called by the SDK after applying a batch, before the next batch can modify its cache.
    public static void UpdateApplication(Type[]? types)
    {
        var editor = Volatile.Read(ref _editor);
        if (editor == null || types == null || !types.Any(t => t.Module.ModuleVersionId == editor._module))
            return;
        try { editor.Publish(); }
        catch (Exception ex) { editor.StopEditor(ex.Message); }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "Only used in untrimmed dotnet watch sessions.")]
    private static (object? Agent, FieldInfo? Field) AgentField(string name)
    {
        var handlers = typeof(AssemblyLoadContext).GetField("AssemblyLoad", BindingFlags.Static | BindingFlags.NonPublic)
            ?.GetValue(null) as Delegate;
        var agent = handlers?.GetInvocationList().Select(d => d.Target)
            .FirstOrDefault(a => a?.GetType().FullName == "Microsoft.DotNet.HotReload.HotReloadAgent"
                && a.GetType().Assembly.GetName().Name == "Microsoft.Extensions.DotNetDeltaApplier");
        return (agent, agent?.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance));
    }

    // The .NET 11 SDK exposes changed types but only its watch agent retains the actual delta bytes.
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "Only used in untrimmed dotnet watch sessions.")]
    private void Publish()
    {
        var (agent, field) = AgentField("_moduleUpdates");
        if (field?.GetValue(agent) is not IDictionary cache ||
            cache[_module] is not IList updates || updates.Count != _generation + 1)
            throw new InvalidOperationException("Unsupported SDK or missing update.");

        object item = updates[_generation]!;
        byte[] Bytes(string key) => item.GetType().GetProperty(key)?.GetValue(item) as byte[]
            ?? throw new InvalidDataException($"Missing {key}.");
        var delta = new Delta(Bytes("MetadataDelta"), Bytes("ILDelta"), Bytes("PdbDelta"));
        using var provider = MetadataReaderProvider.FromMetadataImage([..delta.Metadata]);
        var reader = provider.GetMetadataReader();
        foreach (var entry in reader.GetEditAndContinueLogEntries())
        {
            if (entry.Operation != EditAndContinueOperation.Default || !IsBodyEdit(entry.Handle))
                throw new InvalidOperationException($"The update changes the project structure ({entry.Operation}, {entry.Handle.Kind}).");
        }

        // Optional parameters can bring fresh Constant rows even when only the method body changed.
        for (int i = 1; i <= reader.GetTableRowCount(TableIndex.Constant); i++)
        {
            var constant = reader.GetConstant(MetadataTokens.ConstantHandle(i));
            int offset = MetadataTokens.GetHeapOffset(constant.Value) - _blobOffset;
            if (!_defaults.TryGetValue(constant.Parent, out var original) || constant.TypeCode != original.Type ||
                offset < 0 || !reader.GetBlobBytes(MetadataTokens.BlobHandle(offset)).AsSpan().SequenceEqual(original.Value))
                throw new InvalidOperationException("The update changes a default value.");
        }
        // Roslyn repeats the assembly's minimum permission request on every edit with AllowUnsafeBlocks.
        // Blob handles span all generations. Only accept the original request, byte for byte.
        foreach (var handle in reader.DeclarativeSecurityAttributes)
        {
            var request = reader.GetDeclarativeSecurityAttribute(handle);
            int offset = MetadataTokens.GetHeapOffset(request.PermissionSet) - _blobOffset;
            if (_minimum == null || request.Parent.Kind != HandleKind.AssemblyDefinition ||
                request.Action != DeclarativeSecurityAction.RequestMinimum || offset < 0 ||
                !reader.GetBlobBytes(MetadataTokens.BlobHandle(offset)).AsSpan().SequenceEqual(_minimum))
                throw new InvalidOperationException("The update changes declarative security.");
        }
        _blobOffset += reader.GetHeapSize(HeapIndex.Blob);
        _generation++;
        _next.SetResult(delta);
        _next = delta.Next;
    }

    // A changed method can repeat existing parameter and nullable attribute rows.
    private bool IsBodyEdit(EntityHandle handle) => handle.Kind switch
    {
        HandleKind.Parameter => MetadataTokens.GetRowNumber(handle) <= _parameters,
        HandleKind.CustomAttribute => MetadataTokens.GetRowNumber(handle) <= _attributes,
        HandleKind.MethodDefinition or HandleKind.StandaloneSignature or HandleKind.MemberReference or
            HandleKind.TypeReference or HandleKind.TypeSpecification or HandleKind.MethodSpecification or
            HandleKind.AssemblyReference or HandleKind.Constant or HandleKind.DeclarativeSecurityAttribute => true,
        _ => false,
    };

    private async Task Listen(string session, CancellationToken stop)
    {
        try
        {
            while (!stop.IsCancellationRequested)
            {
                var pipe = new NamedPipeServerStream(session, PipeDirection.InOut,
                    NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, Options);
                try { await pipe.WaitForConnectionAsync(stop).ConfigureAwait(false); }
                catch { pipe.Dispose(); throw; }
                _ = Send(pipe, stop);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception ex) { StopEditor($"Cannot serve Play updates. {ex.Message}"); }
    }

    private async Task Send(NamedPipeServerStream pipe, CancellationToken stop)
    {
        using var connection = pipe;
        try
        {
            await connection.WriteAsync(_module.ToByteArray(), stop).ConfigureAwait(false);
            var disconnected = connection.ReadAsync(new byte[1], stop).AsTask();
            for (var next = _first.Task; !stop.IsCancellationRequested;)
            {
                if (await Task.WhenAny(next, disconnected).ConfigureAwait(false) == disconnected)
                {
                    await disconnected.ConfigureAwait(false);
                    return;
                }
                var delta = await next.ConfigureAwait(false);
                foreach (var bytes in new[] { delta.Metadata, delta.IL, delta.Pdb })
                {
                    await connection.WriteAsync(BitConverter.GetBytes(bytes.Length), stop).ConfigureAwait(false);
                    await connection.WriteAsync(bytes, stop).ConfigureAwait(false);
                }
                next = delta.Next.Task;
            }
        }
        catch (IOException) { } // Stop can close the player during a write.
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
    }

    private async Task Receive(string session, CancellationToken stop)
    {
        using var pipe = new NamedPipeClientStream(".", session, PipeDirection.InOut, Options);
        async Task<byte[]> Read()
        {
            var size = new byte[4];
            await pipe.ReadExactlyAsync(size, stop).ConfigureAwait(false);
            int length = BitConverter.ToInt32(size);
            if (length < 0 || length > MaxBytes) throw new InvalidDataException("Invalid delta length.");
            var bytes = new byte[length];
            await pipe.ReadExactlyAsync(bytes, stop).ConfigureAwait(false);
            return bytes;
        }
        try
        {
            await pipe.ConnectAsync(3000, stop).ConfigureAwait(false);
            var id = new byte[16];
            await pipe.ReadExactlyAsync(id, stop).ConfigureAwait(false);
            if (new Guid(id) != _module) throw new InvalidDataException("The game was rebuilt. Restart dotnet watch.");
            while (!stop.IsCancellationRequested)
                _pending.Enqueue(new Delta(await Read().ConfigureAwait(false), await Read().ConfigureAwait(false),
                    await Read().ConfigureAwait(false)));
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (EndOfStreamException) { Console.WriteLine("2dog: Play updates ended. The game will keep running."); }
        catch (Exception ex) { Console.Error.WriteLine($"2dog: Play updates unavailable. {ex.Message}"); }
    }

    internal void ApplyPending()
    {
        if (_game == null || _stop.IsCancellationRequested || _pending.IsEmpty) return;
        try
        {
            while (_pending.TryDequeue(out var delta))
                MetadataUpdater.ApplyUpdate(_game, delta.Metadata, delta.IL, delta.Pdb);
            if (Godot.Engine.Singleton.GetMainLoop() is SceneTree tree)
                foreach (var item in tree.Root.FindChildren("*", "CanvasItem", true, false).OfType<CanvasItem>())
                    item.QueueRedraw();
        }
        catch (Exception ex)
        {
            _stop.Cancel();
            Console.Error.WriteLine($"2dog: Cannot apply Play update. Restart Play. {ex.Message}");
        }
    }
}
