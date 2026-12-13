---
title: What's a Host?
description: "Choose a .NET application that starts Godot for your game or tests."
tagline: "A host is the .NET app that runs your Godot game, its tests, or your tools."
---

# What's a Host?

A host is the .NET app that runs your Godot project. You can play the
same game in a desktop window, publish it as a website and run tests in
your IDE. Give each of those jobs a host of its own.

![Illus. Diego Rago: a white anthro dog in a hacker hoodie getting pulled on the leash by their blue robot dog](../img/2dog-squirrel.png)

## Add a host

Run this command in the directory containing `project.godot` and choose
one or more hosts.

```bash
dnx 2dog add
```

To skip the picker, use a flag from the tables below. For instance,
`dnx 2dog add --web` adds a Web host. To start a new project, use
[`dnx 2dog new MyGame`](/cli/new).

With `-y` and no host flags, you get a generic .NET host and a Web host.
Run [`add`](/cli/add) again to add more, even another host of the same kind.
Each has its own [project folder](/project-layout) and entry point.
See [MSBuild Configuration](/configuration) for shared settings.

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
