# Working in a live 2dog game or editor

A pipe identifies a running Godot editor or game. A session on that pipe
keeps your variables, selected node, and scratch windows between commands.
Everyone on the same pipe shares the scene tree and cached resources.

## Connect to a running host

Run `2dog repl hosts --json`. If you haven't installed the tool, use
`dnx 2dog` in place of `2dog`. Find your project in `repl.hosts` and check
`editor`, `display`, and `pid` to distinguish hosts for the same project.

Replace `mygame-lab` with the exact `pipe` value. List the sessions first
so you can pick an unused name. Here, `compare` is the new session.

```bash
2dog repl sessions --pipe mygame-lab
2dog repl exec --pipe mygame-lab -s compare --timeout 30 'ls -d 1'
```

The second command lists the children of the root window. Keep using
`-s compare` to continue that session. Without `-s`, each call starts fresh.
Quote the code with single quotes so the shell leaves `$` paths intact.

For an interactive prompt, run `2dog repl --pipe mygame-lab`. The prompt
has its own session. To follow the examples there, enter just the code
inside the single quotes.

## Start a host if the project isn't listed

An editor launched outside a REPL host has no pipe. Look for a project that
references `2dog.repl`. If you need to add one, preview the changes with
`dnx 2dog add --repl --dry-run` before running `dnx 2dog add --repl`.

Run one of these commands from the project directory. Substitute the host
project's path for `MyGame.repl` and choose a unique pipe name.

To share an editor with the user, launch it through the REPL host.

```bash
dotnet run --project MyGame.repl -c Editor -- --editor --repl-listen mygame-editor
```

To open an empty game window and watch for C# changes, run this instead.
Omit `--repl-empty` to load the project's main scene at startup.

```bash
dotnet run --project MyGame.repl -c Editor -- --repl-empty --repl-listen mygame-lab
```

Leave the host running. In a second terminal, check `2dog repl hosts --json`
for the new pipe before connecting.

## Find the node you want to change

| Where you're working | What to enter |
| --- | --- |
| Editor with a scene tab open | `cd EditorInterface.Singleton.GetEditedSceneRoot()` |
| Game with a scene loaded | `cd scene` |
| Empty game or root window | `cd /` |

In the editor, repeat the selection when you switch tabs. In an empty game,
`tree.ChangeSceneToFile("res://main.tscn")` starts the scene. Wait for it to
load before you run `cd scene`.

Check `pwd` and `ls -d 1` before editing. The selected node is `here`.
If it leaves the tree, the selection returns to `root`. Use `cd ..` to go
up one level or `cd /root/Main` to select a node by its full path.

`$Player` finds a child named `Player` under `here`. Paths are case-sensitive.
Use `$["My Node"]` for names with spaces and `$/root/Main/Player` for an
absolute path. The REPL infers the node's C# type, so you can read properties
such as `$Player.Position` directly.

Agree on which nodes you can change. `cp $A $Parent` duplicates a subtree,
`mv $A $Parent` moves it, and `mv $A "NewName"` renames it. `rm $A` frees
the node and its descendants. Never free `root` or the main scene.

## Compare two copies of a scene

On a windowed host, `worlds.Compare` opens two copies side by side. Replace
`res://main.tscn` with your scene path. If `worlds.Names` already includes
`left` or `right`, pass two unused names after the path and use those names
below.

```bash
2dog repl exec --pipe mygame-lab -s compare --timeout 30 'worlds.Compare("res://main.tscn");'
2dog repl exec --pipe mygame-lab -s compare --timeout 30 'cd worlds["right"].Scene'
2dog repl exec --pipe mygame-lab -s compare --timeout 30 'ls -d 1'
```

If the right scene has a 2D child named `Player`, move it ten pixels and
print the displacement. In Bash, pass several lines to `exec` with a quoted
heredoc. This also keeps Git Bash from converting paths like `/root/Main`
to Windows paths.

```bash
2dog repl exec --pipe mygame-lab -s compare --timeout 30 - <<'EOF'
var start = $Player.Position;
$Player.Position += Vector2.Right * 10;
$Player.Position - start
EOF
```

The left copy keeps its original player position. Each window has its own
physics simulation, but both use the same singletons and cached resources.
To edit a material on one side, duplicate it and assign the copy first.

Use `worlds["left"].Scene` to inspect the other copy. The variable `scene`
still refers to the game's current scene.

## Send input to one window

Send a press and release to the right window's input handlers through its
viewport. Use `root` for the main window. For pointer events, the second
argument to `PushInput` tells Godot the coordinates are local to the viewport.

```csharp
var target = worlds["right"].Viewport;
target.PushInput(new InputEventKey { Keycode = Key.Space, Pressed = true }, true);
target.PushInput(new InputEventKey { Keycode = Key.Space, Pressed = false }, true);
```

Code that polls `Input` reads global state. `Input.ActionPress` affects all
windows. If you need it, release the action in a `finally` block.

## Capture a frame or record a movie

On a windowed host, run the following expressions separately. The first
saves the next frame from the main window. The second saves 120 frames
from the right window as numbered PNGs starting at `000000.png`. Use a new
directory for each take.

```csharp
await capture(root, "user://shot.png")
await capture(worlds["right"].Viewport, "user://take01", 120)
```

Each call prints the absolute path on the host. To make a silent movie,
replace `TAKE` with the directory the second call printed. At 30 frames per
second, the 120 frames play for four seconds.

```bash
ffmpeg -framerate 30 -i "TAKE/%06d.png" -pix_fmt yuv420p take01.mp4
```

## Reload a scene, resource, or script

- To load a saved scene into the right window, run `worlds["right"].Reload();`.
  This replaces its nodes. Run `cd worlds["right"].Scene` again and look up
  any nodes you saved in variables. The left instance stays open.
- To update a material wherever the host uses it, run
  `reload("res://material.tres");`. If you changed a source asset, reimport
  it in the editor first.
- To reload GDScript and keep the state of existing instances, run
  `reload("res://player.gd");`.
- Local Editor and Debug hosts start watching C# automatically when
  interactive or listening. Use `--no-hot-reload` to opt out. Check
  `hotReload` in the host listing for runtime support. After editing a method
  body, wait for the watcher to confirm the update and try the method on a
  running node. If the edit requires a process restart, check the pipe, PID,
  and sessions again before continuing.

## Run C# from a script

Pass C# to `exec` as a quoted argument or on standard input. If the code
starts with a minus sign, put `--` before it. Use `#load "file.csx"` to run
a local file as one submission.

Consecutive statements compile together and run without a frame between
them. A line without a trailing semicolon ends the submission and prints
its value, as in the displacement example. If compilation fails, no code
in that submission runs. Node commands and commands starting with `:` run
separately. Frames can pass between submissions.

Use `tree` for the `SceneTree` and `engine` for the 2dog host. The REPL
imports `Godot`, `System`, `System.Collections.Generic`, `System.Linq`,
`System.Threading`, and `System.Threading.Tasks`. `Timer` means `Godot.Timer`.

### Wait for a frame or handle a timeout

Synchronous code blocks Godot for everyone. To let the game advance, use
`await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);`. Pass the
submission's cancellation token `ct` to waits that accept it, such as
`await Task.Delay(100, ct);`.

Set `--timeout` in seconds on each call. The time includes waiting in the
queue. A signal wait can continue after a timeout. Before retrying an edit,
check `2dog repl sessions --pipe mygame-lab` and inspect the node to see
whether the change took effect.

For scripts, `--json` returns results, logs, and node listings as structured
data. Add `--strict` to treat Godot errors and warnings as failures.

| Exit code | Meaning |
| --- | --- |
| `0` | All submissions succeeded |
| `1` | Invalid command line |
| `2` | Host unavailable, connection lost, or request refused |
| `3` | A submission failed. Later submissions didn't run. |
| `124` | Request timed out |
| `130` | Ctrl+C or session closure canceled the request |

## Run code on each frame

Signal handlers can keep running after `:reset` or session closure. To let
another session disconnect a handler, store the callable on `root`
under a unique metadata key. With the right scene selected, this moves
its 2D player one pixel per frame.

```csharp
var player = $Player;
var step = Callable.From(() => {
    if (GodotObject.IsInstanceValid(player)) player.Position += Vector2.Right;
});
root.SetMeta("compare_step", step);
tree.Connect(SceneTree.SignalName.ProcessFrame, step);
```

Look in the host console or Godot's log for output and exceptions from the
handler. Disconnect the handler and remove its metadata before reloading
the scene or closing the session.

```csharp
tree.Disconnect(SceneTree.SignalName.ProcessFrame, root.GetMeta("compare_step").AsCallable());
root.RemoveMeta("compare_step");
```

## Close your session or restart the host

When you're done with the comparison, run
`2dog repl close compare --pipe mygame-lab`. This closes your scratch
windows and discards your variables. Leave other people's sessions open.

If the user requests a full memory dump, confirm the PID with
`2dog repl hosts --json` before quitting. With `dotnet-dump` installed, run
`dotnet-dump collect -p PID --type Full -o PATH` using that PID and a private
output path. The dump can contain secrets from any session.

Get the user's permission and save work before restarting or quitting.
Both commands discard all sessions and any unsaved changes.

- `2dog repl restart --pipe mygame-lab` restarts Godot in the same .NET
  process. Wait for `listeningSince` to change in the host listing before
  reconnecting. Loaded assemblies and .NET static state survive.
- `2dog repl quit --pipe mygame-lab` stops the host and its automatic
  watcher. A separately launched `dotnet watch` can start it again on the next edit.
