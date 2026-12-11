---
title: 2dog new
description: "Reference for 2dog new: create a Godot project with 2dog hosts - arguments, host flags, options, examples."
tagline: "Learn how to start a fresh Godot game with .NET hosts in one command."
---

# `2dog new`

Creates a new Godot project with 2dog hosts.

```bash
2dog new [Name] [dir] [hosts] [options]
```

| Argument | Description |
|----------|-------------|
| `[Name]` | Project name for folders, assemblies, and namespaces (spaces and punctuation dropped, `-` becomes `_`, C# keywords and leading digits prefixed with `_`) |
| `[dir]` | Output directory; defaults to the sanitized name |

## Hosts

Pass any [host flag](/dnx-2dog#host-flags); without host flags, an interactive run launches the host picker and an unattended run (`-y`) creates `--generic` and `--web` minus any `--no-<host>` flags. Test hosts (`--xunit`, `--gdunit`, `--nunit`) are opt-in and write a root `global.json` selecting `Microsoft.Testing.Platform` so `dotnet test` runs every test host.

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

Run the generated host with `dotnet run --project MyGame.2dog` and open `project.godot` in the Godot .NET editor for scenes and scripts. See [Hosts](/hosts/) and [Project Layout](/project-layout), or use [`2dog add`](/cli/add) for an existing project.

## Use the .NET template

The same scaffold is available through `dotnet new` via [`2dog.templates`](https://www.nuget.org/packages/2dog.templates/):

```bash
dotnet new install 2dog.templates
dotnet new 2dog -n MyGame --web false
```

Omit `--web false` to include the Web host (requires `wasm-tools` to build or publish). The template also accepts `--double-precision true`, `--web-threads true`, `--xunit true`, `--gdunit true`, and `--nunit true`.

## VS Code debugging

New projects include `.vscode/launch.json` and `.vscode/tasks.json` with **Godot: Play (C#)** and **Godot: Attach (C#)** configurations for Microsoft's C# extension. Set `GODOT4` (or `program` in `launch.json`) to the .NET-enabled Godot executable (on Windows, use the `mono` binary, not `_console.exe`). The `.2dog` host project uses standard .NET debugging.
