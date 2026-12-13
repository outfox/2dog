---
title: 2dog add
description: "Add .NET hosts to an existing C# or GDScript project with 2dog add."
tagline: "Run your game on another platform or add a test project."
---

# `2dog add`

Run `dnx 2dog add` in the folder containing `project.godot` and choose
how to run your game. It works with C# and GDScript projects.

If you already know which [host](/hosts/) you want, pass its flag. For
example, to run your game in a desktop window, add a generic host.

```bash
dnx 2dog add --generic
dotnet run --project MyGame.2dog
```

Replace `MyGame.2dog` with the folder name printed by the tool. For a
browser build, [add and publish a Web host](/hosts/web) instead.

## Hosts

Run `add` again to add more hosts. The tool skips existing hosts. To
create another of the same kind, give it a new folder name.

```bash
dnx 2dog add --generic MyGame.server
```

With no [host flags](/dnx-2dog#host-flags), the terminal shows a picker.
In an unattended run, `-y` selects the generic and Web hosts by default.
Use `--no-<host>` to exclude one. Test hosts are opt-in.

### Before adding a test or mobile host

Adding `--xunit`, `--gdunit` or `--nunit` creates a root `global.json` that
selects [Microsoft.Testing.Platform](/testing/#test-runners). If the file
already exists, 2dog leaves it alone and warns if it selects another runner.

For `--ios [folder]`, use a Mac with Xcode and the `ios` workload. For
`--maui [folder]`, install the workload for your target.

| Target | Workload |
| --- | --- |
| Windows | `maui-windows` |
| Android | `maui-android` |
| iOS on a Mac | `maui-ios` |

Build iOS and MAUI projects explicitly. A plain solution build skips them.

## Check what will change

```bash
dnx 2dog add --web --dry-run
```

New hosts use the running tool's versions. The tool can raise the game's
`Godot.NET.Sdk` version and the version block in `Directory.Build.props`.
It won't lower them. If the Godot version line changes, open the game once
in the matching editor.

Before converting a `.sln` to `.slnx`, 2dog saves a `.sln.old` backup.
If a backup already exists, it adds a number to the filename. If your
.NET project name has spaces, [rename it](/known-issues/spaced-project-names)
before creating your first host.

## Command syntax

```bash
2dog add [path] [hosts] [options]
```

| Argument | Description |
|----------|-------------|
| `[path]` | Directory containing `project.godot`; defaults to the current directory |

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

Choose the [hosts](/dnx-2dog#host-flags) to create and set
[`--double-precision` or `--web-threads`](/dnx-2dog#build-options) as needed.
Before running `add` unattended, check the [global options](/dnx-2dog#global-options)
and [workload prompts](/dnx-2dog#install-missing-workloads).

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

See [Project Layout](/project-layout) to find the generated files.
For a new game, use [`2dog new`](/cli/new).
