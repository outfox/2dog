---
title: iOS
description: "Run your Godot C# game as an iOS app with the experimental iOS host, built on a Mac with Xcode."
tagline: "Learn how to put your Godot C# game on an iPhone or iPad."
keywords: "Godot C# iOS, .NET for iOS"
---

# iOS

Run your Godot game in the iOS Simulator on an Apple silicon Mac. The
experimental host also builds for ARM64 devices. Physical devices, input
and background handling haven't been tested yet.

## Requirements

Install Xcode and the iOS SDK on a Mac. From Windows you can use Pair to
Mac. Linux builds, Intel Simulators and Mac Catalyst aren't supported.

## Run in the Simulator {#use-it}

Add the host from the folder containing `project.godot`.

```bash
dnx 2dog add --ios
```

Set `ApplicationId` in `MyGame.ios/MyGame.ios.csproj`. The generated host
includes an iOS export preset, app and scene delegates, `Info.plist`, a
launch screen and an icon.

Build the host directly. Solution builds skip it. Run the following in
order so the host's `global.json` selects .NET 10 for the workload.

```bash
cd MyGame.ios
dotnet workload install ios
dnx 2dog doctor ..
dotnet build -c Debug -r iossimulator-arm64
```

Start the Simulator and replace `com.companyname.mygame` with your
application ID in the launch command.

```bash
xcrun simctl install booted bin/Debug/net10.0-ios/iossimulator-arm64/MyGame.ios.app
xcrun simctl launch --console booted com.companyname.mygame
```

For a headless Simulator over SSH or in CI, pass `--audio-driver Dummy`
to `GodotHost.Start` to prevent CoreAudio from aborting startup.

## Customize the view controller {#customize-it}

The host links Godot statically and registers .NET before startup.
Let the view controller run the frame loop through its display link.
Use `GodotHost.Start` in `SceneDelegate` and avoid a second `Engine.Start()`.

```csharp
// SceneDelegate.WillConnect
Window ??= new UIWindow(windowScene)
{
    RootViewController = GodotHost.ViewController
        ?? GodotHost.Start("MyGame", TwoDogWebBoot.PluginsInitializer()),
};
GodotHost.Started += () => GodotHost.Dispatch(tree => tree.Root.PrintTree());
```

Assign the window on `AppDelegate` too so Godot reads the orientation.
`Started` and `QuitRequested` run on the UIKit main thread. Use `Dispatch`
to run code between frames.

## Sign a device build {#publish-it}

From `MyGame.ios/`, use your signing identity and provisioning profile.

```bash
dotnet publish -r ios-arm64 -c Release -p:CodesignKey="Apple Development" -p:CodesignProvision="MyGame Dev"
```

## Limitations

Devices use Metal. The Simulator uses the Compatibility renderer with
GLES3. For GDExtensions, link static libraries or `.xcframework` slices
under `ios.arm64` in `.gdextension`.

The host supports one engine per process. Debug builds use the Mono
interpreter. Release builds trim and compile ahead of time. Native AOT
with `PublishAot` is unsupported.

See [iOS Configuration](/configuration/ios) for build settings. To put the
game inside a MAUI page, use the [MAUI host](/hosts/maui).
