---
title: twodog.Engine
description: "Use twodog.Engine to start Godot, advance frames and handle incoming links."
tagline: "Run Godot from your own C# entry point."
---

# `twodog.Engine`

Use `twodog.Engine` from the `2dog.engine` package to run Godot in your
.NET app. It owns one instance from startup until shutdown.

## Run a desktop game {#example}

Create the engine once, start it and call `Update()` for each frame.
When the player closes the window, `Update()` returns `false`. Leaving
the `using` scope releases the engine.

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

The [generic host](/hosts/generic) includes this loop. Pass standard
[Godot arguments](https://docs.godotengine.org/en/stable/tutorials/editor/command_line_tutorial.html)
through `args`. For example, use `--headless` to run without a display,
`--audio-driver Dummy` to silence audio or `--rendering-driver opengl3`
to select OpenGL.

If your app doesn't need to control individual frames, call
[`Run()`](#run) after `Start()`.

## Type declaration

```csharp
public class Engine : IDisposable, IAsyncDisposable
```

## Constructor

```csharp
public Engine(string project, string? path = null, params string[] args)
```

| Parameter | Description |
|-----------|-------------|
| `project` | Label passed as Godot's first argument (not a content path) |
| `path`    | Directory containing `project.godot`; omit for automatic content resolution |
| `args`    | Additional Godot command-line arguments, passed unchanged |

Omit `path` to let a desktop host call [`ResolveContent()`](#resolvecontent).
A browser host loads the web pack. Relative paths use the working
directory at the time you create the engine.

## Properties

### `CaptureErrors` and `Errors`

```csharp
public bool CaptureErrors { get; init; }
public GodotErrorLog Errors { get; }
```

Set `CaptureErrors` to `true` before `Start()` to collect Godot errors and
warnings in `Errors`. It defaults to `false`. [Test fixtures](/api/fixture-base#errors)
turn it on automatically.

Leave it off in browsers. Otherwise `Start()` throws `PlatformNotSupportedException`.

### `Tree`

```csharp
public SceneTree Tree { get; }
```

Returns the active scene tree while the engine is running.

### `NativePath`

```csharp
public string? NativePath { get; init; }
```

Leave this unset to use a packaged engine. On desktop, set it to the
exact `libgodot` file you want to load. Setting a path in a browser makes
`Start()` throw `PlatformNotSupportedException`.

### `ProjectAssemblyDir`

```csharp
public string? ProjectAssemblyDir { get; init; }
```

The engine looks for the game's C# assembly in `AppContext.BaseDirectory`
by default. Set this property if your isolated host loads it elsewhere.

### `Completion`

```csharp
public Task Completion { get; }
```

Await `Completion` before starting another instance. It finishes after
Godot destroys the native instance and synchronous `Exited` handlers
return. It doesn't wait for asynchronous work started by those handlers.

The engine restores the host's `SynchronizationContext` before `Exited`
fires, so your continuations can run after Godot stops.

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

Leave this at `false` to restart Godot without stopping .NET. A browser
restart needs a fresh canvas and host configuration before `Start()`.
[`GodotView`](/hosts/blazor) prepares both.

On a standalone page, set this to `true` to exit the WebAssembly runtime
when Godot quits. Setting it on desktop throws `PlatformNotSupportedException`.

### `WebLogFirstChanceExceptions`

```csharp
public static bool WebLogFirstChanceExceptions { get; set; }
```

To trace managed exceptions in the browser console, set this to `true`
before startup. It includes caught exceptions and exceptions in tasks
you haven't awaited. Restore the default (`false`) after debugging to
avoid the overhead.

Browsers always log unhandled exceptions. Unobserved task exceptions
appear after garbage collection. Setting this property on desktop throws
`PlatformNotSupportedException`.

## Events

### `Exited`

```csharp
public event Action? Exited;
```

The engine raises `Exited` once after destroying a running instance.
If you dispose the engine without calling `Start()`, the `Completion`
task finishes without an `Exited` event.

## Methods

### `Start`

```csharp
public GodotInstance Start()
public GodotInstance Start(bool loadMainScene)
```

Starts Godot and loads `run/main_scene` by default. Call
`Start(loadMainScene: false)` to supply scenes yourself. The returned
[`GodotInstance`](/api/godot-instance) belongs to `Engine`. Don't dispose
the handle yourself.

#### If startup fails

| Exception | What to check |
| --- | --- |
| `InvalidOperationException` | Call `Start()` once and wait for any previous engine's `Completion`. |
| `PlatformNotSupportedException` | Check which platform owns startup and which options you set. |

On desktop, `InvalidOperationException` can also mean native initialization
failed. In a browser, [register the plugin initializer](#registerwebpluginsinitializer)
before starting or you'll get `InvalidOperationException`. Setting
`CaptureErrors` or `NativePath` there causes `PlatformNotSupportedException`.

On Android and iOS, the platform owns the engine. Register through
`AndroidHost` or `IosHost`. Calling `Start()` directly throws
`PlatformNotSupportedException`.

### `Update`

```csharp
public bool Update()
public bool Update(double deltaSeconds)
public bool Update(TimeSpan deltaTime)
```

Call `Update()` to advance one frame using Godot's clock. It returns `true`
while the game is running. When it returns `false`, leave the loop and
dispose the engine.

A recursive call or a call while `Run()` owns the loop throws
`InvalidOperationException`.

#### Use the host's clock

Pass elapsed time as a `TimeSpan` or a finite, nonnegative number of
seconds. For example, to advance by one sixtieth of a second, call
`engine.Update(1.0 / 60.0)`. Zero still runs an idle pass.

An explicit interval bypasses frame pacing and delta smoothing. Call
`Update()` without arguments to resume Godot's clock.

::: details Physics ticks and frame pacing
Physics runs up to `Godot.Engine.MaxPhysicsStepsPerFrame` fixed ticks.
Godot drops additional whole ticks and keeps the fractional remainder
for interpolation. Idle processing and drawing use the full scaled
interval.

With [WebGPU](/configuration/new-tricks/webgpu) in a browser, the automatic
loop observes `rendering/rendering_device/vsync/frame_queue_size`.
An explicit interval advances immediately.
:::

### `Iteration`

```csharp
[Obsolete]
public bool Iteration()
```

Use `Update()` in new code. When replacing `Iteration()` in a loop,
change `while (!engine.Iteration())` to `while (engine.Update())`.
The two methods return opposite values on exit.

### `RequestQuit`

```csharp
public void RequestQuit()
```

Requests a graceful quit. Repeated calls are harmless.

### `Run`

```csharp
public void Run(Action? perFrame = null)
```

Call `Run()` after `Start()`. On desktop, it blocks until the game exits.
If you supply `perFrame`, the engine calls it after each frame unless
that frame requested exit.

In a browser, `Run()` registers the Emscripten main loop and returns
immediately.

### `Dispose` and `DisposeAsync`

```csharp
public void Dispose()
public ValueTask DisposeAsync()
```

On desktop, `Dispose()` destroys the instance before returning. In a
browser, `Dispose()` requests shutdown and returns early. Use
`await engine.DisposeAsync()` to wait for `Completion`.

Inside a game callback, either method defers destruction until the native
frame returns. Blocking on `Completion` inside that callback prevents the
frame from finishing.

### `ResolveContent`

```csharp
public static string? ResolveContent()
```

During development, returns [`ResolveProjectDir()`](#resolveprojectdir).
In a published app, `null` means Godot found a pack it can load itself.

Godot looks for a `.pck` beside the executable, an
[embedded pack](/configuration#pack-inside-the-app) or a pack in
`Contents/Resources` on macOS. If neither a pack nor `GodotProjectDir`
metadata exists, the method throws `InvalidOperationException`.

### `ResolveProjectDir`

```csharp
public static string ResolveProjectDir()
```

Returns the absolute path from the loaded assembly's `GodotProjectDir`
metadata. If the metadata is missing, it throws `InvalidOperationException`.

### `RegisterWebPluginsInitializer`

```csharp
public static void RegisterWebPluginsInitializer(IntPtr initializer)
```

In a browser, pass `TwoDogWebBoot.PluginsInitializer()` to this method
before `Start()`. The `2dog.godotsharp` package generates the initializer
in your game assembly. Calling this method on desktop throws
`PlatformNotSupportedException`.

## URI schemes

Use these static members before starting an engine to handle links like
`mygame://level/2?mode=coop#spawn`. Pass the scheme as `mygame`, without
the colon or slashes. For a working example, see
[URI Schemes](/configuration/new-tricks/uri-schemas#custom-hosts).

### `UriOpened`

```csharp
public static event Action<Uri>? UriOpened;
```

Subscribe before processing startup arguments. The handler runs on
the thread that calls `DispatchUri` and may run before the scene loads.
Queue the link if it needs the scene. Use `uri.OriginalString` to read
the exact link text.

### `DispatchUri`

```csharp
public static bool DispatchUri(string scheme, string value)
```

Call this method from a native URL callback. It returns `false` if
`value` isn't an absolute URI or the scheme doesn't match. The comparison
ignores case.

A matching URI raises `UriOpened` and returns `true` even if no one has
subscribed.

### `PrepareUriStartup`

```csharp
public static bool PrepareUriStartup(
    string scheme,
    ref string[] args,
    UriActivationMode mode = UriActivationMode.ReuseRunningInstance)

public static bool PrepareUriStartup(
    string scheme,
    ref string[] args,
    bool registerOnStartup,
    UriActivationMode mode = UriActivationMode.ReuseRunningInstance)
```

Call this before passing `args` to Godot. If it returns `false`, exit
the host. If it returns `true`, start Godot with the updated arguments.

The desktop templates pass `registerOnStartup: true` to attempt
[`TryRegisterUriScheme`](#tryregisterurischeme) when the host continues
startup on Windows. Registration failure leaves the game free to start.
Headless launches and packaged apps skip this step. Omitting the flag
keeps automatic registration off.

By default, `UriActivationMode.ReuseRunningInstance` forwards links over a
per-user named pipe. It starts a listener when the first instance runs.
Set `UriActivationMode.NewInstance` to open a separate process for each
link and skip the listener.

| Arguments | Result | Start Godot? |
| --- | --- | --- |
| `--open-uri <uri>` with a running listener | Forward the link and bring the window forward | No |
| `--open-uri <uri>` handled locally | Raise `UriOpened` and clear `args` | Yes |
| `--open-uri` with a missing or invalid link, wrong scheme or extra arguments | Leave `args` unchanged | No |
| `--register-uri` alone | Replace the current user's registration with the running Windows executable | No |
| Other arguments | Keep the arguments intact | Yes |

Headless launches with `--headless` or `--display-driver headless` skip the
listener. An invalid scheme throws `ArgumentException`. An unknown `mode`
throws `ArgumentOutOfRangeException`.

#### Receiving a link while the game is running

The pipe listener raises `UriOpened` on its own thread. Queue game changes
for the engine thread. `Update()` or `Run()` brings the Godot window forward,
including a Windows host window specified with `--wid`.

On Windows, hosts using `--hidden-window`, such as Avalonia and Qt, receive
permission to bring their own window forward. Arrange for the UI thread
to activate it when `UriOpened` fires.

#### Registration errors

`--register-uri` throws `PlatformNotSupportedException` outside Windows.
If the host is `dotnet.exe` or the executable can't be identified, it
throws `InvalidOperationException`.

### `StopUriListener`

```csharp
public static void StopUriListener()
```

The per-user pipe listener stops automatically on process exit. Call
this method earlier if your host continues running after the window
closes and should stop accepting links.

### `TryRegisterUriScheme`

```csharp
public static bool TryRegisterUriScheme(string scheme)
```

Use this from an installed Windows app to register the scheme for the
current user without elevation. It returns `true` if registration succeeds
or already points to this host.

If the current user's 2dog command points to a missing executable on a
local drive, a host with the same executable name repairs the command.
An existing executable keeps the registration, even in a different folder.
Use `--register-uri` to switch builds explicitly.

If another app owns the scheme, the method leaves it in place and returns
`false`. The same result can mean a registry or I/O failure, a missing
executable, a launch through `dotnet.exe` or a platform other than Windows.
An invalid scheme throws `ArgumentException`.

### `RegisterUriScheme`

```csharp
public static void RegisterUriScheme(string scheme, string executablePath)
```

Use this method in a Windows installer to create or replace the current
user's registration. Windows will start `executablePath` with
`--open-uri <uri>`. A missing or relative path or an invalid scheme
causes `ArgumentException`.

## Threading

Call the lifecycle methods and access Godot objects on the thread that
called `Start()`. Dispatch work from other threads to the engine thread
to avoid `InvalidOperationException`.
