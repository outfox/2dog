---
title: dnx 2dog
description: "Create a Godot game and configure its .NET hosts."
tagline: "Add a desktop host or try compiled GDScript."
---

# `dnx 2dog`

Run `dnx 2dog` to browse commands. If you have a Godot project, start
in the folder containing `project.godot`. Choose `add` to create a
[host](/hosts/), the .NET project that starts Godot and loads your game.
Choose [`configure`](/cli/configure) to change an existing host.

Use the arrow keys and Enter to select a command. For numbered choices,
run `dnx 2dog --accessible`. Press Ctrl+C to cancel a prompt.

![Illus. Moritz Voss: a white anthro dog in a hacker hoodie getting pulled on the leash by their blue robot dog](img/2dog-terminal.png)

## Installation

The [.NET 10 SDK](https://dotnet.microsoft.com/download) includes `dnx`,
which runs the [2dog tool](https://www.nuget.org/packages/2dog/) on
demand. To use the shorter `2dog` command, install the tool globally.

```bash
dotnet tool install -g 2dog
```

The [`dotnet new` templates](https://www.nuget.org/packages/2dog.templates/)
come in a separate package.

## Run a game

To create a game with a desktop host, run these commands from the folder
where you want to create `MyGame`.

```bash
dnx 2dog new MyGame --generic
cd MyGame
dotnet run --project MyGame.2dog
```

### What changes in an existing project

Run `dnx 2dog add --generic --dry-run` in the game folder to preview
the changes. Remove `--dry-run` to add the desktop host.

The game folder stays at the root of your solution. Each host gets a
subfolder that Godot ignores. 2dog can update `project.godot`, project
files, the solution and `Directory.Build.props`.

During interactive setup, 2dog asks before converting `.sln` to `.slnx`
and keeps a `.sln.old` backup. It also asks before
[renaming a .NET project](/known-issues/spaced-project-names) with `--rename`.

## Commands

| Command | Use it to |
| --- | --- |
| [`2dog new`](/cli/new) | Create a game and its hosts. |
| [`2dog add`](/cli/add) | Add hosts to an existing game. |
| [`2dog configure`](/cli/configure) | Inspect, change or reset settings for an existing host. |
| [`2dog doctor`](/cli/doctor) | Diagnose build failures and choose fixes. |
| [`2dog update`](/cli/update) | Match the project's package versions to the tool. |
| [`2dog pack`](/cli/pack) | Inspect an exported `.pck` file. |
| [`2dog repl`](/cli/repl) | Connect to a running REPL host and run C# commands. |
| [`2dog skill`](/cli/skill) | Install project or REPL guides for coding assistants. |
| [`2dog version`](/cli/version) | Check tool and package versions. |
| [`2dog help`](/cli/help) | Look up commands, options and examples. |

In CI or when you redirect output, `dnx 2dog` prints a short command
list. Use `dnx 2dog help` for the full reference or `dnx 2dog help configure`
for one command.

### Install missing workloads

Before restoring packages, `new` and `add` can offer to install `wasm-tools`
for browser builds or `android` for Android builds. If restore fails, 2dog
keeps the files it created and exits with code `2`.
See [restore errors](/troubleshooting#dotnet-restore-failed).

To install missing workloads without a prompt, pass `--install-wasm-tools`
or `--install-android-workload`. Use these flags in CI, in a pipe or with
`--yes`. Both `--no-restore` and `--dry-run` skip the offers.

To update installed workloads, run `dnx 2dog update --update-workloads`.

## Host flags

Pass a flag to `new` or `add` for each host you want. To create two of
the same kind, repeat the flag with different folder names.

```bash
dnx 2dog add --generic MyGame.client --generic MyGame.server
```

Without host flags, 2dog asks you to choose. In unattended runs it
adds the generic and Web hosts by default. Include a test flag if you
want a test project.

| Option | Host or requirement |
| --- | --- |
| `--generic [folder]` | [Generic .NET host](/hosts/generic) with your own `Main()` |
| `--editor [folder]` | [Editor host](/hosts/editor) that opens the Godot editor |
| `--web [folder]` | [Web host](/hosts/web) |
| `--webxr [folder]` | [WebXR host](/hosts/webxr) |
| `--blazor [folder]` | [Blazor Web App](/hosts/blazor) with `wasm-tools` |
| `--winforms [folder]` | [WinForms](/hosts/winforms) on Windows |
| `--winui [folder]` | [WinUI 3](/hosts/winui) on Windows |
| `--avalonia [folder]` | [Avalonia](/hosts/avalonia) |
| `--qt [folder]` | [Qt Quick](/hosts/qt) with CMake, Ninja and a C++ toolchain |
| `--maui [folder]` | [MAUI](/hosts/maui) with the workload for Windows, Android or iOS |
| `--android [folder]` | Experimental [Android host](/hosts/android) with the `android` workload |
| `--ios [folder]` | Experimental [iOS host](/hosts/ios) on a Mac with Xcode and the `ios` workload |
| `--xunit [folder]` | [xUnit test project](/hosts/xunit) |
| `--gdunit [folder]` | [GdUnit GDScript test project](/hosts/gdunit) |
| `--nunit [folder]` | [NUnit test project](/hosts/nunit) |
| `--repl [folder]` | [C# REPL host](/hosts/repl) |
| `--no-<host>` | Exclude a default host with `--no-generic` or `--no-web`. |

## Build options

New projects start with .NET 10, single precision and one browser thread.
When adding a host, 2dog matches the game's .NET version and keeps its
precision unless you change it.

| Option | Effect |
| --- | --- |
| `--double-precision [true\|false]` | Select double or single precision for the game and all hosts. |
| `--web-threads [true\|false]` | Enable or disable experimental threading for Web and Blazor. |
| `--dotnet <10\|11>` | Choose the .NET version for `new`, switch it with `configure`, or switch it while updating packages with `update`. |

With `new` and `add`, threading applies to hosts created in that run.
Double precision requires a matching Godot editor. [Threaded sites](/hosts/web#multithreading)
need cross-origin isolation headers on the server.

For existing hosts, use [`configure`](/cli/configure). For example,
preview compiled GDScript on the desktop host or enable threading for
the web host.

```bash
dnx 2dog configure MyGame.2dog --gdscript il --dry-run
dnx 2dog configure MyGame.web --web-threads true
```

## Global options

Put global options before or after the command name. For example,
`2dog --json add` and `2dog add --json` have the same effect.

| Option | Effect |
| --- | --- |
| `-y, --yes` | Use flags and defaults without prompting. Also accepts `--non-interactive` and `--no-input`. |
| `-h, --help` | Show general help or help for one command. |
| `--version` | Show versions with a global install. Under `dnx`, use `dnx 2dog version`. |

Separate a value from its option with a space or `=`, as in `--name MyGame`
or `--name=MyGame`. Use `--` to end option parsing. If you mistype a
command or option, the CLI suggests corrections.

## Output

Reports go to standard output. Progress and diagnostics go to standard
error. Use `--json` to parse a result in a script, or redirect diagnostics
to keep a separate log.

```bash
dnx 2dog configure --show --json | jq .
dnx 2dog doctor 2>errors.log
```

| Option | Effect |
| --- | --- |
| `--json` | Write one JSON document to standard output and leave standard error empty. Implies `--yes`. |
| `-q, --quiet` | Show results and problems without progress or next steps. |
| `--plain` | Use ASCII markers and numbered prompts without color or cursor movement. |
| `--no-color` | Turn off color and keep cursor movement. |
| `--accessible` | Use numbered choices, yes/no prompts and static progress. |
| `-v, --verbose` | Include subprocess commands, output and stack traces in diagnostics. |

Pipes and CI disable prompts and animations. If a command fails in JSON
mode, look for `"ok": false` and check the exit code. See
[CLI environment variables](/configuration/environment-variables#cli-output-and-automation)
for CI detection, accessibility and color settings.

## Exit codes

| Code | Meaning |
| --- | --- |
| `0` | Success, including a preview, a declined plan or no changes. |
| `1` | Unknown command, invalid option or incorrect arguments. |
| `2` | Tool failure, such as a project, file or restore error. Use `--verbose` for details. |
| `3` | Doctor found problems, a build failed under `doctor` or a REPL submission failed. |
| `124` | `repl exec` timed out waiting for a result or a host. |
| `130` | Ctrl+C or a closed REPL session canceled the command. |

## Versions

To run a specific release or try a Godot prerelease, [pin the tool
version](/cli/pinning). The project stores its package versions separately
in `Directory.Build.props`.
