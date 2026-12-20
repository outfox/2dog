---
title: GDScript JIT
description: "Compare the GDScript JIT with the interpreter on desktop."
tagline: "Measure frame times in your game."
keywords: "Godot GDScript JIT, GDScript performance, MIR JIT"
---

# GDScript JIT

If your desktop game spends much of each frame in GDScript loops, try
the experimental just-in-time compiler (JIT). It compiles supported
functions to native code when Godot runs them. You can try it without
changing your scripts.

The JIT is off by default. It's available on Windows, Linux and macOS
on x86_64 and ARM64. It applies to scripts that Godot runs. If you want
to compile scripts into a .NET assembly at build time, use
[`--gdscript il`](/cli/configure#choose-how-to-run-gdscript). IL
compilation also works on Android, iOS and the web.

## Compare the JIT with the interpreter

Run these commands from your game folder. Replace `MyGame.2dog` with
your desktop host. Close the game between runs.

```bash
dotnet run --project MyGame.2dog -c Release -e GODOT_GDSCRIPT_MIR_JIT=0
dotnet run --project MyGame.2dog -c Release -- --jit
```

The first command disables the JIT for one run, even if you enabled it
in the project. The second passes `--jit` to Godot. If you've set
`GODOT_GDSCRIPT_MIR_JIT=0` in your shell, unset it before the second run.

Play the same scene several times in each run. Compare frame times after
the first pass. The first call to a function can take longer while the
JIT compiles it. Later calls reuse the native code. For long loops and
frequently called functions, the JIT can optimize the code further
based on the types it sees at runtime.

## Enable the JIT

To keep the JIT on for one desktop host, run this command. Pass `false`
to turn it off again.

```bash
dnx 2dog configure MyGame.2dog --mir-jit true
```

If you edit MSBuild files by hand, put the following setting in the
host's `.csproj` or in `Directory.Build.props` to share it across hosts.

```xml
<PropertyGroup>
  <TwoDogGDScriptJIT>true</TwoDogGDScriptJIT>
</PropertyGroup>
```

With this setting, `Engine.Start()` passes `--jit` to Godot on desktop.
You can also pass `-p:TwoDogGDScriptJIT=true` to `dotnet run` for one
build, or include `"--jit"` in the `args` you pass to `new Engine(...)`.

## When Godot uses the interpreter

Godot interprets a function that contains `await`. For example, a
function that waits for a timer before spawning enemies stays in the
interpreter. The JIT can still compile a separate function that
calculates their positions.

Godot can also switch to the interpreter partway through a function if
the native code encounters an operation it can't handle.

To see why compilation failed, run the host with tracing enabled.
The JIT writes diagnostics to standard error. Leave tracing off when
measuring frame times.

```bash
dotnet run --project MyGame.2dog -c Release -e GODOT_GDSCRIPT_MIR_JIT_TRACE=1 -- --jit
```
