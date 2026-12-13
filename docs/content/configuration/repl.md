---
title: REPL Configuration
description: "Configure REPL native variants, headless runs, local connections, and publishing."
tagline: "Connect another terminal to your running game."
---

# REPL Configuration

To use editor APIs at the C# prompt, run the REPL host in `Editor`.
This loads the editor engine without opening the Godot editor.
To run without a game window, pass `--headless` after `--`.

```bash
dotnet run --project MyGame.repl -c Editor
dotnet run --project MyGame.repl -- --headless
```

Set defaults in `MyGame.repl/MyGame.repl.csproj`. The project references
your game, `2dog.repl` and the regular or double-precision engine package.
Submissions use the bindings already loaded by the host. See
[global settings](/configuration#properties) for imports, analyzers and
the [engine variant](/build-variants).

## Local connections

A connected client can run arbitrary code in your game. Pipes are
restricted to the current OS user. Connect trusted clients only.

Start the host in one terminal.

```bash
dotnet run --project MyGame.repl -- --repl-listen mygame
```

In a second terminal, attach to the same pipe with
[`dnx 2dog repl --pipe mygame`](/cli/repl).

Pass at most one connection option. Other arguments after `--` go to Godot
when starting an engine.

| Host option | Behavior |
| --- | --- |
| `--repl-listen NAME` | Accept sessions over a local named pipe; stay alive after stdin closes |
| `--repl-connect NAME` | Connect to a listening host without starting another engine (5s timeout; no Godot args) |

### What a session shares

Each connection has its own variables, node selection, queue and scratch
world. All clients share the engine thread and game scene tree. A custom
host can start the prompt with `ReplHost.Run(args, createEngine, references)`.

Interactive clients support completion and multiline editing. Redirected
input and output use plain UTF-8 text and respect `NO_COLOR`.

### Disconnect a client

Enter `:cancel` to cancel pending work. End the input stream or type
`:exit` in the client to finish queued work before disconnecting. A lost
connection cancels work and closes scratch worlds.

Typing `:exit` at the host's own prompt or calling `tree.Quit()` stops
the listening host for all clients.

## Publishing

The REPL compiles C# as you type. In the host project, keep `PublishAot`,
`PublishTrimmed` and `PublishSingleFile` set to `false` before publishing.

```bash
dotnet publish MyGame.repl -c Release
```

See the [C# REPL guide](/hosts/repl) to inspect a scene, try another
viewport or connect a coding agent.
