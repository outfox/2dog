---
title: GDScript JIT
description: "Enable 2dog's experimental GDScript just-in-time compiler on desktop hosts and compare your game's performance with the interpreter."
tagline: "Try native code for GDScript and measure the difference in your game."
keywords: "Godot GDScript JIT, GDScript performance, MIR JIT"
---

# GDScript JIT

If your game spends much of each frame in GDScript loops, try 2dog's
experimental just-in-time compiler (JIT). It compiles GDScript functions
to native code as your game runs. You can keep your existing scripts.

The JIT is compiled into desktop builds (Windows, Linux and macOS on
x86_64 and ARM64) and stays disabled by default until you opt in.
Android, iOS and WebAssembly builds use the interpreter.

## Enable the JIT

Add `TwoDogGDScriptJIT` to a host `.csproj`, or to your root
`Directory.Build.props` to share it across hosts:

```xml
<PropertyGroup>
  <TwoDogGDScriptJIT>true</TwoDogGDScriptJIT>
</PropertyGroup>
```

When enabled, `Engine.Start()` passes `--jit` to Godot automatically on
desktop hosts. You can also toggle it per build on the command line:

```bash
dotnet run --project MyGame.2dog -c Release -p:TwoDogGDScriptJIT=true
```

Or enable it for a single run by passing `--jit` directly to the host or
to `new Engine(..., args: ["--jit"])`:

```bash
dotnet run --project MyGame.2dog -c Release -- --jit
```

## Compare the JIT with the interpreter

Run both commands from your game directory, closing the game between runs.

```bash
dotnet run --project MyGame.2dog -c Release
dotnet run --project MyGame.2dog -c Release -- --jit
```

If you turned on `<TwoDogGDScriptJIT>true</TwoDogGDScriptJIT>` in your
project file, you can still force the interpreter for one run with
`-e GODOT_GDSCRIPT_MIR_JIT=0`.

In each run, play through the same scene several times. Compare frame
times after the first pass. The first call to a function can take longer
while the JIT compiles it. Later calls reuse the native code. For long
loops and frequently called functions, the JIT can optimize the code
further based on the types it sees at runtime.

## When Godot uses the interpreter

If a function contains `await`, Godot interprets the whole function.
For example, if you wait for a timer before spawning a wave of enemies,
the JIT can still compile a separate function that calculates their
positions.

Godot can also switch back to the interpreter partway through a function
if the native code encounters an operation it can't handle.

To see why compilation failed for a function, run the host with
`-e GODOT_GDSCRIPT_MIR_JIT_TRACE=1`. The JIT writes diagnostics to
standard error. Omit the variable when measuring performance.
