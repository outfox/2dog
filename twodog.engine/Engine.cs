using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using twodog.pck;

namespace twodog;

/// <summary>Configures and owns an embedded Godot instance.</summary>
public partial class Engine : IDisposable, IAsyncDisposable
{
    private enum LifecycleState
    {
        Created,
        Starting,
        Running,
        Stopping,
        Stopped,
        Disposed
    }

    private static readonly object ProcessSync = new();
    private static IntPtr _godotInstancePtr = IntPtr.Zero;
    private static bool _destroyingInstance;
    private readonly string _project;
    private readonly string[] _args;
    private readonly string? _projectPath;
    private readonly bool _suppressUriWindowFocus;
    private readonly nint _embedOwnerWindowHandle;

    // Only the Engine that started the process-wide instance may destroy it: disposing one whose Start()
    // failed or never ran must not tear down another Engine's instance.
    private readonly object _sync = new();
    private readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private LifecycleState _state;
    private IntPtr _ownedInstancePtr;
    private GodotInstance? _godotInstance;
    private bool _startedLifetime;
    private bool _disposeRequested;
    private bool _iterationActive;
    private bool _runActive;
    private bool _teardownStarted;
    private bool _exitNotified;
    private int _ownerThreadId;
    private SynchronizationContext? _hostSynchronizationContext;
    private IDisposable? _errorCapture;
    private WindowsLifecycleTrace? _lifecycleTrace;
    private EditorScriptDocs? _editorScriptDocs;

    /// <summary>Creates an engine and resolves its content when no path is supplied.</summary>
    /// <param name="project">Label passed as Godot's first argument.</param>
    /// <param name="path">Project directory; null = desktop auto-resolves content, browser loads the web pack.</param>
    /// <param name="args">Additional arguments passed to Godot.</param>
    public Engine(string project, string? path = null, params string[] args)
    {
        _project = project;
        var startupArgs = args ?? [];
        _args = startupArgs;
        _suppressUriWindowFocus = IsHeadlessArgs(startupArgs) || HasHiddenWindowArg(startupArgs);
        _embedOwnerWindowHandle = TryGetEmbedOwnerHandle(startupArgs);

        if (path is null && !System.OperatingSystem.IsBrowser())
            path = ResolveContent();
        _projectPath = string.IsNullOrEmpty(path) ? null : Path.GetFullPath(path);
    }

    static Engine()
    {
        if (OperatingSystem.IsBrowser())
            WebExceptionDiagnostics.Install();
    }

    /// <summary>The running engine's scene tree. Throws unless the engine is running.</summary>
    public SceneTree Tree
    {
        get
        {
            EnsureRunning();
            return Godot.Engine.Singleton.GetMainLoop() as SceneTree ??
                   throw new NullReferenceException($"{nameof(Engine)}: Failed to get SceneTree.");
        }
    }

    /// <summary>
    /// Hosted mode: exact libgodot file for this load context, bypassing variant probing. When set, Start() also
    /// routes GodotPlugins through this context instead of the engine's hostfxr default-ALC load.
    /// </summary>
    public string? NativePath { get; init; }

    /// <summary>
    /// Preferred directory for the project's C# assembly (exported as GODOT_PROJECT_ASSEMBLY_DIR). Defaults to
    /// AppContext.BaseDirectory; hosted programs living elsewhere set it. Process-global, read during boot.
    /// </summary>
    public string? ProjectAssemblyDir { get; init; }

    /// <summary>
    /// How long Start() waits for the process-wide boot lock. Matches the hosting layer's boot-gate timeout:
    /// generous enough for a debug-native first boot on a loaded CI runner, exceeded only when a boot is stuck.
    /// </summary>
    public TimeSpan BootLockTimeout { get; init; } = TimeSpan.FromSeconds(120);

    /// <summary>
    /// Collects every error and warning Godot reports into <see cref="Errors"/>, from before the instance is created
    /// until it is destroyed. Test fixtures enable it; nothing drains the log otherwise. Not supported on browser.
    /// </summary>
    public bool CaptureErrors { get; init; }

    /// <summary>Errors and warnings Godot reported while this engine ran; empty unless <see cref="CaptureErrors"/> is set.</summary>
    public GodotErrorLog Errors { get; } = new();

    /// <summary>
    /// Name of the process-wide mutex serializing engine boots; public so hosts and tests can contend on it.
    /// </summary>
    public static string BootLockName => ProcessBootLock.Name;

    /// <summary>Full path of the libgodot this load context actually loaded, when known.</summary>
    public static string? LoadedNativePath => LibGodotLoader.LoadedLibraryPath;

    /// <summary>2dog package version (the engine assembly's version, e.g. 4.7.1.68).</summary>
    public static Version Version { get; } = typeof(Engine).Assembly.GetName().Version ?? new Version(0, 0);

    /// <summary>Completes after native destruction and synchronous Exited handlers when this engine started.</summary>
    public Task Completion => _completion.Task;

    /// <summary>Raised after this engine's native instance has been destroyed.</summary>
    public event Action? Exited;

    /// <summary>Begins shutting the engine down; returns before native destruction completes.</summary>
    public void Dispose()
    {
        BeginDispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>Shuts the engine down and awaits <see cref="Completion"/>.</summary>
    public async ValueTask DisposeAsync()
    {
        BeginDispose();
        await Completion.ConfigureAwait(false);
        GC.SuppressFinalize(this);
    }

    private void BeginDispose()
    {
        bool destroy;
        lock (_sync)
        {
            if (_state == LifecycleState.Disposed || _disposeRequested) return;
            EnsureOwnerThread();
            _disposeRequested = true;
            // Game callbacks can dispose their host during Start() or Update().
            // Never free the native engine while its stack is still executing.
            if (_state == LifecycleState.Starting || _iterationActive || _teardownStarted) return;
            destroy = _state is LifecycleState.Running or LifecycleState.Stopping;
            _state = destroy ? LifecycleState.Stopping : LifecycleState.Disposed;
        }

        if (!destroy)
        {
            CompleteExit();
            return;
        }

        BeginStartedInstanceDisposal();
    }

    private void BeginStartedInstanceDisposal()
    {
        if (OperatingSystem.IsBrowser())
        {
            try
            {
                WebHost.BeginShutdown(DestroyOwnedInstance);
            }
            catch
            {
                WebHost.ResetMainLoop();
                DestroyOwnedInstance();
                throw;
            }
            return;
        }

        DestroyOwnedInstance();
    }

    /// <summary>Starts Godot and returns a borrowed wrapper owned by this Engine.</summary>
    /// <exception cref="InvalidOperationException">Godot initialization failed; see the native output for the cause.</exception>
    public GodotInstance Start() => Start(loadMainScene: true);

    /// <summary>Starts Godot, optionally leaving the root window empty for a host that supplies its own scenes.</summary>
    public GodotInstance Start(bool loadMainScene)
    {
        GodotInstance instance;
        bool disposeAfterStart;
        lock (_sync)
        {
            if (_state != LifecycleState.Created)
                throw new InvalidOperationException($"{nameof(Engine)}: Start() may only be called once.");
            // Godot's own view controller creates and drives the iOS engine (2dog.ios), like the Android Activity.
            if (OperatingSystem.IsIOS() || OperatingSystem.IsAndroid())
                throw new PlatformNotSupportedException(
                    $"{nameof(Engine)}: on {(OperatingSystem.IsIOS() ? "iOS" : "Android")} the platform host owns the engine; " +
                    "register the runtime with " + (OperatingSystem.IsIOS() ? "IosHost" : "AndroidHost") + " instead of calling Start().");
            _ownerThreadId = System.Environment.CurrentManagedThreadId;
            _hostSynchronizationContext = SynchronizationContext.Current;
            _state = LifecycleState.Starting;

            try
            {
                if (OperatingSystem.IsBrowser())
                {
                    if (!WebHost.HasPluginsInitializer)
                        throw new InvalidOperationException(
                            $"{nameof(Engine)}: On browser, call {nameof(RegisterWebPluginsInitializer)}() with " +
                            "the game assembly's plugins-initializer pointer, TwoDogWebBoot.PluginsInitializer(), " +
                            "before Start(). 2dog.godotsharp generates TwoDogWebBoot into a game project that " +
                            "allows unsafe code.");
                    ThrowIfInstanceRunning();
                    instance = StartCore(loadMainScene);
                }
                else
                {
                    using (ProcessBootLock.Acquire(BootLockTimeout))
                    {
                        ThrowIfInstanceRunning();
                        ConfigureGodotSharpDir(ProjectAssemblyDir);
                        instance = StartCore(loadMainScene);
                    }
                }
            }
            catch
            {
                if (OperatingSystem.IsBrowser() && _ownedInstancePtr != IntPtr.Zero)
                {
                    _state = LifecycleState.Stopping;
                    BeginStartedInstanceDisposal();
                }
                else
                {
                    DestroyOwnedInstance();
                }
                throw;
            }

            disposeAfterStart = _disposeRequested;
            _state = disposeAfterStart ? LifecycleState.Disposed : LifecycleState.Running;
        }

        if (disposeAfterStart)
        {
            BeginStartedInstanceDisposal();
            throw new ObjectDisposedException(nameof(Engine), "The engine was disposed while Start() was in progress.");
        }

        return instance;
    }

    private void ThrowIfInstanceRunning()
    {
        lock (ProcessSync)
        {
            if (_godotInstancePtr != IntPtr.Zero || _destroyingInstance)
                throw new InvalidOperationException(
                    $"{nameof(Engine)}: A Godot instance is already running or shutting down. Only one instance " +
                    "may exist at a time - await the previous Engine.Completion before starting a new one.");
        }
    }

    private GodotInstance StartCore(bool loadMainScene)
    {
        if (NativePath is { } nativePath)
        {
            if (OperatingSystem.IsBrowser())
                throw new PlatformNotSupportedException(
                    $"{nameof(Engine)}: {nameof(NativePath)} is not applicable on browser (statically linked).");
            var module = LibGodotLoader.LoadExact(nativePath);
            HostedGodotPlugins.Register(module);
        }
        else if (!OperatingSystem.IsBrowser())
        {
            // Register unconditionally: gd_mono's hostfxr fallback boots a second runtime under
            // self-contained hosts and needs a machine-wide .NET install.
            HostedGodotPlugins.Register(LibGodotLoader.EnsureLoaded());
        }

        // Single-file bundles unpack GDExtension libraries next to libgodot, where the fork's loader also looks.
        if (Path.GetDirectoryName(LibGodotLoader.LoadedLibraryPath) is { Length: > 0 } nativeDir)
            NativeEnvironment.SetVariable("GODOT_GDEXTENSION_DIR", nativeDir);

        if (CaptureErrors)
        {
            if (OperatingSystem.IsBrowser())
                throw new PlatformNotSupportedException($"{nameof(Engine)}: {nameof(CaptureErrors)} is not supported on browser.");
            _errorCapture = Errors.Register();
        }

        Console.WriteLine($"{nameof(Engine)}: 2dog {Version}, starting Godot instance...");

        // Prepare arguments for Godot. The project path was made absolute at
        // construction, so CWD movement between then and now cannot redirect it.
        var enableGdScriptJit = !OperatingSystem.IsBrowser() && ResolveGDScriptJit();
        var godotArgs = BuildGodotArgs(_project, _projectPath, _args, enableGdScriptJit);

        // Create a Godot instance via P/Invoke (without starting)
        var instancePtr = CreateGodotInstance(godotArgs.ToArray(), loadMainScene);

        if (instancePtr == IntPtr.Zero)
            throw new InvalidOperationException(
                $"{nameof(Engine)}: Godot initialization failed. Check the preceding native output for the cause, " +
                "including unsupported rendering settings or invalid arguments.");

        var instanceConflict = false;
        lock (ProcessSync)
        {
            instanceConflict = _godotInstancePtr != IntPtr.Zero || _destroyingInstance;
            if (!instanceConflict) _godotInstancePtr = instancePtr;
        }
        if (instanceConflict)
        {
            LibGodot.libgodot_destroy_godot_instance(instancePtr);
            throw new InvalidOperationException($"{nameof(Engine)}: A Godot instance is already running or shutting down.");
        }
        lock (_sync) _ownedInstancePtr = instancePtr;

        Console.WriteLine($"{nameof(Engine)}: Godot instance created successfully!");

        // Call start() using our minimal binding
        if (!LibGodot.CallGodotInstanceStart(instancePtr))
        {
            Console.Error.WriteLine("Error starting Godot instance");
            throw new InvalidOperationException($"{nameof(Engine)}: Error starting Godot instance. Check the preceding native output for the cause.");
        }

        // Get the GodotInstance object from the native pointer
        var godotInstance = LibGodot.GetGodotInstanceFromPtr(instancePtr);
        if (godotInstance == null)
        {
            Console.Error.WriteLine($"{nameof(Engine)}: Failed to get GodotInstance from pointer");
            throw new InvalidOperationException($"{nameof(Engine)}: Failed to get GodotInstance from pointer.");
        }

        Console.WriteLine($"{nameof(Engine)}: Godot started successfully!");
        lock (_sync)
        {
            _godotInstance = godotInstance;
            _startedLifetime = true;
        }
        _lifecycleTrace = WindowsLifecycleTrace.TryStart();
        _editorScriptDocs = EditorScriptDocs.TryInstall();
        X11EventQueue.Initialize();
        return godotInstance;
    }

    /// <summary>
    /// Controls whether assemblies tagged by <c>2dog.gdscript</c> are automatically registered with
    /// <c>Godot.Bridge.ScriptManagerBridge</c> during engine startup. Defaults to <see langword="true"/>.
    /// </summary>
    public static bool AutoRegisterCompiledGdScript { get; set; } = true;

    private static readonly List<Assembly> ExplicitCompiledGdScriptAssemblies = [];

    /// <summary>
    /// Registers an assembly containing compiled GDScript classes for startup binding without relying
    /// on runtime assembly scanning (recommended for NativeAOT and trimmed single-file hosts).
    /// </summary>
    public static void RegisterCompiledGdScriptAssembly(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        lock (ExplicitCompiledGdScriptAssemblies)
        {
            if (!ExplicitCompiledGdScriptAssemblies.Contains(assembly))
                ExplicitCompiledGdScriptAssemblies.Add(assembly);
        }
    }

    /// <summary>
    /// Registers any loaded assemblies containing compiled GDScript types with GodotSharp's
    /// ScriptManagerBridge before native engine startup so autoloads and the main scene resolve them.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Only assemblies explicitly tagged by 2dog.gdscript are registered via ScriptManagerBridge.")]
    internal static void RegisterCompiledGdScriptAssemblies()
    {
        if (!AutoRegisterCompiledGdScript)
            return;
        var seen = new HashSet<Assembly>();
        Assembly[] explicitList;
        lock (ExplicitCompiledGdScriptAssemblies)
            explicitList = ExplicitCompiledGdScriptAssemblies.ToArray();
        foreach (var asm in explicitList)
            TryRegisterCompiledGdAssembly(asm, seen);

        try
        {
            var entry = Assembly.GetEntryAssembly();
            if (entry != null)
            {
                foreach (var asmName in entry.GetReferencedAssemblies())
                {
                    if (asmName.Name == null ||
                        asmName.Name.StartsWith("System.", StringComparison.Ordinal) ||
                        asmName.Name.StartsWith("Microsoft.", StringComparison.Ordinal) ||
                        asmName.Name.Equals("GodotSharp", StringComparison.Ordinal))
                        continue;
                    try
                    {
                        var asm = Assembly.Load(asmName);
                        TryRegisterCompiledGdAssembly(asm, seen);
                    }
                    catch
                    {
                        // Optional or platform-specific reference.
                    }
                }
            }
        }
        catch
        {
            // Under NativeAOT, GetReferencedAssemblies() is not supported; fall through to AppDomain/explicit list.
        }
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            TryRegisterCompiledGdAssembly(asm, seen);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "ScriptManagerBridge.LookupScriptsInAssembly reads AssemblyHasScriptsAttribute.")]
    private static void TryRegisterCompiledGdAssembly(Assembly asm, HashSet<Assembly> seen)
    {
        if (!seen.Add(asm)) return;
        foreach (var meta in asm.GetCustomAttributes<AssemblyMetadataAttribute>())
        {
            if (meta.Key == "2dog.gdscript.compiled" && meta.Value == "true")
            {
                Godot.Bridge.ScriptManagerBridge.LookupScriptsInAssembly(asm);
                break;
            }
        }
    }

    /// <summary>
    /// Points GODOTSHARP_DIR at GodotPlugins.dll (flat template layout, then editor's GodotSharp/Api/Debug) and
    /// GODOT_PROJECT_ASSEMBLY_DIR at the host output, whose game assembly matches the host config.
    /// </summary>
    internal static void ConfigureGodotSharpDir(string? projectAssemblyDir = null)
    {
        var baseDir = (projectAssemblyDir ?? AppContext.BaseDirectory)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (!string.IsNullOrEmpty(baseDir))
            NativeEnvironment.SetVariable("GODOT_PROJECT_ASSEMBLY_DIR", baseDir);

        // NativeAOT initializes without GodotPlugins.dll (NativeAotPlugins).
        if (!RuntimeFeature.IsDynamicCodeSupported) return;

        var assemblyDir = Path.GetDirectoryName(typeof(Engine).Assembly.Location);
        if (string.IsNullOrEmpty(assemblyDir)) return;

        var dir = assemblyDir;
        if (!File.Exists(Path.Combine(dir, "GodotPlugins.dll")))
        {
            dir = Path.Combine(assemblyDir, "GodotSharp", "Api", "Debug");
            if (!File.Exists(Path.Combine(dir, "GodotPlugins.dll"))) return;
        }

        NativeEnvironment.SetVariable("GODOTSHARP_DIR", dir);
    }

    /// <summary>
    /// Registers the game's <c>GodotPlugins.Game.Main.InitializeFromGameProject</c> pointer for browser hosts
    /// (<c>TwoDogWebBoot.PluginsInitializer()</c>, generated by 2dog.godotsharp). Call before <see cref="Start()"/>;
    /// throws on desktop.
    /// </summary>
    public static void RegisterWebPluginsInitializer(IntPtr initializer)
    {
        if (!OperatingSystem.IsBrowser())
            throw new PlatformNotSupportedException(
                $"{nameof(RegisterWebPluginsInitializer)} is only meaningful on browser (wasm) hosts.");
        WebHost.RegisterPluginsInitializer(initializer);
    }

    /// <summary>
    /// Browser only: whether Godot quitting also exits the wasm runtime (default false).
    /// Keeping the runtime alive supports sequential restarts: the instance is still destroyed
    /// and <see cref="Exited"/> raised, the page keeps running and a new <see cref="Engine"/> may be started -
    /// on a fresh canvas element (a browser reuses one WebGL context per element).
    /// </summary>
    public static bool WebExitRuntimeOnQuit
    {
        get => !OperatingSystem.IsBrowser() || WebHost.ExitRuntimeOnQuit;
        set
        {
            if (!OperatingSystem.IsBrowser())
                throw new PlatformNotSupportedException(
                    $"{nameof(WebExitRuntimeOnQuit)} is only meaningful on browser (wasm) hosts.");
            WebHost.ExitRuntimeOnQuit = value;
        }
    }

    /// <summary>
    /// Browser only: logs every thrown managed exception to the browser console, including exceptions that
    /// are later caught or stored in an unawaited task. Default false; enable before startup when diagnosing
    /// a runtime abort. Unhandled and unobserved task exceptions are always logged on browser.
    /// </summary>
    public static bool WebLogFirstChanceExceptions
    {
        get => OperatingSystem.IsBrowser() && WebExceptionDiagnostics.LogFirstChanceExceptions;
        set
        {
            if (!OperatingSystem.IsBrowser())
                throw new PlatformNotSupportedException(
                    $"{nameof(WebLogFirstChanceExceptions)} is only meaningful on browser (wasm) hosts.");
            WebExceptionDiagnostics.LogFirstChanceExceptions = value;
        }
    }

    /// <summary>
    /// Runs the main loop. Desktop: blocks until quit; dispose afterward. Browser: hands the loop to
    /// emscripten and returns immediately; async teardown destroys the instance on quit.
    /// </summary>
    /// <param name="perFrame">Optional callback invoked once per frame after the engine iteration.</param>
    public void Run(Action? perFrame = null)
    {
        EnsureRunning();
        if (_runActive || _iterationActive)
            throw new InvalidOperationException($"{nameof(Engine)}: The main loop is already running.");
        _runActive = true;

        if (OperatingSystem.IsBrowser())
        {
            try
            {
                WebHost.RunMainLoop(IterateCore, perFrame, DestroyOwnedInstance);
            }
            catch
            {
                _runActive = false;
                throw;
            }
            return;
        }

        try
        {
            while (!_disposeRequested && !IterateCore())
                perFrame?.Invoke();
        }
        finally
        {
            _runActive = false;
        }
    }

    /// <summary>Runs one engine frame. A false result means Godot quit or requested exit; dispose this Engine afterward.</summary>
    public bool Update() => UpdateCore(null);

#if GODOT4_8_OR_GREATER
    /// <summary>Runs one iteration using the host's elapsed seconds. Returns false when Godot requests exit.</summary>
    /// <remarks>Zero runs an idle pass. Physics uses fixed ticks up to the configured catch-up limit.</remarks>
    public bool Update(double deltaSeconds)
    {
        if (!double.IsFinite(deltaSeconds) || deltaSeconds < 0)
            throw new ArgumentOutOfRangeException(nameof(deltaSeconds), "Elapsed seconds must be finite and nonnegative.");
        return UpdateCore(deltaSeconds);
    }

    /// <inheritdoc cref="Update(double)"/>
    public bool Update(TimeSpan deltaTime) => Update(deltaTime.TotalSeconds);
#endif

    /// <summary>Runs one engine frame. A true result means Godot requested exit; dispose this Engine afterward.</summary>
    [Obsolete("Use Update() instead; it returns false when Godot quits, the inverse of Iteration().")]
    public bool Iteration() => !Update();

    private bool UpdateCore(double? deltaSeconds)
    {
        if (_runActive)
            throw new InvalidOperationException($"{nameof(Engine)}: Run() already owns the frame loop.");
        return !IterateCore(deltaSeconds);
    }

    private bool IterateCore() => IterateCore(null);

    private bool IterateCore(double? deltaSeconds)
    {
        GodotInstance instance;
        lock (_sync)
        {
            EnsureActiveStateLocked();
            if (_iterationActive)
                throw new InvalidOperationException($"{nameof(Engine)}: Update() cannot be called from an engine frame.");
            instance = _godotInstance!;
        }
        EnsureOwnedInstance();

        _iterationActive = true;
        _lifecycleTrace?.IterationStarted();
        try
        {
            bool quit;
#if GODOT4_8_OR_GREATER
            if (deltaSeconds is double seconds)
                quit = OperatingSystem.IsBrowser() ? WebHost.Iteration(seconds) : instance.IterationWithDelta(seconds);
            else
#endif
                quit = OperatingSystem.IsBrowser() ? WebHost.Iteration() : instance.Iteration();
            if (quit) _lifecycleTrace?.Log("quit-returned");
            else if (!_disposeRequested) TryFocusWindowForUriActivation();
            return quit || _disposeRequested;
        }
        finally
        {
            _lifecycleTrace?.IterationEnded();
            _iterationActive = false;
            if (_disposeRequested)
                BeginStartedInstanceDisposal();
        }
    }

    /// <summary>Requests a graceful quit. Repeated requests are harmless.</summary>
    public void RequestQuit()
    {
        lock (_sync)
        {
            if (_state is LifecycleState.Stopping or LifecycleState.Stopped or LifecycleState.Disposed) return;
            EnsureActiveStateLocked();
            _state = LifecycleState.Stopping;
        }

        try
        {
            _lifecycleTrace?.Log("quit-requested");
            RequestQuitCore();
        }
        catch
        {
            lock (_sync)
            {
                if (_state == LifecycleState.Stopping) _state = LifecycleState.Running;
            }
            throw;
        }
    }

    private void RequestQuitCore() => TreeForOwnedInstance().Quit();

    private SceneTree TreeForOwnedInstance()
    {
        IntPtr owned;
        lock (_sync)
            owned = _ownedInstancePtr;
        if (owned == IntPtr.Zero || owned != GetCurrentInstancePtr())
            throw new InvalidOperationException($"{nameof(Engine)}: This engine no longer owns the running instance.");
        return Godot.Engine.Singleton.GetMainLoop() as SceneTree ??
               throw new NullReferenceException($"{nameof(Engine)}: Failed to get SceneTree.");
    }

    private void EnsureRunning()
    {
        lock (_sync) EnsureActiveStateLocked();
        EnsureOwnedInstance();
    }

    private void EnsureActiveStateLocked()
    {
        EnsureOwnerThread();
        if (_state is not (LifecycleState.Running or LifecycleState.Stopping) ||
            _ownedInstancePtr == IntPtr.Zero || _godotInstance is null)
            throw new InvalidOperationException(
                $"{nameof(Engine)}: Start() must succeed and this engine must own the active instance.");
    }

    private void EnsureOwnerThread()
    {
        if (_ownerThreadId != 0 && !Completion.IsCompleted &&
            _ownerThreadId != System.Environment.CurrentManagedThreadId)
            throw new InvalidOperationException($"{nameof(Engine)}: Lifecycle calls must run on the thread that called Start().");
    }

    private void EnsureOwnedInstance()
    {
        IntPtr owned;
        lock (_sync) owned = _ownedInstancePtr;
        if (owned == IntPtr.Zero || owned != GetCurrentInstancePtr())
            throw new InvalidOperationException($"{nameof(Engine)}: This engine no longer owns the active instance.");
    }

    private static IntPtr GetCurrentInstancePtr()
    {
        lock (ProcessSync) return _godotInstancePtr;
    }

    private void DestroyOwnedInstance()
    {
        IntPtr instancePtr;
        lock (_sync)
        {
            if (_teardownStarted) return;
            _teardownStarted = true;
            instancePtr = _ownedInstancePtr;
            _ownedInstancePtr = IntPtr.Zero;
            _godotInstance = null;
            _state = _disposeRequested ? LifecycleState.Disposed : LifecycleState.Stopped;
        }

        var destroy = false;
        if (instancePtr != IntPtr.Zero)
        {
            lock (ProcessSync)
            {
                if (_godotInstancePtr == instancePtr)
                {
                    _destroyingInstance = true;
                    destroy = true;
                }
            }
        }

        if (destroy)
        {
            try
            {
                Interlocked.Exchange(ref _lifecycleTrace, null)?.Dispose();
                Interlocked.Exchange(ref _editorScriptDocs, null)?.Dispose();
                LibGodot.libgodot_destroy_godot_instance(instancePtr);
                Console.WriteLine($"{nameof(Engine)}: Godot instance destroyed.");
            }
            catch (Exception e)
            {
                RestoreHostSynchronizationContext();
                _completion.TrySetException(e);
                throw;
            }
            finally
            {
                lock (ProcessSync)
                {
                    if (_godotInstancePtr == instancePtr) _godotInstancePtr = IntPtr.Zero;
                    _destroyingInstance = false;
                }
                StopErrorCapture();
            }
        }
        StopErrorCapture();
        CompleteExit();
    }

    private void StopErrorCapture() => Interlocked.Exchange(ref _errorCapture, null)?.Dispose();

    private void CompleteExit()
    {
        lock (_sync)
        {
            if (_exitNotified || _completion.Task.IsCompleted) return;
            _exitNotified = true;
        }
        RestoreHostSynchronizationContext();
        try
        {
            if (!_startedLifetime || Exited is not { } exited) return;
            foreach (Action handler in exited.GetInvocationList())
            {
                try
                {
                    handler();
                }
                catch (Exception e)
                {
                    Console.Error.WriteLine($"{nameof(Engine)}: {nameof(Exited)} handler failed: {e}");
                }
            }
        }
        finally
        {
            _completion.TrySetResult();
        }
    }

    private void RestoreHostSynchronizationContext()
    {
        // Godot installs a context backed by its frame loop. Once that loop is gone,
        // host awaits and exit callbacks must not keep posting to its abandoned queue.
        if (_ownerThreadId == System.Environment.CurrentManagedThreadId &&
            SynchronizationContext.Current is GodotSynchronizationContext)
            SynchronizationContext.SetSynchronizationContext(_hostSynchronizationContext);
    }

    /// <summary>
    /// Resolves the Godot project directory from <c>[AssemblyMetadata("GodotProjectDir", "...")]</c> on loaded
    /// assemblies; the 2dog package emits it from the <c>&lt;GodotProjectDir&gt;</c> MSBuild property.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// Thrown when no loaded assembly has the <c>GodotProjectDir</c> metadata attribute.
    /// </exception>
    public static string ResolveProjectDir()
    {
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            foreach (var dir in AssemblyMetadata.Values(assembly, "GodotProjectDir"))
                return dir;
        }

        throw new InvalidOperationException(
            "GodotProjectDir not found. Set <GodotProjectDir> in your .csproj to the " +
            "path of the directory containing project.godot (relative to the .csproj).");
    }

    /// <summary>
    /// Resolves the <see cref="Engine"/> path argument: null when the engine auto-loads a published pck (exe-adjacent
    /// &lt;host&gt;.pck, a pack embedded in the executable, or Contents/Resources/&lt;host&gt;.pck of a macOS .app),
    /// otherwise <see cref="ResolveProjectDir"/> (source build).
    /// </summary>
    /// <exception cref="InvalidOperationException">No published pck and no GodotProjectDir metadata.</exception>
    public static string? ResolveContent()
    {
        if (System.Environment.ProcessPath is { Length: > 0 } exePath && HasPublishedPack(exePath))
            return null;
        return ResolveProjectDir();
    }

    // Both names Godot probes: extensionless Linux/macOS executables such as MyGame.2dog export MyGame.2dog.pck.
    private static bool HasPublishedPack(string exePath)
    {
        var dir = Path.GetDirectoryName(exePath)!;
        foreach (var pck in (ReadOnlySpan<string>)
                 [Path.GetFileNameWithoutExtension(exePath) + ".pck", Path.GetFileName(exePath) + ".pck"])
        {
            if (File.Exists(Path.Combine(dir, pck)) ||
                (OperatingSystem.IsMacOS() && File.Exists(Path.Combine(dir, "..", "Resources", pck))))
                return true;
        }

        return EmbeddedPack.Contains(exePath);
    }

    internal static List<string> BuildGodotArgs(
        string project, string? projectPath, string[] args, bool enableGdScriptJit)
    {
        List<string> godotArgs = [project];
        if (projectPath is { } path)
        {
            godotArgs.Add("--path");
            godotArgs.Add(path);
        }

        if (enableGdScriptJit && !HasGodotArg(args, "--jit"))
            godotArgs.Add("--jit");

        godotArgs.AddRange(args);
        return godotArgs;
    }

    internal static bool HasGodotArg(string[] args, string flag)
    {
        foreach (var arg in args)
        {
            if (arg is "--" or "++")
                return false;
            if (arg == flag)
                return true;
        }
        return false;
    }

    internal static bool ResolveGDScriptJit()
    {
        // Entry assembly wins; under dotnet test it has no metadata, so fall back to scanning loaded assemblies.
        if (Assembly.GetEntryAssembly() is { } entry && MetadataGDScriptJit(entry) is { } declared)
            return declared;

        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (MetadataGDScriptJit(assembly) is { } found)
                return found;
        }

        return false;
    }

    internal static bool? MetadataGDScriptJit(Assembly assembly)
    {
        foreach (var value in AssemblyMetadata.Values(assembly, "TwoDogGDScriptJIT"))
        {
            if (string.Equals(value, "true", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(value, "false", StringComparison.OrdinalIgnoreCase)) return false;
        }

        return null;
    }

    private static unsafe IntPtr CreateGodotInstance(string[] args, bool loadMainScene)
    {
        // Manual UTF-8 argv marshalling: the P/Invoke must stay fully
        // blittable for browser-wasm (see note in LibGodot.cs).
        var argv = new nint[args.Length];
        try
        {
            for (var i = 0; i < args.Length; i++)
                argv[i] = Marshal.StringToCoTaskMemUTF8(args[i]);

            fixed (nint* argvPtr = argv)
            {
                var initCallback = loadMainScene
                    ? (nint)(delegate* unmanaged<nint, nint, GDExtensionInitialization*, byte>)&LibGodot.InitCallback
                    : (nint)(delegate* unmanaged<nint, nint, GDExtensionInitialization*, byte>)&LibGodot.FixtureInitCallback;
                return LibGodot.libgodot_create_godot_instance(
                    args.Length,
                    argvPtr,
                    initCallback
                );
            }
        }
        finally
        {
            foreach (var ptr in argv)
                Marshal.FreeCoTaskMem(ptr);
        }
    }
}
