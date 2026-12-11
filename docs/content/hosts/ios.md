---
title: iOS
description: "Run your Godot C# game as an iOS app with the experimental iOS host, built on a Mac with Xcode."
tagline: "Learn how to put your Godot C# game on an iPhone or iPad."
keywords: "Godot C# iOS, .NET for iOS"
---

# iOS

The iOS host is a .NET for iOS app that statically links Godot and presents Godot's view controller. Its display link owns the frame loop, input, and lifecycle; the host registers the .NET runtime before Godot starts.

::: warning Experimental
Supports `ios-arm64` (devices) and `iossimulator-arm64` (Apple silicon Simulator) on macOS with Xcode. Intel Simulators and Mac Catalyst are unsupported. Untested on physical devices.
:::

## Use It

Run from your Godot project directory, then set `ApplicationId` in `MyGame.ios/MyGame.ios.csproj`:

```bash
dnx 2dog add --ios
```

This creates `MyGame.ios/` (`AppDelegate`, `SceneDelegate`, `Info.plist`, launch screen, icon) and an `iOS` export preset. Solution builds skip this host; build and run from `MyGame.ios/` (so its `global.json` selects .NET 10) with a Simulator running:

```bash
cd MyGame.ios
dotnet build -c Debug -r iossimulator-arm64
xcrun simctl install booted bin/Debug/net10.0-ios/iossimulator-arm64/MyGame.ios.app
xcrun simctl launch --console booted com.companyname.mygame
```

Replace `com.companyname.mygame` with your `ApplicationId`. For headless Simulators (SSH/CI), pass `--audio-driver Dummy` to `GodotHost.Start` so CoreAudio does not abort startup.

## Customize It

Do not call `Engine.Start()`; Godot's view controller runs the loop. `SceneDelegate` uses the UIKit scene lifecycle:

```csharp
// SceneDelegate.WillConnect
Window ??= new UIWindow(windowScene)
{
    RootViewController = GodotHost.ViewController
        ?? GodotHost.Start("MyGame", TwoDogWebBoot.PluginsInitializer()),
};
GodotHost.Started += () => GodotHost.Dispatch(tree => tree.Root.PrintTree());
```

Assign the window on `AppDelegate` too so Godot reads orientation. `Started` and `QuitRequested` run on the UIKit/Godot main thread; `Dispatch` runs between frames. GDExtensions link static libraries or `.xcframework` slices under `ios.arm64` in `.gdextension`.

## Publish It

Build and sign for a device from `MyGame.ios/`:

```bash
dotnet publish -r ios-arm64 -c Release -p:CodesignKey="Apple Development" -p:CodesignProvision="MyGame Dev"
```

Debug builds run the Mono interpreter; Release builds are trimmed and AOT-compiled.

## Requirements

- macOS with Xcode and the iOS SDK (or Pair to Mac from Windows; Linux cannot build iOS apps).
- Matching .NET `ios` workload: run `dotnet workload install ios` and `dnx 2dog doctor` inside `MyGame.ios/`.

## Limitations

- Devices use Metal; the Simulator runs the Compatibility renderer on GLES3.
- One engine per process; Native AOT (`PublishAot`) is unsupported.
- Physical devices, input, and background handling are not tested yet.

To embed the game in a MAUI page instead, use [MAUI](/hosts/maui). See [iOS Configuration](/configuration/ios).
