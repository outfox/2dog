---
title: 2dog new
description: "Reference for 2dog new: create a Godot project with 2dog hosts - arguments, host flags, options, examples."
tagline: "Learn how to start a fresh Godot game with .NET hosts in one command."
---

# `2dog new`

To start a new game with a desktop window, run these commands from the
directory where you want the `MyGame` folder.

```bash
dnx 2dog new MyGame --generic
cd MyGame
dotnet run --project MyGame.2dog
```

Open `MyGame/project.godot` in the Godot .NET editor to work on scenes and
scripts. If you already have a project, use [`2dog add`](/cli/add).

## Command syntax

```bash
2dog new [Name] [dir] [hosts] [options]
```

| Argument | Description |
|----------|-------------|
| `[Name]` | Project name for folders, assemblies, and namespaces (spaces and punctuation dropped, `-` becomes `_`, C# keywords and leading digits prefixed with `_`) |
| `[dir]` | Output directory; defaults to the sanitized name |

## Hosts

Run `dnx 2dog new MyGame` to choose [hosts](/hosts/) interactively.
To skip the picker, pass a [host flag](/dnx-2dog#host-flags) for each host
you want. For example, `--generic --xunit` adds a desktop app and tests.

With `-y` and no host flags, the default is `--generic` and `--web`.
Use `--no-<host>` to exclude a default.

Test hosts are opt-in. Adding `--xunit`, `--gdunit` or `--nunit` creates a
root `global.json` that selects `Microsoft.Testing.Platform` so `dotnet test`
can run all the test hosts.

## Options

| Option | Description |
|--------|-------------|
| `-n, --name <name>` | Project name; same as `[Name]` |
| `-o, --output <dir>` | Output directory; same as `[dir]` |
| `--dry-run` | Print the plan; change nothing |
| `--force` | Overwrite existing generated files; never deletes |
| `--no-restore` | Skip the final `dotnet restore` and workload offers |
| `--install-wasm-tools` | Install missing `wasm-tools` for browser hosts without prompting |
| `--install-android-workload` | Install missing `android` workload for Android hosts without prompting |

Also accepts the shared [host flags](/dnx-2dog#host-flags), [build options](/dnx-2dog#build-options) (`--double-precision`, `--web-threads`, `--dotnet`), and [global/output options](/dnx-2dog#global-options). See [`dnx 2dog`](/dnx-2dog#commands) for interactive workload prompts and restore-failure behavior.

## Examples

```bash
dnx 2dog new MyGame                            # interactive host choice
dnx 2dog new MyGame --generic                  # generic .NET host only
dnx 2dog new MyGame --generic --xunit          # unattended with xUnit tests
dnx 2dog new MyGame --gdunit                   # GDScript tests
dnx 2dog new MyGame --web --double-precision --web-threads
dnx 2dog new MyGame --web --dotnet 11          # .NET 11 across game and hosts
dnx 2dog new "My Game" -o games/mine --no-web  # sanitized to MyGame
```

See [Project Layout](/project-layout) for the folders each command creates.

## Use the .NET template

The same scaffold is available through `dotnet new` via [`2dog.templates`](https://www.nuget.org/packages/2dog.templates/):

```bash
dotnet new install 2dog.templates
dotnet new 2dog -n MyGame --web false
```

Omit `--web false` to include the Web host (requires `wasm-tools` to build or publish). The template also accepts `--double-precision true`, `--web-threads true`, `--xunit true`, `--gdunit true`, and `--nunit true`.

## VS Code debugging

Use **Godot: Play (C#)** or **Godot: Attach (C#)** with Microsoft's C#
extension. Set `GODOT4` or the `program` entry in `.vscode/launch.json` to
the Godot .NET executable. On Windows choose the `mono` binary rather than
the one ending in `_console.exe`.

The template includes `.vscode/launch.json` and `.vscode/tasks.json`. To
debug the `.2dog` host itself, use standard .NET debugging.
