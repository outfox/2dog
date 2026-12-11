---
title: Android
description: "Package your Godot C# game as an Android APK with the experimental Android host."
tagline: "Learn how to ship your Godot C# game as an Android app."
keywords: "Godot C# Android, .NET for Android"
---

# Android

The Android host is a .NET for Android app that packages your game as an APK. Godot's Activity owns the screen, render loop, input, and lifecycle; the host registers the .NET runtime before Godot starts.

::: warning Experimental
Supports only `android-arm64` and `android-x64`.
:::

## Use It

Run from your Godot project directory:

```bash
dnx 2dog add --android
```

This creates `MyGame.android/` (an `Application` calling `AndroidHost.Register` and a launcher activity) and an `Android` export preset. Set `ApplicationId` in the project file to your package name.

## Customize It

Do not call `Engine.Start()` – Godot runs the loop. Use `TwoDogActivity.addMainLoopStartedListener` to access the scene on Godot's thread once the main scene is ready.

GDExtensions need Android libraries under `android.arm64` and `android.x86_64` in `.gdextension`; every listed library must exist for pack export to succeed.

## Publish It {#build-and-install}

```bash
dotnet publish MyGame.android -r android-arm64
adb install MyGame.android/bin/Release/net10.0-android/android-arm64/publish/*-Signed.apk
```

For an x64 emulator, use `-r android-x64` and start it with `-gpu swangle` or `-gpu host`. Release builds use .NET for Android trimming and Mono AOT (experimental Native AOT is also available); see [Android Configuration](/configuration/android) for signing, trimming, and AOT.

## Requirements

- .NET `android` workload (offered by `dnx 2dog add`), Android SDK, and JDK 17. See [Android SDK setup](https://learn.microsoft.com/en-us/dotnet/android/getting-started/installation/dependencies) and [Environment Variables](/configuration/environment-variables#net-and-android-tooling) for SDK discovery.

## Limitations

- Input, pause/resume, and process restarts are not tested yet.

See [Android Configuration](/configuration/android).
