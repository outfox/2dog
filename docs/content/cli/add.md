---
title: 2dog add
description: "Reference for 2dog add: add .NET hosts to an existing Godot project in place - arguments, host flags, options, examples."
tagline: "Learn how to add .NET hosts to the Godot project you already have."
---

# `2dog add`

Adds .NET hosts to an existing Godot project in place. Re-run it to add more hosts, including another host of the same kind; existing hosts are skipped.

```bash
2dog add [path] [hosts] [options]
```

| Argument | Description |
|----------|-------------|
| `[path]` | Directory containing `project.godot`; defaults to the current directory |

## Hosts

Pass any [host flag](/dnx-2dog#host-flags); without host flags, an interactive run launches the host picker and an unattended run (`-y`) adds `--generic` and `--web` minus any `--no-<host>` flags. Test hosts (`--xunit`, `--gdunit`, `--nunit`) are always opt-in.

- `--maui [folder]` requires `maui-windows` (Windows), `maui-android` (Android), or `maui-ios` (macOS); `--ios [folder]` requires macOS with Xcode and the `ios` workload. Both are excluded from plain solution builds.
- Adding a test host creates a root `global.json` selecting [`Microsoft.Testing.Platform`](/testing/#test-runners) if none exists. Existing `global.json` files are never modified, though 2dog warns if they do not select `Microsoft.Testing.Platform`.
- New hosts use the running tool's versions. `2dog add` also raises the game project's `Godot.NET.Sdk` and an existing `Directory.Build.props` version block to match (it never lowers them). If the Godot line changes, open the project once in the matching Godot editor.
- Migrating an existing `.sln` to `.slnx` keeps a numbered `.sln.old` backup.

## Options

| Option | Description |
|--------|-------------|
| `-n, --name <name>` | Override the setup base name (spaces and punctuation dropped, `-` becomes `_`, C# keywords and leading digits prefixed with `_`) |
| `--rename <NewName>` | Rename a [spaced .NET project name](/known-issues/spaced-project-names) before adding hosts; only valid before any hosts exist |
| `--dry-run` | Print the plan; change nothing |
| `--force` | Overwrite existing generated files; never deletes |
| `--no-restore` | Skip the final `dotnet restore` and workload offers |
| `--install-wasm-tools` | Install missing `wasm-tools` for browser hosts without prompting |
| `--install-android-workload` | Install missing `android` workload for Android hosts without prompting |

Also accepts the shared [host flags](/dnx-2dog#host-flags), [build options](/dnx-2dog#build-options) (`--double-precision`, `--web-threads`), and [global/output options](/dnx-2dog#global-options). See [`dnx 2dog`](/dnx-2dog#commands) for interactive workload prompts and restore-failure behavior.

## Examples

```bash
dnx 2dog add                           # interactive in current directory
dnx 2dog add --generic                 # add a generic .NET host
dnx 2dog add --generic MyGame.server   # add a second generic host in a named folder
dnx 2dog add --editor                  # add an Editor host
dnx 2dog add --android                 # add an Android host
dnx 2dog add --ios                     # add an iOS host (builds on macOS)
dnx 2dog add --xunit                   # add an xUnit test host
dnx 2dog add --gdunit                  # add a GdUnit GDScript test host
dnx 2dog add path/to/project --no-web  # default hosts except Web
dnx 2dog add --rename MyGame           # fix a spaced .NET project name first
```

Then run the host with `dotnet run --project MyGame.2dog` (GDScript-only projects work too). See [Hosts](/hosts/) and [Project Layout](/project-layout), or use [`2dog new`](/cli/new) for a new project.
