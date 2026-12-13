using System;
using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Microsoft.Win32;
using Environment = System.Environment;

namespace twodog;

/// <summary>Controls how a desktop host handles incoming URI activations when another instance is already running.</summary>
public enum UriActivationMode
{
    /// <summary>
    /// Hands <c>--open-uri</c> activations to an already-running instance over a per-user named pipe, and listens
    /// for later activations when this launch starts.
    /// </summary>
    ReuseRunningInstance,

    /// <summary>
    /// Handles <c>--open-uri</c> in this process without forwarding to or listening for other instances.
    /// </summary>
    NewInstance,
}

public partial class Engine
{
    private const int MaxUriPipeBytes = 64 * 1024;
    private const int UriPipeConnectTimeoutMs = 250;
    private const int UriPipeIoTimeoutMs = 2000;
    private const int UriPipeAckTimeoutMs = 5000;
    private const int UriPipeCloseWaitTimeoutMs = 500;
    private const int WindowsErrorNoData = unchecked((int)0x800700E8);
    private const int AsfwAny = -1;
    private const int SwRestore = 9;

    private static readonly object UriListenerSync = new();
    private static UriPipeListener? _uriListener;
    private static bool _uriProcessExitHooked;
    private static int _pendingUriFocus;

    /// <summary>Raised synchronously on the thread that dispatches the URI.</summary>
    public static event Action<Uri>? UriOpened;

    /// <summary>Delivers an absolute URI for the expected scheme. Preserves its original string.</summary>
    public static bool DispatchUri(string scheme, string value)
    {
        if (!TryCreateSchemeUri(scheme, value, out var uri))
            return false;

        UriOpened?.Invoke(uri);
        return true;
    }

    /// <summary>
    /// Handles URI startup and optionally registers an unpackaged Windows host on non-headless launches.
    /// Registration is best effort. An explicit <c>--register-uri</c> always replaces the handler and exits.
    /// </summary>
    public static bool PrepareUriStartup(
        string scheme,
        ref string[] args,
        bool registerOnStartup,
        UriActivationMode mode = UriActivationMode.ReuseRunningInstance)
    {
        if (!PrepareUriStartup(scheme, ref args, mode)) return false;

        // Packaged hosts declare the protocol in their manifest.
        if (registerOnStartup && OperatingSystem.IsWindows() && !IsHeadlessArgs(args))
        {
            const int AppModelErrorNoPackage = 15700;
            uint length = 0;
            if (GetCurrentPackageFullName(ref length, 0) == AppModelErrorNoPackage)
                TryRegisterUriScheme(scheme);
        }
        return true;
    }

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern int GetCurrentPackageFullName(ref uint length, nint packageFullName);

    /// <summary>Handles desktop URI startup switches. Continue normal startup only when true is returned.</summary>
    /// <param name="scheme">Expected URI scheme (without colon or slashes).</param>
    /// <param name="args">Command-line arguments; consumed when handling <c>--open-uri</c>.</param>
    /// <param name="mode">
    /// Whether <c>--open-uri</c> activations are handed off to an already-running instance (default) or handled in a
    /// new instance.
    /// </param>
    public static bool PrepareUriStartup(
        string scheme,
        ref string[] args,
        UriActivationMode mode = UriActivationMode.ReuseRunningInstance)
    {
        if (!Uri.CheckSchemeName(scheme))
            throw new ArgumentException("Expected a URI scheme name.", nameof(scheme));
        ArgumentNullException.ThrowIfNull(args);
        if (mode is not (UriActivationMode.ReuseRunningInstance or UriActivationMode.NewInstance))
            throw new ArgumentOutOfRangeException(nameof(mode));

        if (args is ["--register-uri"])
        {
            if (!OperatingSystem.IsWindows())
                throw new PlatformNotSupportedException("Automatic URI registration requires Windows.");
            if (UriHostExecutable() is not { } executable)
                throw new InvalidOperationException("Run the published host executable to register its URI scheme.");
            RegisterUriScheme(scheme, executable);
            return false;
        }

        if (args is not ["--open-uri", ..])
        {
            if (mode == UriActivationMode.ReuseRunningInstance && SupportsUriPipe() && !IsHeadlessArgs(args))
                TryStartUriListener(scheme);
            return true;
        }

        if (args.Length != 2 || !TryCreateSchemeUri(scheme, args[1], out var uri))
            return false;

        var startedListener = false;
        if (mode == UriActivationMode.ReuseRunningInstance && SupportsUriPipe())
        {
            if (TryHandOffUri(scheme, uri.OriginalString))
                return false;

            // Claim the pipe before dispatching locally; if another launch just won the race, hand off to it.
            startedListener = TryStartUriListener(scheme);
            if (!startedListener && TryHandOffUri(scheme, uri.OriginalString))
                return false;
        }

        try
        {
            UriOpened?.Invoke(uri);
        }
        catch
        {
            if (startedListener) StopUriListener();
            throw;
        }

        args = [];
        return true;
    }

    /// <summary>Stops listening for URI handoffs started by <see cref="PrepareUriStartup(string, ref string[], UriActivationMode)"/>.</summary>
    public static void StopUriListener()
    {
        UriPipeListener? listener;
        lock (UriListenerSync)
        {
            listener = _uriListener;
            _uriListener = null;
            Volatile.Write(ref _pendingUriFocus, 0);
        }

        listener?.Dispose();
    }

    private static bool TryCreateSchemeUri(string scheme, string value, out Uri uri)
    {
        if (Uri.TryCreate(value, UriKind.Absolute, out var parsed) &&
            string.Equals(parsed.Scheme, scheme, StringComparison.OrdinalIgnoreCase))
        {
            uri = parsed;
            return true;
        }

        uri = null!;
        return false;
    }

    private static bool SupportsUriPipe() =>
        OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS();

    internal static bool IsHeadlessArgs(string[] args)
    {
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--headless")
                return true;
            if (args[i] == "--display-driver" && i + 1 < args.Length &&
                string.Equals(args[i + 1], "headless", StringComparison.OrdinalIgnoreCase))
                return true;
            if (string.Equals(args[i], "--display-driver=headless", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    internal static bool HasHiddenWindowArg(string[] args)
    {
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--hidden-window")
                return true;
        }
        return false;
    }

    internal static nint TryGetEmbedOwnerHandle(string[] args)
    {
        if (!OperatingSystem.IsWindows()) return 0;
        for (var i = 0; i < args.Length; i++)
        {
            string? value = null;
            if (args[i] == "--wid" && i + 1 < args.Length)
                value = args[i + 1];
            else if (args[i].StartsWith("--wid=", StringComparison.Ordinal))
                value = args[i]["--wid=".Length..];

            if (value is not null && long.TryParse(value, CultureInfo.InvariantCulture, out var handle) && handle != 0)
                return (nint)handle;
        }
        return 0;
    }

    internal static string UriPipeName(string scheme)
    {
        var normalized = scheme.ToLowerInvariant();
        var user = OperatingSystem.IsWindows()
            ? $"{Environment.UserDomainName}\0{Environment.UserName}".ToLowerInvariant()
            : Environment.UserName;
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{user}\0{normalized}"));
        return "2dog-uri-" + Convert.ToHexString(hash.AsSpan(0, 10)).ToLowerInvariant();
    }

    private static NamedPipeServerStream CreateUriServerPipe(string pipeName) =>
        new(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

    private static bool TryHandOffUri(string scheme, string value)
    {
        var payload = Encoding.UTF8.GetBytes(value);
        if (payload.Length == 0 || payload.Length > MaxUriPipeBytes)
            return false;

        try
        {
            using var pipe = new NamedPipeClientStream(
                ".",
                UriPipeName(scheme),
                PipeDirection.InOut,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            pipe.Connect(UriPipeConnectTimeoutMs);

            using var ioCts = new CancellationTokenSource(UriPipeIoTimeoutMs);
            var pidBytes = new byte[4];
            pipe.ReadExactlyAsync(pidBytes, ioCts.Token).AsTask().GetAwaiter().GetResult();
            var serverPid = BinaryPrimitives.ReadInt32LittleEndian(pidBytes);

            // Windows only allows the newly launched foreground process to pass activation to the running host.
            if (OperatingSystem.IsWindows())
                AllowSetForegroundWindow(serverPid > 0 ? serverPid : AsfwAny);

            var message = new byte[4 + payload.Length];
            BinaryPrimitives.WriteInt32LittleEndian(message, payload.Length);
            payload.CopyTo(message, 4);
            pipe.WriteAsync(message, ioCts.Token).AsTask().GetAwaiter().GetResult();
            pipe.FlushAsync(ioCts.Token).GetAwaiter().GetResult();

            using var ackCts = new CancellationTokenSource(UriPipeAckTimeoutMs);
            var ack = new byte[1];
            pipe.ReadExactlyAsync(ack, ackCts.Token).AsTask().GetAwaiter().GetResult();
            return ack[0] == 1;
        }
        catch (Exception error) when (error is IOException or EndOfStreamException or TimeoutException or
                                      UnauthorizedAccessException or OperationCanceledException or
                                      PlatformNotSupportedException)
        {
            return false;
        }
    }

    private static bool TryStartUriListener(string scheme)
    {
        var normalized = scheme.ToLowerInvariant();
        var pipeName = UriPipeName(normalized);
        UriPipeListener? previous = null;

        lock (UriListenerSync)
        {
            if (_uriListener is { } existing)
            {
                if (string.Equals(existing.Scheme, normalized, StringComparison.Ordinal))
                    return false;
                previous = existing;
                _uriListener = null;
            }
        }

        previous?.Dispose();

        NamedPipeServerStream pipe;
        try
        {
            pipe = CreateUriServerPipe(pipeName);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or
                                      PlatformNotSupportedException)
        {
            return false;
        }

        var listener = new UriPipeListener(normalized, pipeName, pipe);
        lock (UriListenerSync)
        {
            if (_uriListener is not null)
            {
                listener.Dispose();
                return string.Equals(_uriListener.Scheme, normalized, StringComparison.Ordinal);
            }

            _uriListener = listener;
            if (!_uriProcessExitHooked)
            {
                _uriProcessExitHooked = true;
                AppDomain.CurrentDomain.ProcessExit += OnProcessExitStopUriListener;
            }
        }

        listener.Start();
        return true;
    }

    private static void OnProcessExitStopUriListener(object? sender, EventArgs e) => StopUriListener();

    private void TryFocusWindowForUriActivation()
    {
        if (OperatingSystem.IsBrowser() || _suppressUriWindowFocus)
            return;
        if (Volatile.Read(ref _pendingUriFocus) == 0 || Interlocked.Exchange(ref _pendingUriFocus, 0) == 0)
            return;

        if (OperatingSystem.IsWindows() && _embedOwnerWindowHandle != 0)
        {
            if (IsIconic(_embedOwnerWindowHandle))
                ShowWindow(_embedOwnerWindowHandle, SwRestore);
            SetForegroundWindow(_embedOwnerWindowHandle);
            return;
        }

        if (string.Equals(DisplayServer.GetName(), "headless", StringComparison.OrdinalIgnoreCase))
            return;

        if (OperatingSystem.IsWindows())
        {
            var hwnd = (nint)DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle);
            if (hwnd != 0 && IsIconic(hwnd))
                ShowWindow(hwnd, SwRestore);
        }
        else if (DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Minimized)
        {
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
        }

        Tree.Root.GrabFocus();
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(int dwProcessId);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(nint hWnd);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(nint hWnd, int nCmdShow);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(nint hWnd);

    private sealed class UriPipeListener(string scheme, string pipeName, NamedPipeServerStream initialPipe) : IDisposable
    {
        private readonly CancellationTokenSource _cts = new();
        private readonly object _disposeSync = new();
        private NamedPipeServerStream? _initialPipe = initialPipe;
        private Thread? _thread;
        private bool _disposed;

        public string Scheme { get; } = scheme;

        public void Start()
        {
            lock (_disposeSync)
            {
                if (_disposed || _thread is not null) return;
                var pipe = _initialPipe!;
                _initialPipe = null;
                // Dedicated background thread avoids thread-pool starvation delaying pipe reset between handoffs.
                _thread = new Thread(() => Run(pipe))
                {
                    IsBackground = true,
                    Name = "2dog URI Listener",
                };
                _thread.Start();
            }
        }

        private void Run(NamedPipeServerStream pipe)
        {
            var ct = _cts.Token;
            try
            {
                while (!ct.IsCancellationRequested)
                {
                    try
                    {
                        pipe.WaitForConnectionAsync(ct).GetAwaiter().GetResult();
                    }
                    catch (IOException error) when (OperatingSystem.IsWindows() && error.HResult == WindowsErrorNoData)
                    {
                        pipe.Dispose();
                        pipe = CreateUriServerPipe(pipeName);
                        continue;
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested)
                    {
                        break;
                    }
                    catch (Exception error) when (!ct.IsCancellationRequested)
                    {
                        Console.Error.WriteLine($"{nameof(Engine)}: URI pipe listener stopped: {error.Message}");
                        break;
                    }

                    HandleConnection(pipe, ct);

                    // Always reset the server end before the next accept, even if IsConnected flipped false on client EOF.
                    try
                    {
                        pipe.Disconnect();
                    }
                    catch (Exception error) when (error is IOException or InvalidOperationException)
                    {
                        pipe.Dispose();
                        if (ct.IsCancellationRequested) return;
                        pipe = CreateUriServerPipe(pipeName);
                    }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
            catch (Exception error) when (!ct.IsCancellationRequested)
            {
                Console.Error.WriteLine($"{nameof(Engine)}: URI pipe listener stopped: {error.Message}");
            }
            finally
            {
                pipe.Dispose();
            }
        }

        private void HandleConnection(NamedPipeServerStream pipe, CancellationToken ct)
        {
            try
            {
                using var ioCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                ioCts.CancelAfter(UriPipeIoTimeoutMs);

                var header = new byte[4];
                BinaryPrimitives.WriteInt32LittleEndian(header, Environment.ProcessId);
                pipe.WriteAsync(header, ioCts.Token).AsTask().GetAwaiter().GetResult();
                pipe.FlushAsync(ioCts.Token).GetAwaiter().GetResult();

                pipe.ReadExactlyAsync(header, ioCts.Token).AsTask().GetAwaiter().GetResult();
                var length = BinaryPrimitives.ReadInt32LittleEndian(header);
                if (length <= 0 || length > MaxUriPipeBytes)
                {
                    WriteAckAndWaitForClose(pipe, accepted: false, ct);
                    return;
                }

                var payload = new byte[length];
                pipe.ReadExactlyAsync(payload, ioCts.Token).AsTask().GetAwaiter().GetResult();
                var rawUri = Encoding.UTF8.GetString(payload);

                if (!TryCreateSchemeUri(Scheme, rawUri, out var uri))
                {
                    WriteAckAndWaitForClose(pipe, accepted: false, ct);
                    return;
                }

                DispatchFromListener(uri);
                Volatile.Write(ref _pendingUriFocus, 1);
                WriteAckAndWaitForClose(pipe, accepted: true, ct);
            }
            catch (Exception error) when (error is IOException or EndOfStreamException or OperationCanceledException)
            {
                // Disconnected, malformed, or timed-out client; keep listening for later activations.
            }
        }

        private static void DispatchFromListener(Uri uri)
        {
            if (UriOpened is not { } handlers)
                return;

            foreach (Action<Uri> handler in handlers.GetInvocationList())
            {
                try
                {
                    handler(uri);
                }
                catch (Exception error)
                {
                    Console.Error.WriteLine($"{nameof(Engine)}: {nameof(UriOpened)} handler failed: {error}");
                }
            }
        }

        private static void WriteAckAndWaitForClose(NamedPipeServerStream pipe, bool accepted, CancellationToken ct)
        {
            using var closeCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            closeCts.CancelAfter(UriPipeCloseWaitTimeoutMs);
            var ack = new byte[] { accepted ? (byte)1 : (byte)0 };
            pipe.WriteAsync(ack, closeCts.Token).AsTask().GetAwaiter().GetResult();
            pipe.FlushAsync(closeCts.Token).GetAwaiter().GetResult();

            // Wait for the client to read the ACK and close before DisconnectNamedPipe discards unread bytes.
            var eof = new byte[1];
            try { _ = pipe.ReadAsync(eof, closeCts.Token).AsTask().GetAwaiter().GetResult(); }
            catch (Exception error) when (error is IOException or OperationCanceledException) { }
        }

        public void Dispose()
        {
            Thread? thread;
            NamedPipeServerStream? unstarted;
            lock (_disposeSync)
            {
                if (_disposed) return;
                _disposed = true;
                thread = _thread;
                unstarted = _initialPipe;
                _initialPipe = null;
            }

            _cts.Cancel();
            unstarted?.Dispose();
            if (thread is not null && Environment.CurrentManagedThreadId != thread.ManagedThreadId)
                thread.Join(TimeSpan.FromSeconds(2));

            _cts.Dispose();
        }
    }

    private static string? UriHostExecutable()
    {
        var path = Environment.ProcessPath;
        return string.Equals(Path.GetFileName(path), "dotnet.exe", StringComparison.OrdinalIgnoreCase) ? null : path;
    }

    private static string UriCommand(string executable) => $"\"{executable}\" --open-uri \"%1\"";

    /// <summary>Registers the running Windows host for a private URI scheme. Repairs missing copies of the same host.</summary>
    /// <returns>True when this host is registered. False for an unavailable host, a scheme conflict or denied access.</returns>
    /// <exception cref="ArgumentException">The scheme name is invalid.</exception>
    public static bool TryRegisterUriScheme(string scheme)
    {
        if (!Uri.CheckSchemeName(scheme))
            throw new ArgumentException("Expected a URI scheme name.", nameof(scheme));
        if (!OperatingSystem.IsWindows() || UriHostExecutable() is not { } executable)
            return false;

        try
        {
            // ClassesRoot includes machine registrations that a per-user write would shadow.
            using var existing = Registry.ClassesRoot.OpenSubKey(scheme);
            if (existing is not null)
            {
                using var command = existing.OpenSubKey(@"shell\open\command");
                if (existing.GetValue("URL Protocol") is not string || command?.GetValue("") is not string value)
                    return false;
                if (string.Equals(value, UriCommand(executable), StringComparison.OrdinalIgnoreCase))
                    return true;

                return TryRepairUriCommand(scheme, executable, value);
            }

            RegisterUriScheme(scheme, executable);
            return true;
        }
        catch (Exception error) when (error is UnauthorizedAccessException or SecurityException or IOException)
        {
            return false;
        }
    }

    [SupportedOSPlatform("windows")]
    private static bool TryRepairUriCommand(string scheme, string executable, string value)
    {
        // Only repair our own per-user command for a missing copy of the same host.
        if (value.Split('"') is not ["", var path, " --open-uri ", "%1", ""] ||
            !Path.IsPathFullyQualified(path) || path[1] != ':' ||
            !string.Equals(Path.GetFileName(path), Path.GetFileName(executable), StringComparison.OrdinalIgnoreCase))
            return false;

        // File.Exists also returns false for access errors. Leave inaccessible registrations alone.
        try
        {
            File.GetAttributes(path);
            return false;
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            using var protocol = Registry.CurrentUser.OpenSubKey(@"Software\Classes\" + scheme);
            if (protocol?.GetValue("URL Protocol") is not string) return false;
            using var command = protocol.OpenSubKey(@"shell\open\command", writable: true);
            if (command?.GetValue("") as string != value) return false;
            command.SetValue("", UriCommand(executable));
            return true;
        }
    }

    /// <summary>Registers a desktop executable to receive --open-uri and the URL for the current Windows user.</summary>
    [SupportedOSPlatform("windows")]
    public static void RegisterUriScheme(string scheme, string executablePath)
    {
        if (!Uri.CheckSchemeName(scheme))
            throw new ArgumentException("Expected a URI scheme name.", nameof(scheme));
        if (!Path.IsPathFullyQualified(executablePath) || !File.Exists(executablePath))
            throw new ArgumentException("Expected the absolute path of an installed executable.", nameof(executablePath));

        using var protocol = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + scheme);
        protocol.SetValue("", "URL:" + scheme);
        protocol.SetValue("URL Protocol", "");
        using var command = protocol.CreateSubKey(@"shell\open\command");
        command.SetValue("", UriCommand(executablePath));
    }
}
