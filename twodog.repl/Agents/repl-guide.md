# Working in a live 2dog editor or game

People and agents can share one running Godot editor or game. Each process
has a pipe. Each named session on that pipe has its own variables, selection
and scratch windows. All sessions share one scene tree and resource cache.

## Connect

Run the discovery commands first. Replace PIPE with the exact pipe name
and NAME with a session you own. Use `dnx 2dog` if the tool is not installed.

```bash
2dog repl hosts --json
2dog repl sessions --pipe PIPE
2dog repl exec --pipe PIPE -s NAME --timeout 30 '(Godot.Engine.IsEditorHint(), scene?.SceneFilePath, worlds.Names)'
```

- Match `repl.hosts[]` by project path, `editor`, display and PID. Use its
  exact `pipe` on every call. Pick a new session name for your work.
- In the editor, use `cd EditorInterface.Singleton.GetEditedSceneRoot()`
  with a scene tab open. Select again when the user changes tabs. In a game
  use `cd scene` once a scene is loaded. On an empty host start at `root`.
- Check `pwd` and `ls -d 1` before changing anything. A live edit can affect
  everyone in the editor. Use a scratch window for experiments.
- Keep your session name. `-s NAME` keeps your variables, selected
  node and worlds between calls. Without `-s`, every call starts fresh.
- Always pass `--timeout`. Exit codes: `0` ok, `1` bad command line, `2` no host
  or the connection broke, `3` a submission failed, `124` timed out.
- Add `--strict` to fail on Godot errors and warnings, and `--json` for a
  structured report (values, output, Godot log, and listings as trees).
- Code that starts with `-` goes after `--`, as in
  `2dog repl exec --pipe PIPE -s NAME --timeout 30 -- -1 + 2`.

## Launch if needed

Reuse the requested host if it is listening. Otherwise locate the REPL
project by its `2dog.repl` package reference. If the project needs a new
host, preview `dnx 2dog add --repl --dry-run` before adding it. Run one of
these from the project directory and leave it running. Pick a unique pipe
name and wait until it appears in `2dog repl hosts --json`.

```bash
# Share a Godot editor with the user
dotnet run --project MyGame.repl -c Editor -- --editor --repl-listen mygame-editor
# Show an empty game window and watch C# edits
dotnet watch --project MyGame.repl run -- --repl-empty --repl-listen mygame-lab
```

Omit `--repl-empty` to run the configured main scene. With an empty root,
use `tree.ChangeSceneToFile("res://main.tscn")` to start the game later.
An editor started outside a REPL host has no REPL pipe.

## The globals

| Name | What it is |
| --- | --- |
| `tree` | The `SceneTree`. There is no `GetTree()` at the top level. |
| `root` | The root `Window`. |
| `scene` | The current game scene. |
| `here` | The node selected with `cd`; `$` paths start here. |
| `world`, `worlds` | Scratch worlds in windows of their own, beside the game. |
| `ct` | Cancellation for the running submission; pass it to waits. |
| `engine` | The 2dog `Engine`. |

`System`, `System.Linq`, `System.Collections.Generic`, `System.Threading`,
`System.Threading.Tasks` and `Godot` are imported. `Timer` means `Godot.Timer`.

## Nodes

- `$Player` is the node `Player` below `here`, typed as its live class, so
  `$Player.Velocity` compiles. `$/root/Main/Player` is absolute and
  `$["My Node"]` takes spaces and punctuation.
- `$Name` does not search the tree: use `ls` to find paths.
- `ls`, `ls $Enemies`, `ls -d 1` (one level), `ls /root/Main`.
- `cd $Main`, `cd /root/Main`, `cd ..`, `cd /`, `pwd`.
- `rm $Enemy` frees a node; `cp $A $Parent` duplicates; `mv $A $Parent` moves;
  `mv $A "NewName"` renames.
- Values print as C# literals; nodes print as `<Area2D> /root/Main/Player`.

## Submissions and timing

- Consecutive C# statements in one call join into one submission: it compiles
  once, runs without frames in between, and runs not at all on a compile error.
- A line without a trailing semicolon ends a submission and prints its value.
- Node commands (`cd`, `ls`, ...) and `:` lines are submissions of their own;
  frames may pass between submissions.
- `#load "file.csx"` runs a whole file as one submission.
- Wait for frames with `await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);`
  and pass `ct` to `Task.Delay`.
- Every session shares the engine thread. A long synchronous loop freezes the
  game for everyone: keep each call short. Loops check `ct`, so a timeout stops
  them; `await tree.ToSignal(...)` cannot be cancelled and keeps running after a
  timeout, with your session busy until it ends. Check `2dog repl sessions
  --pipe PIPE` and inspect the result before retrying a change.

## Compare two windows

Use the same pipe and session throughout. Replace the scene and node paths.
Check `worlds.Names` before creating windows. To use different names, call
`worlds.Compare("res://main.tscn", "before", "after");`.

```bash
2dog repl exec --pipe PIPE -s NAME --timeout 30 'worlds.Compare("res://main.tscn");'
2dog repl exec --pipe PIPE -s NAME --timeout 30 'cd worlds["right"].Scene'
2dog repl exec --pipe PIPE -s NAME --timeout 30 '$Player.Position += Vector2.Right * 10;'
```

The windows are named `left` and `right`. Each has its own physics worlds.
Duplicate a shared material before editing it for just one side. Use
`worlds["left"].Scene` to inspect the baseline. `scene` still means the game.
For local input, send events directly to the target viewport. For example,
send a space key press and release to the right window's input handlers.

```csharp
var target = worlds["right"].Viewport;
target.PushInput(new InputEventKey { Keycode = Key.Space, Pressed = true }, true);
target.PushInput(new InputEventKey { Keycode = Key.Space, Pressed = false }, true);
```

Use `root` for the main window. The second argument selects local coordinates
for pointer events. Global `Input` polling is separate from viewport events.

## Reload edits

- After saving a resource, call `reload("res://material.tres");`. The cache
  is shared. Reimport changed source assets in the editor first.
- After editing a scene, run `worlds["right"].Reload();` and repeat `cd`.
  This replaces the right instance. Old references to its nodes expire.
- For GDScript use `reload("res://player.gd");` to keep instance state.
- For C# run the Debug host under `dotnet watch` as above. Check `hotReload`
  in the host listing, edit a method body, wait for the watcher's confirmation
  and verify behavior on the live node. Unsupported edits can require a
  process restart. Recheck the PID and session list before continuing.

## Behavior that runs every frame

To try behavior without editing a compiled script, use C# events.

```csharp
var step = Callable.From(() => { $Player.Position += Vector2.Right; });
tree.Connect(SceneTree.SignalName.ProcessFrame, step);   // runs every frame
$Player.SetMeta("step", step);
```

- Handlers keep running after your call, and today also after `:reset` and
  `2dog repl close`. Keep a way to remove them, as above: the `Callable` in
  node metadata lets any session run `tree.Disconnect(SceneTree.SignalName.ProcessFrame,
  $Player.GetMeta("step").AsCallable())`. C# events (`tree.ProcessFrame += ...`)
  work too, but only the delegate you added removes them again.
- Look nodes up by path inside handlers, or check `GodotObject.IsInstanceValid`:
  someone may replace the node you captured.
- Read tunable values from metadata (`$Player.GetMeta("speed").AsSingle()`),
  so anyone can change them live without re-sending the handler.
- Exceptions and prints from handlers do not come back to `exec`; they go to
  the host's console and to Godot's log at
  `OS.GetUserDataDir() + "/logs/godot.log"`.

## Sharing the game

- Session variables are private. Share state through nodes and their
  metadata (`SetMeta`, `GetMeta`); a `Callable` in metadata can be called from
  any session.
- Agree on node paths first and only change nodes you own.
- Never close another session or free `root` or the main scene.
- `Input.ActionPress` is global. Release what you press in a `finally`.

```csharp
try { Input.ActionPress("ui_left"); for (var i = 0; i < 10; i++) await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame); }
finally { Input.ActionRelease("ui_left"); }
```

## Capture frames and movies

Use a windowed host. Run these as separate submissions. Each waits for a
draw and returns an absolute host path. Choose a fresh directory per take.

```csharp
await capture(root, "user://shot.png")
await capture(worlds["right"].Viewport, "user://take01", 120)
```

Open the PNG to inspect it. For a silent movie, use the returned directory
in place of TAKE. The frame rate sets playback speed.

```bash
ffmpeg -framerate 30 -i "TAKE/%06d.png" -pix_fmt yuv420p take01.mp4
```

## Finish or diagnose a host

Close just your session with `2dog repl close NAME --pipe PIPE` when its
windows are no longer needed. Only with the user's authorization, use
`2dog repl restart --pipe PIPE` to restart Godot or `2dog repl quit --pipe PIPE`
to stop it. Both discard everyone's sessions and unsaved work. Restart keeps
the .NET process. Wait for a new `listeningSince` before reconnecting.

If asked for a memory dump, confirm the PID with `2dog repl hosts --json`
and run `dotnet-dump collect -p PID --type Full -o PATH` before quitting.
Dumps can contain secrets. Keep them private.

## Shell notes

- Quote code in single quotes, or pass it on stdin with `-` and a quoted
  heredoc (`<<'EOF'`).
- Git Bash on Windows turns `/root/Main` arguments into Windows paths: set
  `MSYS_NO_PATHCONV=1`, or use a heredoc.

```bash
2dog repl exec --pipe PIPE -s NAME --timeout 30 - <<'EOF'
var start = $Player.Position;
$Player.Position += Vector2.Right * 10;
$Player.Position - start
EOF
```
