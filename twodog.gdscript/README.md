# 2dog.gdscript

Typed C# contracts and experimental GDScript-to-C#/IL compilation for 2dog projects.

- **Contracts mode (default):** generates C# interfaces (`IPlayer`) and proxies over GDScript files with no engine
  changes; works across the interpreter, MIR JIT, editor, and web.
- **Compile mode (`<TwoDogCompileGDScript>true</TwoDogCompileGDScript>`):** records Godot's own GDScript IR during
  build and compiles scripts into real .NET types with `#line` mapping back to `.gd` files.
