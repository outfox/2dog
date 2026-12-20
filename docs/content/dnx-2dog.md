---
title: dnx 2dog
description: "Use the 2dog CLI to create a game, add hosts or diagnose build failures."
tagline: "Choose host flags and preview changes to your project."
---

# `dnx 2dog`

Run `dnx 2dog` to browse commands or `dnx 2dog new MyGame` to start a game.
In the directory containing `project.godot`, use `dnx 2dog add` to choose
[hosts](/hosts/) and [`dnx 2dog configure`](/cli/configure) to change their
settings. If the project won't build, run `dnx 2dog doctor`.

![Illus. Moritz Voss: a white anthro dog in a hacker hoodie getting pulled on the leash by their blue robot dog](img/2dog-terminal.png)

## Installation

The [.NET 10 SDK](https://dotnet.microsoft.com/download) includes `dnx`, short for `dotnet tool execute`.
This command runs the [2dog tool](https://www.nuget.org/packages/2dog/)
on demand. For example, preview the changes for a Web host without
writing files.

```bash
dnx 2dog add --web --dry-run
```

If you prefer the shorter `2dog` command, install the tool globally.
The [`dotnet new` templates](https://www.nuget.org/packages/2dog.templates/)
are a separate package.

```bash
dotnet tool install -g 2dog
```

### What changes in an existing project

The project folder stays the solution root. Hosts go in subfolders that
Godot ignores. The CLI can edit `.csproj` files, `project.godot`, the
solution and `Directory.Build.props` in place.

During interactive setup, the tool prompts before migrating `.sln` to
`.slnx` and keeps a `.sln.old` backup. It also prompts before
[renaming a .NET project](/known-issues/spaced-project-names) with `--rename`.

## Commands

| Command | Description |
|---------|-------------|
| [`2dog new`](/cli/new) | Create a Godot project with 2dog hosts |
| [`2dog add`](/cli/add) | Add hosts to an existing Godot project |
| [`2dog configure`](/cli/configure) | Inspect, change or reset a host's build settings |
| [`2dog doctor`](/cli/doctor) | Check the project and machine, apply fixes, explain logs |
| [`2dog update`](/cli/update) | Align the project's 2dog packages with this tool's versions |
| [`2dog pack`](/cli/pack) | Inspect exported `.pck` files |
| [`2dog repl`](/cli/repl) | Attach to a running REPL host or execute code from scripts and agents |
| [`2dog skill`](/cli/skill) | Install the project guide, live REPL guide or both with `--set` |
| [`2dog version`](/cli/version) | Print tool and package versions |
| [`2dog help`](/cli/help) | Show usage or help for one verb |

Run `dnx 2dog` to open the command menu. Use the arrow keys and Enter,
or run `dnx 2dog --accessible` for numbered choices. Choose **help** to browse
examples and options. Press Ctrl+C to cancel a prompt.

Piping the output or running in CI prints a short command list. For the
full reference, run `dnx 2dog help`. For one command, try
`dnx 2dog help configure`.

### Install missing workloads

Before restoring packages, `new` and `add` can offer to install `wasm-tools`
for browser builds or `android` for Android builds. If restore fails, the
tool keeps the files it created and exits with code `2`.
See [restore errors](/troubleshooting#dotnet-restore-failed).

In CI, in a pipe, or with `--yes`, use `--install-wasm-tools` or
`--install-android-workload` to install without a prompt. `--no-restore`
skips the offers. A dry run skips workload checks and installation.

To update installed workloads, run `dnx 2dog update --update-workloads`.

## Host flags

Already know what you want? Pass a flag to `new` or `add` for each host you want. To create two of
the same kind, repeat the flag with different folder names.

```bash
dnx 2dog add --generic MyGame.client --generic MyGame.server
```

Without host flags, the tool asks you to choose. In unattended runs it
adds the generic and Web hosts by default. Include a test flag explicitly
if you want tests.

| Option | Description |
|--------|-------------|
| `--generic [folder]` | [Generic .NET host](/hosts/generic) with your own `Main()` |
| `--editor [folder]` | [Editor host](/hosts/editor) that always opens the Godot editor |
| `--web [folder]` | [Web host](/hosts/web) |
| `--webxr [folder]` | [WebXR host](/hosts/webxr) |
| `--xunit [folder]` | [xUnit test project](/hosts/xunit) |
| `--gdunit [folder]` | [GdUnit GDScript test project](/hosts/gdunit) |
| `--nunit [folder]` | [NUnit test project](/hosts/nunit) |
| `--repl [folder]` | [C# REPL host](/hosts/repl) |
| `--winforms [folder]` | [WinForms host](/hosts/winforms); Windows-only |
| `--winui [folder]` | [WinUI 3 host](/hosts/winui); builds only on Windows |
| `--avalonia [folder]` | [Avalonia host](/hosts/avalonia) |
| `--qt [folder]` | [Qt Quick host](/hosts/qt); needs CMake, Ninja, and a C++ toolchain |
| `--blazor [folder]` | [Blazor Web App host](/hosts/blazor); needs `wasm-tools` |
| `--maui [folder]` | [MAUI host](/hosts/maui); Windows, Android, and iOS; needs MAUI workloads |
| `--android [folder]` | [Android host](/hosts/android); experimental, needs `android` workload |
| `--ios [folder]` | [iOS host](/hosts/ios); experimental, needs `ios` workload and a Mac with Xcode |
| `--no-<host>` | Exclude a default host (such as `--no-generic`, `--no-web`) |

## Build options

Choose precision and browser threading with `new` or `add`. Use `--dotnet`
with `new` or `update`.

| Option | Description |
|--------|-------------|
| `--double-precision [true\|false]` | Use matching `.double` engine, bindings, and native packages across the game and all hosts |
| `--web-threads [true\|false]` | Enable experimental multithreading for Web and Blazor hosts created in this run |
| `--dotnet <10\|11>` | `new`: target .NET 10 (default) or .NET 11; `update`: move the game and all hosts |

New projects start with .NET 10, single precision and one browser thread.
When adding a host, 2dog matches the game's .NET version and preserves
its precision unless you explicitly change it. Double precision also
requires a matching Godot editor.

To change threading later, set `WasmEnableThreads` in the Web or Blazor
project.
[Threaded sites](/hosts/web#multithreading) need cross-origin isolation
headers on the server.

## Global options

Put global options before or after the command name. For example,
`2dog --json add` and `2dog add --json` have the same effect.

| Option | Description |
|--------|-------------|
| `-y, --yes` | Do not prompt; use flags and defaults (also `--non-interactive`, `--no-input`) |
| `-h, --help` | Show help, or help for the named verb |
| `--version` | Print tool and package versions when installed globally; under `dnx`, use `dnx 2dog version` (`dnx` consumes `--version` itself) |

Separate a value from its option with a space or `=`, as in `--name MyGame`
or `--name=MyGame`. Use `--` to end option parsing. If you mistype a
command or option, the CLI suggests corrections.

## Output

| Option | Description |
|--------|-------------|
| `--json` | Single JSON document on stdout, nothing on stderr, even on failure (`"ok": false`); implies `--yes` |
| `-q, --quiet` | Results and problems only: no header, plan, progress, or next steps |
| `--plain` | No color, no cursor movement, ASCII markers (also `TERM=dumb`) |
| `--no-color` | No color; keeps cursor movement (also `NO_COLOR`) |
| `--accessible` | Numbered choices and yes/no prompts, no spinners (also `TWODOG_ACCESSIBLE=1`) |
| `-v, --verbose` | Extra diagnostics on stderr: subprocess commands, output, and stack traces |

Reports go to standard output. Diagnostics and progress go to standard
error. Use `--json` to parse the result in a script, or redirect diagnostics
to keep a separate log.

```bash
dnx 2dog add --dry-run --json | jq .
dnx 2dog doctor 2>errors.log
```

Pipes and CI disable prompts and animations, use ASCII markers and report
default choices with `note:`. See [CLI environment variables](/configuration/environment-variables#cli-output-and-automation)
for CI detection and color settings.

## Exit codes

| Code | Meaning |
|------|---------|
| `0` | Success, including `--dry-run`, "Nothing to do", and a declined plan |
| `1` | Usage error: unknown option or verb, missing value, or wrong argument count |
| `2` | Tool error: invalid project state, I/O or XML failure, failed subprocess (including restore), or unexpected exception (`--verbose` adds the stack trace) |
| `3` | `doctor`: findings remain (warnings too under `--strict`), `--build` failed, or `--log` found a problem; `repl exec`: submission failed |
| `124` | `repl exec`: `--timeout` expired or host did not answer |
| `130` | Canceled by Ctrl+C or REPL session closure |

## Versions

To run a specific release or try a Godot prerelease, [pin the tool
version](/cli/pinning). The project stores its package versions separately
in `Directory.Build.props`.
