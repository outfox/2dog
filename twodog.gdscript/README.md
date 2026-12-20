# 2dog.gdscript

Typed C# contracts and experimental GDScript-to-C#/IL compilation for 2dog projects.

Run `dnx 2dog configure Game.2dog` and choose **Contracts** or **IL** for the host.
Preview the file changes with `dnx 2dog configure Game.2dog --gdscript il --dry-run`.
The following sections cover manual setup.

## Contracts

Reference `2dog.gdscript` and set `GodotProjectDir` to the directory containing `project.godot`.
The default build creates interfaces such as `IPlayer` and proxies for scripts running in Godot.
Use `node.As<IPlayer>()` to access properties, subscribe to signals and call methods. Omitting an
optional argument lets GDScript evaluate its default. Set `TwoDogGdScriptNamespace` to override
the project's root namespace. Addons are excluded unless `TwoDogGdScriptIncludeAddons` is true.

## Compiled scripts

Create a separate class library for the 2dog host. Reference both `2dog.engine` and
`2dog.gdscript`, then configure the library in its project file.

```xml
<PropertyGroup>
    <GodotProjectDir>../game</GodotProjectDir>
    <TwoDogCompileGDScript>true</TwoDogCompileGDScript>
    <TwoDogGdScriptNamespace>Game.Scripts</TwoDogGdScriptNamespace>
</PropertyGroup>
```

Add a direct `ProjectReference` from the 2dog host to that library. The host uses this reference
to discover and preserve scripts used only in scenes. Keep the compiled library out of the stock
editor project. Builds using Godot.NET.Sdk or the Editor configuration always generate contracts.
Tool scripts stay interpreted and retain their proxies.

Compilation requires matching 2dog editor, runtime and GodotSharp builds. The editor records
GDScript instructions and the compiler generates C# with source locations in the original scripts.
Both modes generate the same public contracts. Double-precision games use the matching
`2dog.gdscript.double` and `2dog.engine.double` packages. Vector components follow the precision
of the bindings. Godot colors always use single-precision channels.
A missing script or failed extraction reports TDGD006 and stops the build.

## Interpreter fallback and errors

The compiler groups scripts linked by inheritance, preloads and script types, including inner
classes and typed containers. A group runs in the interpreter if a member needs unsupported
instructions, an excluded base, a GDExtension base without a managed wrapper, or GDScript
metadata and lifetime behavior that the managed runtime cannot reproduce. The build reports
TDGD003 for each affected file. Its C# proxy remains available. Set
`TwoDogCompileGDScriptStrict` to `true` to fail the build on fallback.

A runtime error in a compiled function reports the script path, line and method and returns
the default value to its caller. Set `TwoDogGDScriptErrors` to `Throw` to let managed exceptions
propagate for debugging. Assertions run in debug builds.

## Export

The compiler writes the compiled resource paths to `gd/compile/compiled.txt` under the
intermediate output directory. The 2dog host passes the combined list to the matching
editor during pack export. The pack keeps a small stub at each compiled `.gd` path.
Interpreted groups and addons use the preset's regular script format. The original source
files stay in the project. Ship the scripts assembly with the host.

The host roots directly referenced scripts for trimming and AOT, including classes used
only by scenes. If you disable assembly discovery with `Engine.AutoRegisterCompiledGdScript = false`,
call `Engine.RegisterCompiledGdScriptAssembly(typeof(Player).Assembly)` before starting the engine.

## Coroutines (experimental)

For a GDScript method such as `func wait_for_tick() -> int` that uses `await`, the generated
contract returns `ValueTask<long>`. A coroutine returning `void` exposes a `ValueTask`.
Use `await node.As<IClock>().WaitForTick()` from C# and keep the engine running while waiting.
Blocking the engine thread prevents signals and timers from advancing.

Compiled methods run until they suspend or return. A signal resumes the method during emission.
Zero signal arguments yield nil, one yields the argument and multiple arguments yield an array.
Freeing the compiled owner disconnects its pending waits. Managed `RefCounted` locals still follow
GC lifetime, which can delay predelete notifications.
