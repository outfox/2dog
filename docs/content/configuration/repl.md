---
title: REPL Configuration
description: "Configure REPL native variants, headless runs, local connections, and publishing."
tagline: "Learn how to configure the C# REPL for headless runs and publishing."
---

# REPL Configuration

Set properties in `MyGame.repl/MyGame.repl.csproj`, which references your game, `2dog.repl`, and `2dog.engine` (or `2dog.engine.double`). Submissions compile against the bindings loaded by the host.
[Global settings](/configuration#properties) control the game directory, resource import, analyzers, and [native variant](/build-variants) (`Debug`, `Editor`, or `Release`):

```bash
dotnet run --project MyGame.repl -c Editor
dotnet run --project MyGame.repl -- --headless
```

The `Editor` configuration loads editor natives without opening the Godot editor. Arguments after `--` pass to Godot, except the connection flags below.

## Local connections

Listen on a local named pipe and attach with [`2dog repl`](/cli/repl):

```bash
dotnet run --project MyGame.repl -- --repl-listen mygame
2dog repl --pipe mygame
```

| Host option | Behavior |
| --- | --- |
| `--repl-listen NAME` | Accept sessions over a local named pipe; stay alive after stdin closes |
| `--repl-connect NAME` | Connect to a listening host without starting another engine (5s timeout; no Godot args) |

Pass at most one option. Custom hosts can call `ReplHost.Run(args, createEngine, references)`. Each connection gets isolated variables, node selection, queue, and scratch world while sharing the engine thread and scene tree. Pipes restrict access to the current OS user, and connected clients can run arbitrary code in the host.

Interactive clients support completion and multiline editing; redirected I/O uses plain UTF-8 text and respects `NO_COLOR`. `:cancel` aborts queued/running work; EOF or `:exit` drains and disconnects (abrupt disconnect cancels work and closes scratch worlds). Local `:exit` or `tree.Quit()` stops the listening host.

## Publishing

Because the REPL compiles C# at runtime, keep `PublishAot`, `PublishTrimmed`, and `PublishSingleFile` set to `false`:

```bash
dotnet publish MyGame.repl -c Release
```

See the [C# REPL host guide](/hosts/repl) for prompt commands, scratch worlds, and coding-agent workflows.
