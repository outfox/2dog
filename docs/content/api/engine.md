---
title: twodog.Engine
description: "API reference for configuring and running an embedded Godot instance with twodog.Engine, registering custom URI schemes, and handling incoming links."
tagline: "Learn how to configure, start and run Godot from your own .NET code."
---

# `twodog.Engine`

Configures, starts, and owns one embedded Godot instance.

```csharp
public class Engine : IDisposable, IAsyncDisposable
```

**Package:** `2dog.engine`  
**Namespace:** `twodog`

## Constructor

```csharp
public Engine(string project, string? path = null, params string[] args)
```

| Parameter | Description |
|-----------|-------------|
| `project` | Label passed as Godot's first argument (not a content path) |
| `path`    | Directory containing `project.godot`; omit for automatic content resolution |
| `args`    | Additional Godot command-line arguments, passed unchanged |

When `path` is `null`, desktop hosts call [`ResolveContent()`](#resolvecontent) and browser hosts load the web pack. Relative paths resolve against the working directory at construction time.

## Properties

### `CaptureErrors` and `Errors`

```csharp
public bool CaptureErrors { get; init; }
public GodotErrorLog Errors { get; }
```

Set `CaptureErrors = true` before `Start()` to collect native Godot errors and warnings in `Errors` (`twodog.GodotErrorLog`). Defaults to `false`. Enabling it in a browser throws `PlatformNotSupportedException` from `Start()`. [Testing fixtures](/api/fixture-base#errors) enable it automatically.

### `Tree`

```csharp
public SceneTree Tree { get; }
```

Returns the active scene tree while the engine is running.

### `NativePath`

```csharp
public string? NativePath { get; init; }
```

Loads an exact desktop `libgodot` file instead of probing packaged variants. Leave unset in normal hosts; setting it in a browser throws `PlatformNotSupportedException` from `Start()`.

### `ProjectAssemblyDir`

```csharp
public string? ProjectAssemblyDir { get; init; }
```

Preferred directory for the game's C# assembly. Defaults to `AppContext.BaseDirectory`; set it only in custom isolated hosts.

### `Completion`

```csharp
public Task Completion { get; }
```

Completes when this `Engine` reaches a terminal state, after native destruction and synchronous `Exited` handlers return (without awaiting async work they start). Shutdown restores the host `SynchronizationContext` before `Exited` fires so host awaits do not depend on Godot's stopped loop.

## Static properties

### `LoadedNativePath`

```csharp
public static string? LoadedNativePath { get; }
```

Full path of the loaded desktop `libgodot`, when known.

### `WebExitRuntimeOnQuit`

```csharp
public static bool WebExitRuntimeOnQuit { get; set; }
```

Browser only (desktop setter throws `PlatformNotSupportedException`). Defaults to `false`: quitting destroys Godot while keeping .NET alive for sequential restarts. Set `true` in standalone pages to exit the WebAssembly runtime on quit. Browser restarts need a fresh canvas and host configuration before `Start()`; [`GodotView`](/hosts/blazor) handles both automatically.

### `WebLogFirstChanceExceptions`

```csharp
public static bool WebLogFirstChanceExceptions { get; set; }
```

Browser only (desktop setter throws `PlatformNotSupportedException`). Defaults to `false`. Set `true` before startup to log every thrown managed exception (including caught and unawaited-task exceptions) to the browser console; reset afterwards due to overhead. Unhandled and unobserved task exceptions are always logged in a browser (unobserved ones after GC).

## Events

### `Exited`

```csharp
public event Action? Exited;
```

Fires once after a started instance is destroyed. Disposing before `Start()` completes `Completion` without raising `Exited`.

## Methods

### `Start`

```csharp
public GodotInstance Start()
```

Starts Godot and `run/main_scene`, returning a borrowed [`GodotInstance`](/api/godot-instance) handle owned by `Engine` (do not dispose it).

Throws `PlatformNotSupportedException` on Android/iOS (the platform host owns the engine; register via `AndroidHost` or `IosHost`) or in a browser when `CaptureErrors` or `NativePath` is set. Throws `InvalidOperationException` if called twice, if another instance in the load context has not reached `Completion`, if native initialization fails, or in a browser before [`RegisterWebPluginsInitializer()`](#registerwebpluginsinitializer) is called.

### `Update`

```csharp
public bool Update()
public bool Update(double deltaSeconds)
public bool Update(TimeSpan deltaTime)
```

Runs one main-loop frame; returns `true` while running and `false` once Godot quits or requests exit (dispose the engine afterwards). Throws `InvalidOperationException` if called recursively or while `Run()` owns the loop.

On the 4.8 line, pass finite, nonnegative elapsed seconds or a `TimeSpan` (e.g. `(now - previous) / (double)Stopwatch.Frequency`) to drive a frame from the host clock. Zero still runs one idle pass. Physics consumes fixed ticks up to `Godot.Engine.MaxPhysicsStepsPerFrame`, discards excess whole ticks, and keeps the remainder for interpolation; idle and draw use the full scaled interval. This overload bypasses automatic pacing and delta smoothing; call `Update()` to resume Godot's clock. On browser WebGPU, the automatic loop paces against `rendering/rendering_device/vsync/frame_queue_size` while an explicit delta advances immediately; see [WebGPU](/configuration/new-tricks/webgpu).

### `Iteration`

```csharp
[Obsolete]
public bool Iteration()
```

Deprecated; use `Update()`. Returns `true` when Godot requests exit (the inverse of `Update()`).

### `RequestQuit`

```csharp
public void RequestQuit()
```

Requests a graceful quit. Repeated calls are harmless.

### `Run`

```csharp
public void Run(Action? perFrame = null)
```

Runs the main loop after `Start()`. On desktop, blocks until exit and calls `perFrame` after each completed frame that did not request exit. In a browser, registers the Emscripten main loop and returns immediately.

### `Dispose` and `DisposeAsync`

```csharp
public void Dispose()
public ValueTask DisposeAsync()
```

`Dispose()` destroys the instance synchronously on desktop, or requests shutdown and returns before teardown in a browser. Prefer `DisposeAsync()` in browser hosts to await `Completion`. Calling either from a game callback defers teardown until the native frame returns; do not block synchronously on `Completion` inside that callback.

### `ResolveContent`

```csharp
public static string? ResolveContent()
```

Returns `null` when Godot auto-loads a published pack (an executable-adjacent `.pck`, an [embedded pack](/configuration#pack-inside-the-app), or a macOS `.app` `Contents/Resources` pack); otherwise returns [`ResolveProjectDir()`](#resolveprojectdir). Throws `InvalidOperationException` if neither a published pack nor `GodotProjectDir` metadata is found.

### `ResolveProjectDir`

```csharp
public static string ResolveProjectDir()
```

Returns the absolute `GodotProjectDir` embedded in loaded assembly metadata, or throws `InvalidOperationException` when absent.

### `RegisterWebPluginsInitializer`

```csharp
public static void RegisterWebPluginsInitializer(IntPtr initializer)
```

Browser only (throws `PlatformNotSupportedException` on desktop). Call before `Start()` with `TwoDogWebBoot.PluginsInitializer()`, generated into the game assembly by `2dog.godotsharp`.

## URI schemes

Static members for registering a URI scheme (such as `mygame`, without colon or slashes) and handling links such as `mygame://level/2?mode=coop#spawn` before an engine starts. See [URI Schemes](/configuration/new-tricks/uri-schemas#custom-hosts).

### `UriOpened`

```csharp
public static event Action<Uri>? UriOpened;
```

Runs synchronously on the thread calling `DispatchUri`. Subscribe before processing startup arguments; read `uri.OriginalString` for the exact link text and buffer it if handling needs a loaded scene.

### `DispatchUri`

```csharp
public static bool DispatchUri(string scheme, string value)
```

Call from a native URI activation callback. If `value` parses as an absolute URI matching `scheme` case-insensitively, raises `UriOpened` and returns `true` (even with no subscribers); otherwise returns `false`.

### `PrepareUriStartup`

```csharp
public static bool PrepareUriStartup(
    string scheme,
    ref string[] args,
    UriActivationMode mode = UriActivationMode.ReuseRunningInstance)
```

Call before passing desktop startup arguments to Godot; continue startup only when it returns `true`. Throws `ArgumentException` for an invalid scheme and `ArgumentOutOfRangeException` for an unknown `mode`.

| `UriActivationMode` | Behavior |
|---------------------|----------|
| `ReuseRunningInstance` (default) | Hands `--open-uri <uri>` to an already-running instance for `scheme` over a per-user named pipe, brings the running window forward, and returns `false` so the second launch exits. When no instance is running (or on normal non-headless launches), starts listening for later links before returning `true`. |
| `NewInstance` | Skips pipe handoff and listening; every `--open-uri <uri>` launch starts its own instance. |

| Arguments | Behavior | Returns |
|-----------|----------|---------|
| `--register-uri` alone | Registers the running Windows host via `RegisterUriScheme`. | `false` |
| `--open-uri <uri>` (handed off) | Forwards the URI to the running instance (in `ReuseRunningInstance` mode) so it raises `UriOpened` and comes to the foreground. | `false` |
| `--open-uri <uri>` (local launch) | Dispatches a valid matching URI, starts the listener if `ReuseRunningInstance`, and replaces `args` with an empty array. | `true` |
| `--open-uri` with invalid/mismatched/missing URI or extra args | Leaves `args` untouched and skips handoff and dispatch. | `false` |
| Other arguments | Starts the listener if `ReuseRunningInstance` and not headless (`--headless` or `--display-driver headless`); passes `args` through unchanged. | `true` |

`--register-uri` throws `PlatformNotSupportedException` outside Windows, or `InvalidOperationException` under `dotnet.exe` or if the host executable cannot be identified.

When a running instance receives a link over the pipe, `UriOpened` runs on the listener thread (keep handlers thread-safe) and `Engine.Update()` / `Engine.Run()` brings Godot's window (or a Windows `--wid` host window) to the foreground automatically. Hosts running Godot with `--hidden-window` (such as Avalonia or Qt) receive foreground permission on Windows and can activate their own window from `UriOpened`.

### `StopUriListener`

```csharp
public static void StopUriListener()
```

Stops the per-user named pipe listener started by `PrepareUriStartup`. Called automatically on process exit; call it earlier if your host does teardown work after closing its window and should no longer accept incoming links.

### `TryRegisterUriScheme`

```csharp
public static bool TryRegisterUriScheme(string scheme)
```

Registers the installed Windows host for the current user without elevation. Returns `true` on success or when already registered to this host; returns `false` on conflict (preserved), `dotnet.exe`/unavailable host, non-Windows, or registry/I/O failure. Throws `ArgumentException` for an invalid scheme.

### `RegisterUriScheme`

```csharp
public static void RegisterUriScheme(string scheme, string executablePath)
```

Windows-only installer helper that creates or replaces the current user's registration so Windows launches `executablePath` with `--open-uri <uri>`. Throws `ArgumentException` for an invalid scheme or missing/non-absolute path.

## Threading

Make lifecycle calls and access Godot objects only on the thread that called `Start()`. Calls from other threads throw `InvalidOperationException`; dispatch them to the engine thread.

## Example

```csharp
using Godot;
using Engine = twodog.Engine;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        using var engine = new Engine("MyGame", args: args);
        engine.Start();

        while (engine.Update())
        {
            // One frame has completed.
        }
    }
}
```

`args` accepts standard [Godot command-line arguments](https://docs.godotengine.org/en/stable/tutorials/editor/command_line_tutorial.html) (`--headless`, `--verbose`, `--rendering-driver opengl3`, `--audio-driver Dummy`). See [2dog (generic .NET)](/hosts/generic) to run and publish a desktop host.
