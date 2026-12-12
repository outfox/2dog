---
title: URI Schemes
description: "Register custom URI schemes on Windows and handle desktop links in a 2dog host."
tagline: "Open your game from a link and handle the request in Program.cs."
---

# URI Schemes

A custom URI scheme maps links with your prefix (such as `mygame://level/2?mode=coop#spawn`) to your executable, similar to `mailto:`. Clicking a matching link in a browser, chat app, or launcher starts your host (or hands the link to an already-running instance) and passes the full URI to it.

The generic, Avalonia, Qt, REPL, WinForms, and WinUI 3 templates wire up `PrepareUriStartup` and `Engine.UriOpened` in `Program.cs`. Replace the generated console handler with your own, and call `TryRegisterUriScheme` from the installed host on Windows:

```csharp
if (OperatingSystem.IsWindows() &&
    !twodog.Engine.TryRegisterUriScheme("twodog-mygame"))
    Console.Error.WriteLine("Links to MyGame are unavailable for this user.");
```

Registration persists per user without elevation and is idempotent, but returns `false` under `dotnet.exe` or if another app owns the scheme. Register from the installed executable (not a debug run), then test via `Win+R` with `twodog-mygame://level/2?mode=coop#spawn`. To handle links before first launch, register in your installer or declare the protocol in an [MSIX manifest](/configuration#msix-packages) ([Windows protocol activation](https://learn.microsoft.com/en-us/windows/apps/develop/launch/handle-uri-activation-dotnet)).

## Single-instance handoff vs. new instance

By default (`UriActivationMode.ReuseRunningInstance`), `PrepareUriStartup` listens on a per-user named pipe for your scheme (skipped on headless launches). Clicking another matching link while the game is running forwards the URI to that instance, raises `Engine.UriOpened`, brings its window to the foreground, and exits the second launch immediately.

Pass `UriActivationMode.NewInstance` to open a separate process for every link instead:

```csharp
if (!twodog.Engine.PrepareUriStartup("mygame", ref args, twodog.UriActivationMode.NewInstance))
    return;
```

## Custom hosts

Register from an installer with `twodog.Engine.RegisterUriScheme("mygame", absoluteExePath)` on Windows, or a `.desktop` entry on Linux with `MimeType=x-scheme-handler/mygame;` and `Exec=/path/to/MyGame --open-uri %u`. Subscribe before calling `PrepareUriStartup` in `Program.cs` so activation arguments are consumed before Godot parses `args`:

```csharp
twodog.Engine.UriOpened += uri => LoadLevel(uri.AbsolutePath, uri.Query);
if (!twodog.Engine.PrepareUriStartup("mygame", ref args))
    return;
```

`UriOpened` runs synchronously with a `System.Uri` (on the pipe listener thread for links handed off from later launches). Validate external input, keep the handler thread-safe, and buffer the URI until your scene is ready if needed. On other platforms, forward native URL callbacks through `Engine.DispatchUri`; see [Engine URI schemes](/api/engine#uri-schemes) for full API details.
