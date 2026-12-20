# 2dog.gdscript

Typed C# contracts and experimental GDScript-to-C#/IL compilation for 2dog projects.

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
Both modes generate the same public contracts. Use contracts for double-precision games (TDGD005)
and scripts containing `await` (TDGD008). A missing script or failed extraction reports TDGD006.
An excluded base script or unsupported GDExtension base reports TDGD007. Include the required
base scripts or keep the affected scripts interpreted.
