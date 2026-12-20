using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using Godot.NativeInterop;

namespace twodog;

/// <summary>
/// Registers this load context's GodotPlugins with libgodot via set_load_from_executable_fn, so GDMono uses the
/// host's runtime and never falls back to hostfxr (which boots a second runtime under self-contained hosts).
/// NativeAOT and single-file hosts register twodog's built-in <see cref="NativeAotPlugins"/> entry point instead.
/// </summary>
internal static unsafe class HostedGodotPlugins
{
    private static nint _initializeFromEngine;
    private static nint _wrappedInitializer;

    /// <summary>Registers this context's GodotPlugins.Main.InitializeFromEngine with the
    /// given libgodot module. Must run before the engine instance is created.</summary>
    internal static void Register(nint moduleHandle)
    {
        // Constant under NativeAOT, so ILC drops the GodotPlugins.dll loader. Single-file bundles have no assembly
        // files on disk (empty Location) for GodotPlugins or GDMono's project assembly lookup.
        if (_initializeFromEngine == 0)
        {
            _initializeFromEngine = RuntimeFeature.IsDynamicCodeSupported && !IsSingleFileBundle()
                && !(AppContext.TryGetSwitch("2dog.EmbeddedPlugins", out var embedded) && embedded)
                ? LoadGodotPluginsInitializer()
                : NativeAotPlugins.InitializeFromEngineFunction;
            _wrappedInitializer = (nint)(delegate* unmanaged<nint, Godot.NativeInterop.godot_bool, nint, nint, nint, int, Godot.NativeInterop.godot_bool>)&InitializeFromEngineWrapper;
        }

        var setLoadFromExecutable = (delegate* unmanaged<nint, void>)NativeLibrary.GetExport(
            moduleHandle, "set_load_from_executable_fn");
        setLoadFromExecutable((nint)(delegate* unmanaged<nint>)&LoadFromExecutable);
    }

    [UnmanagedCallersOnly]
    private static nint LoadFromExecutable() => _wrappedInitializer;

    [UnmanagedCallersOnly]
    private static Godot.NativeInterop.godot_bool InitializeFromEngineWrapper(
        nint godotDllHandle, Godot.NativeInterop.godot_bool editorHint,
        nint pluginsCallbacks, nint managedCallbacks, nint unmanagedCallbacks, int unmanagedCallbacksSize)
    {
        try
        {
            var inner = (delegate* unmanaged<nint, Godot.NativeInterop.godot_bool, nint, nint, nint, int, Godot.NativeInterop.godot_bool>)_initializeFromEngine;
            var ok = inner(godotDllHandle, editorHint, pluginsCallbacks, managedCallbacks, unmanagedCallbacks, unmanagedCallbacksSize);
            if (ok.ToBool() && !editorHint.ToBool())
                Engine.RegisterCompiledGdScriptAssemblies();
            return ok;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return godot_bool.False;
        }
    }

    // Android loads GodotPlugins by name from its assembly store, whatever Location reports.
    private static bool IsSingleFileBundle() =>
        !OperatingSystem.IsAndroid() && typeof(HostedGodotPlugins).Assembly.Location.Length == 0;

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Desktop hosts load GodotPlugins from the untrimmed output layout (AssemblyDependencyResolver " +
                        "needs deps.json); Android loads it by name.")]
    [UnconditionalSuppressMessage("Trimming", "IL2075",
        Justification = "GodotPlugins.Main.InitializeFromEngine is preserved: desktop deployments ship GodotPlugins.dll " +
                        "untrimmed, and 2dog.android roots GodotPlugins whole in trimmed Android builds.")]
    private static nint LoadGodotPluginsInitializer()
    {
        var alc = AssemblyLoadContext.GetLoadContext(typeof(HostedGodotPlugins).Assembly)
                  ?? AssemblyLoadContext.Default;
        var assembly = OperatingSystem.IsAndroid()
            ? alc.LoadFromAssemblyName(new AssemblyName("GodotPlugins"))
            : alc.LoadFromAssemblyPath(FindGodotPluginsPath());
        var method = assembly.GetType("GodotPlugins.Main", throwOnError: true)!
                         .GetMethod("InitializeFromEngine", BindingFlags.NonPublic | BindingFlags.Static)
                     ?? throw new MissingMethodException("GodotPlugins.Main", "InitializeFromEngine");
        // The pointer is only native-callable for [UnmanagedCallersOnly] methods; a contract
        // drift in GodotPlugins must fail managed here, not as a native ABI crash later.
        if (method.GetCustomAttribute<UnmanagedCallersOnlyAttribute>() is null)
            throw new InvalidOperationException(
                "TwoDog: GodotPlugins.Main.InitializeFromEngine is not [UnmanagedCallersOnly] - the " +
                "GodotPlugins.dll found does not match this engine's hosted-mode contract.");
        return method.MethodHandle.GetFunctionPointer();
    }

    private static string FindGodotPluginsPath()
    {
        // Same order as Engine.ConfigureGodotSharpDir: flat next to twodog.dll (release/debug), then the editor's
        // GodotSharp/Api/Debug (folder name fixed upstream regardless of build config).
        var envDir = Environment.GetEnvironmentVariable("GODOTSHARP_DIR");
        if (!string.IsNullOrEmpty(envDir) && File.Exists(Path.Combine(envDir, "GodotPlugins.dll")))
            return Path.Combine(envDir, "GodotPlugins.dll");

        string?[] baseDirs = [Path.GetDirectoryName(typeof(HostedGodotPlugins).Assembly.Location), AppContext.BaseDirectory];
        foreach (var baseDir in baseDirs)
        {
            if (string.IsNullOrEmpty(baseDir)) continue;
            var flat = Path.Combine(baseDir, "GodotPlugins.dll");
            if (File.Exists(flat)) return flat;
            var nested = Path.Combine(baseDir, "GodotSharp", "Api", "Debug", "GodotPlugins.dll");
            if (File.Exists(nested)) return nested;
        }

        throw new FileNotFoundException(
            "TwoDog: GodotPlugins.dll not found (probed GODOTSHARP_DIR, the twodog assembly directory, and " +
            "GodotSharp/Api/Debug). Hosted engine instances need the GodotPlugins layout the 2dog.engine " +
            "package copies to the output directory.");
    }
}
