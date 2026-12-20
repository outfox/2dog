# 2dog.gdscript

Use `2dog.gdscript` to call GDScript methods from C#, read properties and
subscribe to signals. You can keep running the scripts in Godot or compile
supported scripts into a .NET assembly. Both modes give your C# code the
same interfaces.

## Call GDScript from C#

From the folder containing `project.godot`, choose an existing 2dog host.
Replace `MyGame.2dog` with its folder name. If you need a host, run
`dnx 2dog add --generic` first.

```bash
dnx 2dog configure MyGame.2dog --gdscript contracts
dotnet build MyGame.2dog
```

2dog creates a scripts project under `MyGame.2dog/.2dog-scripts/` and
adds a reference to it in the host. Commit both project files. On each build,
MSBuild reads your `.gd` files and writes C# interfaces under `obj/`.

For example, attach `ticker.gd` to a node in your scene.

```gdscript
extends Node

signal ticked(count: int)
var count: int = 0

func tick() -> int:
    count += 1
    ticked.emit(count)
    return count
```

Rebuild the host. In the host's C# code, pass the node to `TickOnce`.
For a game named `MyGame`, the generated namespace is `MyGame.Scripts`.

```csharp
using Godot;
using MyGame.Scripts;
using twodog.GdScript;

static long TickOnce(Node node)
{
    var ticker = node.As<ITicker>();
    ticker.Tick();
    return ticker.Count;
}
```

`ITicker` is the generated interface, or contract. In `contracts` mode,
`As<ITicker>()` returns a proxy that forwards calls to the script running
in Godot. The GDScript `int` becomes a C# `long`. You can subscribe to
`ticker.Ticked` like any other C# event. If you omit an optional method
argument, GDScript evaluates its default.

## Compile scripts into a .NET assembly

Compiling GDScript to .NET intermediate language (IL) is experimental.
Preview the changes, then enable compilation for the host you want to test.

```bash
dnx 2dog configure MyGame.2dog --gdscript il --dry-run
dnx 2dog configure MyGame.2dog --gdscript il
dotnet run --project MyGame.2dog -c Release
```

MSBuild uses the 2dog editor to read your GDScript and generates C# with
source locations in the original `.gd` files. The .NET compiler builds
that code into a separate assembly. When a script compiles, `As<ITicker>()`
returns the compiled instance directly.

Keep the scripts project referenced by the host. Leave it out of the
stock Godot editor project. Builds that use `Godot.NET.Sdk` or the
`Editor` configuration generate contracts only. Godot interprets `@tool`
scripts. 2dog skips addons by default. To include them, pass
`--include-addons true` in `contracts` or `il` mode.

To go back to running GDScript in Godot while keeping the C# interfaces,
select `--gdscript contracts`. To disconnect the library, select
`--gdscript native`. Remove calls to the generated interfaces before
disconnecting it.

## When a script stays in Godot

Look for `TDGD003` in the build output. It names each script that needs
the interpreter and explains why. Your C# code can still use its proxy.

Scripts linked by inheritance, preloads or script types may have to run
together. For example, if a base class needs the interpreter, its derived
classes do too. This also applies to types used in inner classes and
typed containers.

A group can fall back if it uses an unsupported instruction, an excluded
base script or a GDExtension base class without a managed wrapper. Some
scripts also depend on Godot's reflection or object destruction behavior.

To treat fallback as a build error, run
`dnx 2dog configure MyGame.2dog --fallback false` in IL mode. A missing
script or failed extraction (`TDGD006`) stops the build even when fallback
is allowed.

## Debug compiled scripts

By default, a compiled function that encounters a runtime error reports
the script path, line and method, then returns the default value for its
return type. Use `--throw-errors true` to let managed exceptions reach
the caller. Assertions run in debug builds.

A `RefCounted` object can survive after a local variable goes out of scope.
The .NET garbage collector may release it later, which can delay
predelete notifications. If you see `TDGD001`, check whether you need to
release a resource explicitly. For example, call `close()` before reading
back an encrypted save file so Godot writes the buffered data.

## Await a signal from C#

For a GDScript function `func wait_for_tick() -> int` that uses `await`,
the generated method returns `ValueTask<long>`. A coroutine that returns
`void` gives you a `ValueTask`. For a script named `clock.gd`, you can
wait for the result in an async C# method.

```csharp
long tick = await node.As<IClock>().WaitForTick();
```

Keep the engine running while you wait. Blocking the engine thread
prevents timers and signals from advancing.

Compiled coroutines are experimental. A call runs until it returns or
reaches a wait. When a signal fires, the method resumes during signal
emission. In GDScript, awaiting a signal with no arguments yields `nil`.
One argument yields its value, and several yield an array. Freeing the
compiled owner disconnects its pending waits.

## Configure MSBuild by hand

If you use [`2dog configure`](https://2dog.dev/cli/configure), it creates
the scripts project for you. For manual setup, create a .NET class
library and add a direct `ProjectReference` to it from the host.

Reference `2dog.gdscript` in the library for contracts. To compile scripts,
also reference `2dog.engine` and set `TwoDogCompileGDScript` to `true`.
This example assumes the library and the `MyGame` folder are siblings.

```xml
<PropertyGroup>
    <GodotProjectDir>../MyGame</GodotProjectDir>
    <TwoDogCompileGDScript>true</TwoDogCompileGDScript>
    <TwoDogGdScriptNamespace>MyGame.Scripts</TwoDogGdScriptNamespace>
</PropertyGroup>
```

Use matching 2dog editor, runtime and GodotSharp versions. For double
precision, use `2dog.gdscript.double` and `2dog.engine.double`. Vector
components use the precision of the bindings. Godot color channels
always use single precision.

| Property | Default | Effect |
| --- | --- | --- |
| `TwoDogGdScriptNamespace` | Project root namespace | Sets the namespace for generated C# types. |
| `TwoDogGdScriptIncludeAddons` | `false` | Includes scripts under `addons/`. |
| `TwoDogCompileGDScriptStrict` | `false` | Fails the build if a script needs the interpreter. |
| `TwoDogGDScriptErrors` | `Report` | Set to `Throw` to propagate managed exceptions. |

## Export the game

Ship the scripts assembly with the host. A direct project reference keeps
classes that scenes load by name available after trimming or ahead-of-time
compilation.

The compiler lists compiled resource paths in `gd/compile/compiled.txt`
under the intermediate output folder. During pack export, the 2dog editor
puts a small stub at each compiled `.gd` path. Scripts that still run in
Godot use the export preset's script format. Your source files stay intact.

If you set `Engine.AutoRegisterCompiledGdScript = false`, call
`Engine.RegisterCompiledGdScriptAssembly(typeof(Player).Assembly)` before
starting the engine. Replace `Player` with a compiled type from your
scripts assembly.
