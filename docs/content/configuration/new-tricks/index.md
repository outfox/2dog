---
title: Want a little extra?
description: "New Tricks are 2dog features that go beyond what official Godot provides, such as Forward+ on the web and a WebGPU driver."
tagline: "Meet the tricks 2dog adds on top of official Godot, and learn what they cost."
keywords: "Godot WebGPU, Godot Forward+ web, Godot fork features"
---
# How about a little extra?

New Tricks are features that 2dog adds on top of what official Godot provides.
They live in [2dog's Godot fork](https://github.com/outfox/godot), along with most of 2dog's own tweaks fixes, but they are unlikely to make it back into upstream Godot official.

![A white anthro dog in a hacker hoodie pouring syrup on a stack of pancakes, next to their blue robot dog balancing its own stack](../../img/2dog-pancakes.png)     
*(the regular serving is already pretty good, though)*

## A word of caution...

::: warning  
New Tricks may deviate from official Godot. Additionally, some are experimental, and they may  
break compatibility on some platforms.  
:::

- A trick may work on some platforms only, or only in some
[build variants](/build-variants).
- A project that depends on a trick may not run on official Godot builds.
- Behavior may change between 2dog releases while a trick matures.
## Custom URI schemes

On Windows, run a published generic, WinUI 3, Qt, or Avalonia showcase executable
once with `--register-uri`. Then open a link such as
`twodog-showcase-avalonia://level/2?mode=coop#spawn`. Substitute `2dog`,
`winui`, or `qt` for `avalonia` to open the corresponding showcase.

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
