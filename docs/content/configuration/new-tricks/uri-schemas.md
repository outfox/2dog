---
title: URI Schemes
description: "Register custom URI schemes on Windows and handle desktop links in a 2dog host."
tagline: "Open your game from a link and handle the request in Program.cs."
---

# URI Schemes

A link like `twodog-mygame-2dog://level/2?mode=coop#spawn` can open your
game at level 2. Like `mailto:`, the part before the colon tells the
operating system which app to start. Your game decides what the rest means.

## Try a link from the command line

Open `Program.cs` in your host and find the scheme passed to
`PrepareUriStartup`. Use that exact name in the links below. The generic,
Avalonia, Qt, REPL, WinForms and WinUI 3 templates already include a handler
that prints the link.

For the [generic host](/hosts/generic), try this from the directory
containing `project.godot`. Pass the link in quotes so the shell keeps
the query and fragment intact.

```bash
dotnet run --project MyGame.2dog -- \
  --open-uri "twodog-mygame-2dog://level/2?mode=coop#spawn"
```

Check the console for the complete link. Here, `uri.Host` is `level` and
`uri.AbsolutePath` is `/2`. Replace the console handler with code that
validates the destination and queues it for your game to open.

## Open links from other apps on Windows

The six desktop templates above pass `registerOnStartup: true` to
`PrepareUriStartup`. The first launch registers the executable for the
current user without administrator access. Headless launches skip registration.
MSIX packages use their manifest.

Windows keeps opening the first registered copy while its executable exists.
If you delete that build or its worktree, launch another copy with the same
executable name once to repair the link. To switch to a different build
while the first one still exists, run the preferred executable with
`--register-uri`.

```powershell
.\MyGame.2dog.exe --register-uri
```

The registration command exits without opening a game window. Press
**Win+R**, paste the sample link and press **Enter**. Windows should
open your game. Try the link again while the game is running.

Remove `registerOnStartup: true` to leave registration to an installer or
to `--register-uri`. For manual control in your app, see
[`TryRegisterUriScheme`](/api/engine#tryregisterurischeme).

To accept links before the first launch, register the executable in your
installer or declare the protocol in the [MSIX manifest](/configuration#msix-packages).
See [Windows protocol activation](https://learn.microsoft.com/en-us/windows/apps/develop/launch/handle-uri-activation-dotnet).

## Reuse the running game or start another {#single-instance-handoff-vs-new-instance}

By default, the second launch forwards the link to the running game and
exits. The first instance receives `UriOpened` and its window comes forward.
This uses a per-user named pipe. Headless launches skip the listener.

If each link should open a separate game, change the existing startup call
in `Program.cs`.

```csharp
if (!twodog.Engine.PrepareUriStartup("twodog-mygame-2dog", ref args,
        registerOnStartup: true, mode: twodog.UriActivationMode.NewInstance))
    return;
```

## Custom hosts

Subscribe before processing startup arguments. A link can arrive before
the scene loads, and later links can arrive on the pipe listener thread.
Queue them for the game thread and validate them before changing scenes.

```csharp
var links = new System.Collections.Concurrent.ConcurrentQueue<Uri>();
twodog.Engine.UriOpened += links.Enqueue;
if (!twodog.Engine.PrepareUriStartup("twodog-mygame-2dog", ref args,
        registerOnStartup: true))
    return;
```

Pass the remaining `args` to Godot. A `false` result means the host should
exit without starting the engine.

On Windows, an installer can call
`twodog.Engine.RegisterUriScheme("twodog-mygame-2dog", absoluteExePath)`.
On Linux, add these entries to your application's `.desktop` file.

```ini
MimeType=x-scheme-handler/twodog-mygame-2dog;
Exec=/path/to/MyGame --open-uri %u
```

On platforms that provide a native URL callback, pass the link to
[Engine.DispatchUri](/api/engine#uri-schemes).
