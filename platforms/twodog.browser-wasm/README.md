# 2dog.browser-wasm

Browser (WebAssembly) support for [2dog](https://2dog.dev): statically links the
Godot engine into your .NET `browser-wasm` publish and ships the Godot web boot
shell. Your C# code hosts Godot in the browser – the same inversion 2dog does on
desktop.

## How it works

The .NET browser-wasm runtime is the Emscripten main module. During
`dotnet publish -r browser-wasm`, the wasm-tools workload relinks
`dotnet.native.wasm` with Godot's static archive (`libgodot.a`) and JS glue from
this package. Game content is exported to a `.pck` on your build machine (via
the desktop editor packages 2dog already depends on) and served next to the app
bundle.

## Requirements

- .NET SDK 10.0+ with `dotnet workload install wasm-tools`. If you use SDK 11
  to build a `net10.0` host, run `dotnet workload install wasm-tools-net10` instead.
- A browser host targeting `net10.0` for Godot 4.7, or `net10.0` or `net11.0`
  for Godot 4.8. When targeting `net11.0`, use `Microsoft.NET.Sdk.WebAssembly` for a
  standalone host or `Microsoft.NET.Sdk.BlazorWebAssembly` for a Blazor client.
- Set `OutputType=Exe`, `RuntimeIdentifier=browser-wasm`, and `GodotProjectDir`
  in the host project, and reference `2dog` and `2dog.browser-wasm`.
- The Godot project needs a `Web` export preset, a solution file, and
  a `2dog.godotsharp` reference and `AllowUnsafeBlocks` in its csproj
- A `wwwroot/index.html` boot page (create a project with
  `dnx 2dog new MyGame --web` for a working setup out of the box)
- Or a Blazor WebAssembly project: the package detects the Blazor SDK and
  leaves layout and boot to Blazor; `2dog.blazor`'s `GodotView` starts the
  engine (`dnx 2dog new MyGame --blazor`)

Threaded hosts use `2dog.browser-wasm.threads` with
`<WasmEnableThreads>true</WasmEnableThreads>`. Keep the `.double` suffix on
double-precision projects. The templates select the package during restore.

## Usage

```
dotnet publish
```

(The 2dog web host template defaults the configuration to Release; pass
`-c Debug` for an unoptimized build.)

Serve the generated `AppBundle/` directory with any static file server. The
single-threaded engine build requires no COOP/COEP headers.

## Configuration and limitations

See the [Browser Host documentation](https://2dog.dev/hosts/web) for the full
property reference, loading-performance guidance, deployment behavior, and
current browser limitations.
