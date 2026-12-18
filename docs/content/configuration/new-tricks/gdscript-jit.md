---
title: GDScript JIT
description: "Build 2dog with the experimental GDScript just-in-time compiler and compare your game's performance with the interpreter."
tagline: "Try native code for GDScript and measure the difference in your game."
keywords: "Godot GDScript JIT, GDScript performance, MIR JIT"
---

# GDScript JIT

If your game spends much of each frame in GDScript loops, try 2dog's
experimental just-in-time compiler (JIT). It compiles GDScript functions
to native code as your game runs. You can keep your existing scripts.

The JIT requires a custom engine build for x86_64 or ARM64. The standard
2dog packages leave it out. WebAssembly builds use the interpreter.

## Build with the JIT

Follow the [checkout instructions](/godot-forks#prerequisites-checkout)
to get 2dog and its Godot submodule. The submodule already includes the
JIT source.

In the 2dog checkout, create or edit `godot/custom.py` and add this line.
It sets the SCons option `gdscript_mir_jit=yes` for subsequent builds.

```python
gdscript_mir_jit = True
```

Build the engine and packages from the root of the 2dog checkout.

```bash
uv run --locked poe build-all
```

In your game, [configure the local NuGet feeds](/godot-forks#configure-local-feeds-in-your-game)
and [pin the versions you built](/godot-forks#add-hosts-pin-exact-versions).
The JIT runs by default when your host loads this engine.

## Compare the JIT with the interpreter

Run both commands from your game directory, closing the game between runs.
The second command turns off the JIT for that run alone.

```bash
dotnet run --project MyGame.2dog -c Release
dotnet run --project MyGame.2dog -c Release -e GODOT_GDSCRIPT_MIR_JIT=0
```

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
