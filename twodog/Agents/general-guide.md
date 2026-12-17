# Working on a 2dog project

Use this guide for project setup, host code, builds, tests and upgrades.
For changes in a running editor or game, use the `2dog-repl` skill or
enter `:help agents` in the REPL.

## Find the game and its hosts

Start in the directory containing `project.godot`. The game project owns
the scenes, resources and gameplay scripts. Nested .NET projects own the
entry points for desktop, editor, web, mobile and test hosts. Inspect their
project references and `GodotProjectDir` before choosing a build target.
Folder names can differ from the examples below.

Keep host folders out of Godot's import scan with `.gdignore` and out of
the game's C# compile globs with `DefaultItemExcludes`. If a build reports
duplicate entry points or assembly attributes, check both the game and host
project files before changing generated code.

## Create or extend a project

Run `dnx 2dog new MyGame --generic --xunit` from the parent directory for a
new desktop game with tests. For an existing game, use `add` from its root.
Pass the requested host flags explicitly. A value after a host flag sets a
custom folder and can create a second host of the same kind.

```bash
dnx 2dog add --web --dry-run
dnx 2dog add --web
```

Check the plan for changes to the game project, solution, SDK and package
versions. Preserve customized hosts. Use `--force` only when replacing
existing files is intended.

## Build and run the affected host

```bash
dotnet build MyGame.2dog
dotnet run --project MyGame.2dog -- --audio-driver Dummy
dotnet publish MyGame.web -c Release
```

Pass Godot arguments after `--`. Use `--headless` for logic checks and a
window for rendering or input that needs a display. Build the target host
explicitly when verifying platform changes. A solution build can skip hosts.

For a custom desktop loop, create one `twodog.Engine` in a `using` scope.
Call `Start()` once, then `Update()` until it returns false, or call `Run()`
after startup. Keep engine access and disposal on the owner thread. Wait
for shutdown before creating another instance.

## Test with Godot

Check the root `global.json` for the test runner. Generated hosts use
Microsoft.Testing.Platform, for example `dotnet test --project MyGame.xunit`.
If `--project` is rejected, check `layout.test-runner` in the doctor report
and preserve any existing SDK pin.

Use the project's existing fixture. xUnit collections share an engine,
NUnit fixtures start their own, and GdUnit runs GDScript suites in a private
copy of the game. C# fixtures skip the main scene. Load the scene under test,
advance frames for deferred work, and clean up nodes and signal handlers.

## Diagnose failures and align versions

```bash
dnx 2dog doctor --json
dnx 2dog doctor --build MyGame.web -c Release
dnx 2dog doctor --log build.log
```

Use the first command for project findings, the second to reproduce a
host build failure, or the third for an existing log. Review the finding
IDs before applying fixes. Rebuild and rerun the affected tests afterwards.

The running CLI determines the target of `update`. Check the project's
`Directory.Build.props`, `Godot.NET.Sdk` and `global.json` first. For a
specific release, replace VERSION in `dnx 2dog@VERSION update --dry-run`.
An older tool can downgrade the project. Apply the intended version on a
clean working tree and verify the game and affected hosts together.
