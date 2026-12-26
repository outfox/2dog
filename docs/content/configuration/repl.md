---
title: REPL Configuration
description: "Configure REPL native variants, headless runs, local connections, and publishing."
tagline: "Connect another terminal to your running game."
---

# REPL Configuration

To use editor APIs at the C# prompt, run the REPL host in `Editor`.
This loads the editor engine without opening the Godot editor.
Add `--editor` to share an actual editor window with connected clients.
Use `--repl-empty` in game mode to open a window without running the
project's main scene.
To run without a game window, pass `--headless` after `--`.

```bash
dotnet run --project MyGame.repl -c Editor
dotnet run --project MyGame.repl -c Editor -- --editor --repl-listen mygame-editor
dotnet run --project MyGame.repl -- --repl-empty --repl-listen mygame-lab
dotnet run --project MyGame.repl -- --headless
```

Set defaults in `MyGame.repl/MyGame.repl.csproj`. The project references
your game, `2dog.repl` and the regular or double-precision engine package.
Submissions use the bindings already loaded by the host. See
[global settings](/configuration#properties) for imports and
the [engine variant](/build-variants).

## C# hot reload {#hot-reload}

When you run a local `Editor` or `Debug` build, the REPL starts
`dotnet watch` in the same configuration for an interactive prompt or
`--repl-listen`. This also works with `--editor`. Check `hotReload` in
`2dog repl hosts --json` for runtime support. Quitting the host stops
the watcher it started.

If `dotnet watch` stops because of an error, the host's terminal shows the
reason. Your session and its variables stay available, but in-place C#
updates end. Restarting the host brings them back and starts a new session.

Use `--no-hot-reload` to skip automatic startup. A one-shot script with
redirected input skips it by default. Pass `--hot-reload` to opt in.
Place these flags before Godot's own `--` separator.

```bash
dotnet run --project MyGame.repl -c Editor -- --no-hot-reload
```

An attached debugger, an IDE providing hot reload or an existing
`dotnet watch` session keeps control of updates. Pipe clients, published
hosts and optimized Release builds never start a watcher.
Custom hosts use the `ReplHost.Run(args, createEngine, references)` overload
so the launcher can start the watcher before creating the engine.

## Local connections

A connected client can run arbitrary code in your game. Pipes are
restricted to the current OS user. Connect trusted clients only.

Start the host in one terminal.

```bash
dotnet run --project MyGame.repl -- --repl-listen mygame
```

In a second terminal, attach to the same pipe with
[`dnx 2dog repl --pipe mygame`](/cli/repl).

Terminal hosts default to `2dog-<game assembly>-<pid>`. Names are limited
to 40 ASCII letters, digits, hyphens, underscores and dots. The host
shortens and sanitizes the automatic label, keeping the PID. An explicit
name must be free. Use [`2dog repl hosts`](/cli/repl#finding-the-host)
to check. Choose either listen or connect. Other arguments go to Godot.

| Host option | Behavior |
| --- | --- |
| `--repl-listen NAME` | Accept sessions over a local named pipe; stay alive after stdin closes |
| `--repl-connect NAME` | Connect to a listening host without starting another engine (5s timeout; no Godot args) |
| `--repl-empty` | Skip main scene startup. Combine with `--repl-listen` for a scripted launch. |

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
