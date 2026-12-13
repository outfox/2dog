---
title: Android
description: "Package your Godot C# game as an Android APK with the experimental Android host."
tagline: "Learn how to ship your Godot C# game as an Android app."
keywords: "Godot C# Android, .NET for Android"
---

# Android

Build an APK that runs your game in Godot's Android activity.
This experimental host targets ARM64 devices and x64 emulators.

## Requirements

Install the [Android SDK and JDK 17](https://learn.microsoft.com/en-us/dotnet/android/getting-started/installation/dependencies).
When you add the host, accept the prompt to install the .NET `android`
workload if it's missing. If the build can't find the SDK, check the
[tool paths](/configuration/environment-variables#net-and-android-tooling).

## Add the host {#use-it}

Run this from the directory containing `project.godot`.

```bash
dnx 2dog add --android
```

Set `ApplicationId` in `MyGame.android/MyGame.android.csproj` to your package
name. The command also creates an Android export preset.

## Build and install the APK {#build-and-install}

For an ARM64 device, publish the host and install the signed APK with
`adb`.

```bash
dotnet publish MyGame.android -r android-arm64
adb install MyGame.android/bin/Release/net10.0-android/android-arm64/publish/*-Signed.apk
```

For an x64 emulator, start it with `-gpu swangle` or `-gpu host`. Replace
`android-arm64` with `android-x64` in both commands.

Release builds trim unused code and use Mono AOT. See
[Android Configuration](/configuration/android) for signing and the
experimental Native AOT option.

## Access the scene {#customize-it}

Use `TwoDogActivity.addMainLoopStartedListener` to run code on Godot's
thread once the main scene is ready. The generated `Application` calls
`AndroidHost.Register` before startup. The activity runs Godot's loop,
so don't call `Engine.Start()` yourself.

## Limitations

If you use GDExtensions, include the libraries for `android.arm64` and
`android.x86_64` in `.gdextension`. Pack export fails if a listed library
is missing.

Input, pause and resume, and process restarts haven't been tested yet.
