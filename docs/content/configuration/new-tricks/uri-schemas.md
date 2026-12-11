---
title: URI Schemas
description: "Register custom URI schemes on Windows and handle desktop links in a 2dog host."
tagline: "Open your game from a link and handle the request in Program.cs."
---

# URI Schemas

A custom URI scheme tells the operating system to open links with your prefix
(such as `mygame://level/2?mode=coop#spawn`) with your game, much like `mailto:`
opens a mail client. When a player clicks a matching link in a browser, chat
app, or launcher, the OS starts your executable and passes the full URI to it.

The generic, Avalonia, Qt, REPL, WinForms, and WinUI 3 templates already wire up
`PrepareUriStartup` and `Engine.UriOpened` in `Program.cs`. Replace the
generated console handler with your own, and call `TryRegisterUriScheme` from
the installed host on Windows with the same scheme:

```csharp
if (OperatingSystem.IsWindows() &&
    !twodog.Engine.TryRegisterUriScheme("twodog-mygame-avalonia"))
    Console.Error.WriteLine("Links to MyGame are unavailable for this user.");
```

Registration persists per user without elevation and is safe to repeat, but
returns `false` under `dotnet.exe` or if another app owns the scheme. Register
from the installed executable (not a debug copy), then test with `Win+R` and
`twodog-mygame-avalonia://level/2?mode=coop#spawn`. To support links before
first launch, register during installation or declare the protocol in an MSIX
manifest ([Windows protocol activation](https://learn.microsoft.com/en-us/windows/apps/develop/launch/handle-uri-activation-dotnet)).

## Custom hosts

Register your scheme from an installer with
`twodog.Engine.RegisterUriScheme("mygame", absoluteExePath)` on Windows, or a
`.desktop` entry with `MimeType=x-scheme-handler/mygame;` and
`Exec=/path/to/MyGame --open-uri %u` on Linux. In `Program.cs`, subscribe before
calling `PrepareUriStartup` so activation arguments are consumed before Godot
sees them:

```csharp
twodog.Engine.UriOpened += uri => LoadLevel(uri.AbsolutePath, uri.Query);
if (!twodog.Engine.PrepareUriStartup("mygame", ref args))
    return;
```

`UriOpened` runs synchronously with a `System.Uri`. Validate external input and
save the URI until your scene is ready if needed. Other platforms can call
`Engine.DispatchUri` from their native URL callback; see
[Engine URI schemes](/api/engine#uri-schemes) for full API details.
