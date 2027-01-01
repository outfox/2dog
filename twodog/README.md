# 2dog

Use the [2dog CLI](https://2dog.dev/dnx-2dog) to add .NET hosts to a
Godot game. A host is a .NET project that starts Godot and loads your
game. You can run the same game in a desktop window, publish it to the
web or run tests against it.

With the .NET 10 SDK or later, run `dnx 2dog` to browse commands.
Use `dnx 2dog --accessible` for numbered choices. To run the tool as
`2dog`, install it with `dotnet tool install -g 2dog`.

## Run your game on the desktop

In the folder containing `project.godot`, preview the files 2dog will
change. Replace `MyGame.2dog` with the host folder name the tool prints.

```bash
dnx 2dog add --generic --dry-run
dnx 2dog add --generic
dotnet run --project MyGame.2dog
```

2dog creates or updates the game's C# project and solution. Each host
gets a subfolder with a `.gdignore` file so Godot skips it during import.
If 2dog converts a `.sln` solution to `.slnx`, it keeps a `.sln.old` backup.

To start a new game, run `dnx 2dog new MyGame --generic` in the folder
where you want to create `MyGame`. For `dotnet new`, install
[2dog.templates](https://www.nuget.org/packages/2dog.templates).
To start Godot from your own .NET code, reference
[2dog.engine](https://www.nuget.org/packages/2dog.engine).

## Configure an existing host

Run `dnx 2dog configure` in the game folder to choose a host. To go
straight to one host, pass its folder name or project file.

```bash
dnx 2dog configure MyGame.2dog --show
dnx 2dog configure MyGame.2dog --show -c Debug
dnx 2dog configure MyGame.2dog --gdscript il --dry-run
dnx 2dog configure MyGame.2dog --gdscript il
```

Type to find a setting in a long menu. A star marks a pending change
and the row shows the old value. Choose **Review changes** before saving.

To switch the game, hosts and attached scripts to .NET 11 while keeping
your 2dog package versions, run `dnx 2dog configure --dotnet 11` in the
game folder. Use `--dotnet 10` to switch back.

Use `--gdscript contracts` to call Godot scripts through generated C#
interfaces. The experimental `il` mode also compiles supported scripts
into a .NET assembly. Both modes create a project under `.2dog-scripts/`.
Commit its project file and the host's reference to it.

| Setting | Effect |
| --- | --- |
| `--gdscript native` | Disconnect the scripts library and run scripts in Godot. |
| `--include-addons true` | Include addons in `contracts` or `il` mode. |
| `--fallback false` | Fail an IL build if any scripts need the interpreter. |
| `--throw-errors true` | Propagate exceptions from compiled scripts to the caller. |
| `--variant <name>` | Select the `debug`, `release` or `editor` engine where available. |
| `--auto-import`, `--require-import`, `--force-import` | Import assets on build, fail if the importer is missing, or rerun it on every build. |
| `--export-pack true` | Export a game pack when publishing a desktop or web host. |
| `--export-compiled true` | Use the compiled scripts manifest during IL export. |
| `--export-preset <name>` | Select an existing Godot preset or use `auto` for the platform default. |
| `--bake-shaders <methods>` | Choose renderers and optional drivers, e.g. `forward_plus:vulkan+d3d12,mobile:metal+vulkan`. Enable `shader_baker/enabled=true` in the export preset. Use `auto` for platform defaults or `none` to skip baking. |
| `--embed-pack true` | Include the pack in the desktop executable or macOS app bundle. |
| `--self-contained`, `--trim`, `--ready-to-run` | Bundle the runtime, trim unused code or precompile desktop assemblies. |
| `--single-file true` | Bundle a desktop host into one file. |
| `--native-aot true` | Compile the host ahead of time with .NET NativeAOT. |
| `--wasm-aot true` | Compile managed assemblies to WebAssembly ahead of time. |
| `--web-threads true` | Enable threading for Web or Blazor. The server must send COOP and COEP headers. |
| `--web-heap`, `--web-symbols` | Choose the initial heap size and whether to emit a symbol map. |
| `--web-strip-maps`, `--web-size-manifest` | Remove source maps or write a bundle size manifest. |
| `--web-precompress`, `--web-formats`, `--web-level`, `--web-keep-originals` | Choose how to compress and serve web assets. |
| `--gdextensions`, `--android-signing` | Package mobile extensions, export web extension symbols or use the Android signing defaults. |
| `--test-thread`, `--fail-on-errors` | Set the engine thread and Godot error checks for xUnit hosts. |

Use `--show` to see which settings a host supports. Choose either
NativeAOT or single-file publishing with the `debug` or `release` engine.

`--double-precision` affects the game and all hosts. Running
`dnx 2dog configure --reset` from the game folder restores inherited
precision. To remove one host's overrides, use
`dnx 2dog configure MyGame.2dog --reset`. The scripts project stays on
disk. See the [configuration guide](https://2dog.dev/cli/configure).

## Commands

| Command | Use it to |
| --- | --- |
| `2dog new [Name] [dir]` | Create a game and its hosts. |
| `2dog add [path]` | Add hosts to an existing game. |
| `2dog configure [path]` | Inspect, change or reset settings. |
| `2dog doctor [path]` | Diagnose project, build and machine problems. |
| `2dog update [path]` | Match the project's packages and Godot SDK to the tool, including downgrades. |
| `2dog pack list <file.pck>` | List files in an exported pack by size. |
| `2dog repl` | Attach to a running C# REPL host. |
| `2dog skill [path]` | Install project or REPL guides for coding assistants. |
| `2dog version` | Check tool and package versions. |
| `2dog help [command]` | Look up options and examples. |

## Create and update projects

Run `dnx 2dog add` to choose hosts interactively. To skip the picker,
pass a flag for each host. For example, `dnx 2dog add --web --xunit`
adds a browser host and an xUnit project. To add two hosts of the same
kind, repeat the flag with different folder names.

| Host | Flags |
| --- | --- |
| Desktop and editor | `--generic`, `--editor`, `--winforms`, `--winui`, `--avalonia`, `--qt` |
| Browser | `--web`, `--webxr`, `--blazor` |
| Mobile and MAUI | `--android`, `--ios`, `--maui` |
| Tests and interactive C# | `--xunit`, `--nunit`, `--gdunit`, `--repl` |

Without prompts or host flags, `new` and `add` select the generic and
Web hosts. Use `--no-generic` or `--no-web` to exclude either default.

| Option | Effect |
| --- | --- |
| `-n, --name <name>` | Set the project name or override the base name. |
| `-o, --output <dir>` | Choose the folder for a new project. |
| `--rename <name>` | Remove spaces from a .NET project name before adding its first host. |
| `--force` | Overwrite existing files. |
| `--double-precision true` | Use double precision across the game and hosts. Pass `false` for single precision. |
| `--web-threads true` | Enable threading for new Web and Blazor hosts. |
| `--dotnet <10\|11>` | Choose a target with `new`, switch it with `configure`, or switch it while updating packages with `update`. |
| `--no-restore` | Skip the final `dotnet restore`. |
| `--install-wasm-tools` | Install the missing `wasm-tools` workload. |
| `--install-android-workload` | Install the missing `android` workload. |
| `--update-workloads` | With `update`, install missing workloads and update installed ones for the project's SDK. |
| `--allow-dirty` | Allow `update` to run with uncommitted changes. |

## Diagnose a build

Run `dnx 2dog doctor --build MyGame.2dog -c Release` to build a host.
Use `--log <file>` to inspect an existing log. You can pass
`--configuration` instead of `-c`.

[Doctor](https://2dog.dev/cli/doctor) lists checks with `--list-checks`.
Use `--ignore <id>` to skip a finding, `--strict` to count warnings as
failures or `--offline` to skip the update check. Review the proposed
repairs before using `--fix` for safe changes or `--fix-all` to include
changes such as installing workloads.

For a custom Godot fork, check GDExtension compatibility yourself.
Doctor can compare version numbers and labels, but it can't verify
binary compatibility.

## Work with a running game

Start a REPL host with `dotnet run --project MyGame.repl`. In another
terminal, run `2dog repl hosts` to list hosts and `2dog repl exec [code]`
to run C# or node commands. Choose a host with `--pipe <name>`. Use
`-s, --session <name>` to keep state, `--timeout <seconds>` to limit
the wait and `--strict` to fail on logged Godot errors.

Use `2dog repl sessions` to list sessions and `2dog repl close <session>`
to close one. Both `2dog repl restart --pipe <name>` and
`2dog repl quit --pipe <name>` close all sessions on that host.

To install guides for a coding assistant, choose `--set 2dog`,
`--set 2dog-repl` (default) or `--set all` with `2dog skill`.
By default, `2dog skill` writes files under `.claude/skills/`. Use
`--codex` to add sections to `AGENTS.md`. Combine `--claude` and
`--codex` to write both formats.

## Use the CLI in scripts

In CI or a pipe, `dnx 2dog` prints a short command list and commands run
without prompts. Use `--dry-run` to preview changes before applying them.

| Option | Effect |
| --- | --- |
| `-y, --yes`, `--non-interactive`, `--no-input` | Use the supplied options and defaults without prompting. |
| `--json` | Write one JSON document to standard output. Implies `--yes`. |
| `-q, --quiet` | Show results and problems. |
| `--plain` | Use plain text and numbered choices. |
| `--no-color` | Turn off color and keep cursor movement. |
| `--accessible` | Use numbered choices and static progress. |
| `-v, --verbose` | Write diagnostics to standard error. |
| `-h, --help` | Show general help or help for one command. |
| `--version` | Show versions with a global install. Under `dnx`, use `dnx 2dog version`. |

A successful command exits with `0`. Usage errors return `1` and tool
errors return `2`. If restore fails, 2dog keeps the files it created.
Doctor findings and failed REPL submissions return `3`. A REPL timeout
returns `124`. Cancellation returns `130`.
