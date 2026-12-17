---
title: 2dog repl
description: "Reference for 2dog repl: attach to a running REPL host or execute C# and node commands from scripts and agents."
tagline: "Learn how to drive a running game with C# from scripts and coding agents."
---

# `2dog repl`

With a [REPL host](/hosts/repl) running, open a second terminal in your
project directory. Run `dnx 2dog repl` for an interactive prompt, or
inspect the root's children with one command.

```bash
dnx 2dog repl exec 'root.GetChildren()'
```

## Command syntax

```bash
2dog repl [--pipe <name>]                         # attach this terminal
2dog repl hosts [--json] [--pipe <name>]         # list local hosts
2dog repl exec [code] [options]                   # run code and exit
2dog repl sessions [--pipe <name>]                # list named sessions
2dog repl close <session> [--pipe <name>]         # cancel work and close worlds
2dog repl restart --pipe <name>                   # restart Godot for everyone
2dog repl quit --pipe <name>                      # stop the whole host
```

| Argument | Description |
|----------|-------------|
| `[code]` | C# or REPL commands to execute; omit or pass `-` to read from stdin |
| `<session>` | Name of the session to close |

## Options

| Option | Description |
|--------|-------------|
| `-s, --session <name>` | Persist variables, imports, mode, selected node, and worlds across calls until closed or host stops (otherwise each call uses a fresh session) |
| `--timeout <seconds>` | Cancel after this duration including queue time; preserves the session |
| `--strict` | Fail if a submission logs a Godot error or warning |
| `--pipe <name>` | Select a host by its `--repl-listen` pipe name |
| `--json` | Structured output with per-submission `results`, top-level `errors`, logs, and node `tree` (`name`, `type`, `children`, `hidden`) |

You can use [global options](/dnx-2dog#global-options) with `repl`.
All operations support `--json` except the interactive prompt.

## Finding the host

Run `dnx 2dog repl hosts --json` before connecting. Each entry under
`repl.hosts` identifies a pipe, PID, project, process start time and
protocol. New hosts also report `editor`, `display`, `initialScene`,
`hotReload` (runtime support for applying .NET updates) and `listeningSince`.
An empty list is a successful result. Listing uses local discovery files
and works even if a submission blocks the game.

A host started in a terminal listens automatically. If a script closes
standard input, keep the host running by naming its pipe at startup.

```bash
dotnet run --project MyGame.repl -- --headless --repl-listen mygame
```

In another terminal, run `dnx 2dog repl --pipe mygame` to connect.
If you omit `--pipe`, the tool selects the host for the current project
or the sole running host. Specify the [pipe name](/configuration/repl#local-connections)
when several hosts match.

### Restart, stop or collect a dump

Save work and coordinate with other users first. Both operations require
an explicit pipe and discard every session and scratch world.

```bash
dnx 2dog repl restart --pipe mygame
dnx 2dog repl hosts --pipe mygame --json
dnx 2dog repl quit --pipe mygame
```

The reply acknowledges the request. Restart creates a new Godot instance
with the same arguments, process and pipe name. Wait for `listeningSince`
to change before sending more code. .NET static state and loaded assemblies
survive. Relaunch the process for a clean .NET runtime. If you launched
with `dotnet watch`, quit stops the host and the watcher can start it again
on the next edit.

For a full process dump, use the PID from `hosts` before quitting. With
`dotnet-dump` installed, run `dotnet-dump collect -p PID --type Full -o PATH`.
The dump can include private data from every session.

## Execution, sessions, and exit codes

### Keep a selection across commands

By default, each `exec` call starts fresh. Name a session with `-s` to keep
its variables and node selection between calls.

```bash
dnx 2dog repl exec -s inspect 'cd scene'
dnx 2dog repl exec -s inspect 'here.GetChildren()'
dnx 2dog repl close inspect
```

Use `dnx 2dog repl sessions` to see the mode, selected node, scratch worlds
and activity. Node and world details may be unavailable while the engine
thread is busy. An interactive terminal has its own session that ends
when you disconnect.

### Run a script

Consecutive C# statements run together without a frame between them. A
line without a trailing semicolon ends the submission and prints its value.
`#load "file.csx"` runs as one submission. Shell and `:` commands run
separately. A failure skips the remaining submissions.

Quote `$` paths so your shell passes them through. Put an expression
starting with a minus sign after `--`, as in `dnx 2dog repl exec -- -1 + 2`.

Results go to standard output. Compile errors, exceptions and Godot logs
go to standard error. The client captures synchronous `Console.WriteLine`
and `GD.Print` calls. Later messages appear in the host console.

### Stop a long-running command

All sessions share the engine thread. Synchronous work pauses the game.
Pass `ct` to waits such as `Task.Delay` so the code can respond to
cancellation. Otherwise it can keep the session busy even after the
client returns code `124`.

`:exit` ends the request and leaves a named session open. Closing a
session cancels its work and discards its variables. Its scratch worlds
close once any remaining work finishes.

### Exit codes

| Code | Meaning |
|------|---------|
| `0` | All submissions succeeded |
| `1` | Usage error |
| `2` | Host unavailable, connection broken, or request refused |
| `3` | Submission failed; later submissions did not run |
| `124` | Timeout expired or host did not answer |
| `130` | Canceled by Ctrl+C or session closure |

## Examples

In Bash, use a named session to move a 3D node called `Player` up one
unit. Replace `$Player` with a child of your scene. The final expression
prints the change in position.

```bash
dnx 2dog repl exec -s agent --timeout 30 'cd scene'
dnx 2dog repl exec -s agent --timeout 30 '$Player.Position'
dnx 2dog repl exec -s agent --timeout 30 - <<'EOF'
var start = $Player.Position;
$Player.Position += Vector3.Up;
$Player.Position - start
EOF
dnx 2dog repl sessions
dnx 2dog repl close agent
```
