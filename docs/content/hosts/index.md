---
title: What's a Host?
description: "Choose a .NET application that starts Godot for your game or tests."
tagline: "A host is the .NET app that runs your Godot game, its tests, or your tools."
---

# What's a Host?

A host is a .NET application that starts Godot for your game or its tests. Each
host has its own entry point and references your base game project. You can have
multiple hosts of the same type, each in its own project.

The host is what runs your game...

![Illus. Diego Rago: a white anthro dog in a hacker hoodie getting pulled on the leash by their blue robot dog](../img/2dog-squirrel.png)
*(but no worries, you can be totally in charge!)*

## Add a Host

Run this command from your Godot project directory (the one containing
`project.godot`):

```bash
dnx 2dog add
```

Choose hosts interactively, or pass the flags below. For a new project, use
`dnx 2dog new MyGame`. With `-y` and no host flags, 2dog adds the generic .NET
and Web hosts; all other hosts are opt-in.

See [Project Layout](/project-layout) for generated files and
[MSBuild Configuration](/configuration) for shared settings.

### Console

| Host                                  | Flag        | Purpose                                              |
|---------------------------------------|-------------|------------------------------------------------------|
| [2dog (generic .NET)](/hosts/generic) | `--generic` | .NET console application (desktop or headless)       |
| [Editor](/hosts/editor)               | `--editor`  | Godot editor on your project, with your C# docs      |
| [REPL](/hosts/repl)                   | `--repl`    | Interactive C# inside the running game (experimental) |

### Desktop

| Host                         | Flag         | Purpose                                     |
|------------------------------|--------------|---------------------------------------------|
| [Avalonia](/hosts/avalonia)  | `--avalonia` | Cross-platform desktop UI                   |
| [Qt Quick](/hosts/qt)        | `--qt`       | QML UI with Qt Bridge for C# (experimental) |
| [WinForms](/hosts/winforms)  | `--winforms` | Windows Forms UI                            |
| [WinUI 3](/hosts/winui)      | `--winui`    | Windows App SDK UI                          |

### Web

| Host                     | Flag       | Purpose                                                           |
|--------------------------|------------|-------------------------------------------------------------------|
| [Blazor](/hosts/blazor)  | `--blazor` | Game inside a Blazor page                                         |
| [Web](/hosts/web)        | `--web`    | WASM / HTML5 browser bundle (e.g. for [itch.io](https://itch.io)) |
| [WebXR](/hosts/webxr)    | `--webxr`  | Browser VR and AR                                                 |

### Mobile

| Host                       | Flag        | Purpose                                                               |
|----------------------------|-------------|-----------------------------------------------------------------------|
| [Android](/hosts/android)  | `--android` | Android APK (experimental)                                            |
| [iOS](/hosts/ios)          | `--ios`     | iOS app built on a Mac (experimental)                                 |
| [MAUI](/hosts/maui)        | `--maui`    | Windows, Android, and iOS (experimental) UI with embedded Godot view  |

### Testing

| Host                     | Flag       | Purpose                                         |
|--------------------------|------------|-------------------------------------------------|
| [GdUnit](/hosts/gdunit)  | `--gdunit` | GDScript suites through embedded Godot and MTP  |
| [NUnit](/hosts/nunit)    | `--nunit`  | NUnit tests that use the Godot engine           |
| [xUnit](/hosts/xunit)    | `--xunit`  | xUnit tests that use the Godot engine           |
