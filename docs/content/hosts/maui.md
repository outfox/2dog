---
title: MAUI
description: "Embed Godot in a .NET MAUI page on Windows, Android and, experimentally, iOS."
tagline: "Learn how to embed Godot in a .NET MAUI app on Windows, Android and iOS."
keywords: "embed Godot in .NET MAUI, MAUI"
---

# MAUI

Put a Godot view on a .NET MAUI page and place controls beside it or over
the game. The host supports Windows, Android and experimental iOS builds.

## Add the host {#use-it}

Run `dnx 2dog add --maui` from your game directory. Build the host directly
for the platform you want to test. Solution builds skip MAUI projects.

### Windows

```bash
dotnet workload install maui-windows
dotnet run --project MyGame.maui -f net10.0-windows10.0.19041.0
```

### Android

Install the [Android SDK and JDK](/hosts/android#requirements), then
build for an x64 emulator.

```bash
dotnet workload install maui-android
dotnet build MyGame.maui -f net10.0-android -r android-x64
```

### iOS Simulator

Use a Mac with Xcode. After building, follow the
[iOS Simulator instructions](/hosts/ios#use-it) to install and launch
the generated `.app`.

```bash
cd MyGame.maui
dotnet workload install maui-ios
dotnet build -f net10.0-ios -r iossimulator-arm64
```

## Customize It

To pause the game from a MAUI button, enable the button when the game
starts. Send the change to the engine thread with `Dispatch`.

```csharp
var game = new GodotView { Project = "MyGame" };
var pause = new Button { Text = "Pause", IsEnabled = false };
game.Started += (_, _) => pause.IsEnabled = true;
pause.Clicked += (_, _) => game.Dispatch(tree => tree.Paused = true);
```

`Started`, `QuitRequested` and `Failed` run on the MAUI UI thread.
On Android and iOS, the platform starts the engine. Don't call
`Engine.Start()` yourself.

`MauiProgram` registers `GodotView` through `UseTwoDog()`. For XAML,
use the namespace `clr-namespace:twodog.Maui;assembly=twodog.maui`.

## Publish It

Publish per target framework (`net10.0-windows10.0.19041.0`, `net10.0-android`, or `net10.0-ios`):

```bash
dotnet publish MyGame.maui -f net10.0-windows10.0.19041.0 -c Release
```

See [MAUI Publish](/configuration/maui#publish) for Android and iOS commands, signing, and `GodotView` presentation properties.

## Limitations

Keep one active `GodotView` per process. Windows stops the engine when
the view unloads. Android and iOS keep it running when you detach the
view and can't restart it in the same process.

Mac Catalyst and Native AOT are unsupported. On Windows, IME composition
and captured mouse input aren't available yet.

See [MAUI Configuration](/configuration/maui).
