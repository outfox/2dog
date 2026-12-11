---
title: MAUI
description: "Embed Godot in a .NET MAUI page on Windows, Android and, experimentally, iOS."
tagline: "Learn how to embed Godot in a .NET MAUI app on Windows, Android and iOS."
keywords: "embed Godot in .NET MAUI, MAUI"
---

# MAUI

The MAUI host embeds Godot in a .NET MAUI page with controls beside or over the view across Windows, Android, and iOS (experimental, requires a Mac with Xcode).

## Use It

Install workloads for your target platforms, add the host from your Godot project directory, and build directly (solution builds skip MAUI projects):

```bash
dotnet workload install maui-windows maui-android
dnx 2dog add --maui
dotnet run --project MyGame.maui -f net10.0-windows10.0.19041.0
```

For Android (requires [Android SDK and JDK](/hosts/android#requirements)):

```bash
dotnet build MyGame.maui -f net10.0-android -r android-x64
```

On macOS for iOS Simulator (experimental; install and launch the `.app` as in the [iOS host guide](/hosts/ios#use-it)):

```bash
cd MyGame.maui
dotnet workload install maui-ios
dotnet build -f net10.0-ios -r iossimulator-arm64
```

## Customize It

`MauiProgram` registers `GodotView` via `UseTwoDog()`. Add it in C# (or XAML with `clr-namespace:twodog.Maui;assembly=twodog.maui`):

```csharp
var game = new GodotView { Project = "MyGame" };
var pause = new Button { Text = "Pause", IsEnabled = false };
game.Started += (_, _) => pause.IsEnabled = true;
pause.Clicked += (_, _) => game.Dispatch(tree => tree.Paused = true);
```

`Started`, `QuitRequested`, and `Failed` run on the MAUI UI thread; `Dispatch` runs on the engine thread. Do not call `Engine.Start()` on Android or iOS – the platform starts the engine.

## Publish It

Publish per target framework (`net10.0-windows10.0.19041.0`, `net10.0-android`, or `net10.0-ios`):

```bash
dotnet publish MyGame.maui -f net10.0-windows10.0.19041.0 -c Release
```

See [MAUI Publish](/configuration/maui#publish) for Android and iOS commands, signing, and `GodotView` presentation properties.

## Limitations

- One active `GodotView` per process. Windows stops the engine on unload; Android and iOS keep it alive across detach (cannot restart in the same process).
- Mac Catalyst and Native AOT are unsupported.
- Windows IME composition and captured mouse input are not supported yet.

See [MAUI Configuration](/configuration/maui).
