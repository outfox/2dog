---
title: URI Schemas
description: "Register custom URI schemes on Windows and handle desktop links in a 2dog host."
tagline: "Open your game from a link and handle the request in Program.cs."
---

# URI Schemas

The generic, Avalonia, Qt, REPL, WinForms and WinUI 3 templates include URI
startup handling. To let players open your game from a link after its first
launch, call `TryRegisterUriScheme` from the installed host. Use the same
scheme that your generated `Program.cs` passes to `PrepareUriStartup`.
For example, the MyGame Avalonia host can run this during ordinary startup.

```csharp
if (OperatingSystem.IsWindows() &&
    !twodog.Engine.TryRegisterUriScheme("twodog-mygame-avalonia"))
    Console.Error.WriteLine("Links to MyGame are unavailable for this user.");
```

Registration persists for the current Windows user and needs no elevation.
You can call it again on later launches. It returns `true` if this executable
already owns the registration and `false` if another handler owns the scheme,
access is denied, or the process is running through `dotnet.exe`. Choose a
scheme unique to your app and register from its installed location. A debug
copy has a different executable path.

After registration, press Windows+R and enter
`twodog-mygame-avalonia://level/2?mode=coop#spawn` to open the host.
To support links before the first launch, register during installation.
MSIX-packaged apps can declare the protocol in their package manifest.
[Windows protocol activation](https://learn.microsoft.com/en-us/windows/apps/develop/launch/handle-uri-activation-dotnet)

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
if (!twodog.Engine.PrepareUriStartup("mygame", ref args))
    return;
```

The handler receives a System.Uri synchronously, including OriginalString,
query and fragment. Validate game actions before acting on external input.
Store the URI until your scene is ready if the action needs Godot.
Each Windows launch handles its own activation. Other platforms can use
the same dispatch method from their native URL activation callback. On Linux,
an installed desktop entry can declare `MimeType=x-scheme-handler/mygame;`
and `Exec=/path/to/MyGame --open-uri %u`.
