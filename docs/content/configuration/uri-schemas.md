---
title: URI Schemas
description: "Register custom URI schemes on Windows and handle desktop links in a 2dog host."
tagline: "Open your game from a link and handle the request in Program.cs."
---

# URI Schemas

The generic, Avalonia, Qt, REPL, WinForms and WinUI 3 templates include URI
startup handling. From the installed directory, register your published Windows
host once. For example, for an Avalonia host generated with the name MyGame:

```powershell
.\MyGame.avalonia.exe --register-uri
Start-Process 'twodog-mygame-avalonia://level/2?mode=coop#spawn'
```

Each host's Program.cs contains its generated scheme and a subscription to
`Engine.UriOpened`. Replace the console output with your application's handler.

## Showcase


On Windows, run a published generic, WinUI 3, Qt, or Avalonia showcase executable
once with `--register-uri`. Then open a link such as
`twodog-showcase-avalonia://level/2?mode=coop#spawn`. Substitute `2dog`,
`winui`, or `qt` for `avalonia` to open the corresponding showcase.

## Custom hosts

In your own installer or host, call
`twodog.Engine.RegisterUriScheme("mygame", absoluteExePath)` with a unique scheme
and the installed host executable. Windows registers it for the current user
and launches the executable with two arguments for each link. In Program.cs,
subscribe before dispatching and consume the activation arguments before
passing other startup options to Godot.

```csharp
twodog.Engine.UriOpened += uri => LoadLevel(uri.AbsolutePath, uri.Query);
if (args is ["--open-uri", ..])
{
    if (args.Length != 2 || !twodog.Engine.DispatchUri("mygame", args[1]))
        return;
    args = [];
}
```

The handler receives a System.Uri synchronously, including OriginalString,
query and fragment. Validate game actions before acting on external input.
Store the URI until your scene is ready if the action needs Godot.
Each Windows launch handles its own activation. Other platforms can use
the same dispatch method from their native URL activation callback. On Linux,
an installed desktop entry can declare `MimeType=x-scheme-handler/mygame;`
and `Exec=/path/to/MyGame --open-uri %u`.
