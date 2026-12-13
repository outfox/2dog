---
title: MAUI Configuration
description: "Configure MAUI targets, GodotView rendering, and publishing."
tagline: "Learn how to configure Godot in MAUI, from targets to publishing."
---

# MAUI Configuration

Choose a target framework with `-f` when building or publishing the
[MAUI host](/hosts/maui). The project file is `MyGame.maui.csproj`.
The root `Directory.Build.props` sets package versions.

If your solution uses a different SDK, run the commands inside
`MyGame.maui/` and omit the project path. Its local `global.json` selects
.NET 10. Setup also creates a root `global.json` if none exists.

The [engine variant](/configuration#properties) follows the build
configuration. Use Debug or Release on Android and iOS. Only the Windows
target supports the editor engine.

## Platform properties

Choose one of the generated `TargetFrameworks` with `-f`. If you omit it,
`dotnet run` prompts for a target. Use `-r` to change the default
`RuntimeIdentifier` when building for an emulator or Simulator.

| Target | Framework | Default runtime | Alternative |
| --- | --- | --- | --- |
| Windows | `net10.0-windows10.0.19041.0` | `win-x64` | |
| Android | `net10.0-android` | `android-arm64` | `android-x64` |
| iOS | `net10.0-ios` | `ios-arm64` | `iossimulator-arm64` |

The template adds Windows on a Windows machine and iOS on a Mac.
Android is available on both.

| Property | Generated default | Purpose |
| --- | --- | --- |
| `WindowsPackageType` | `None` | [Unpackaged](https://learn.microsoft.com/dotnet/maui/windows/deployment/publish-unpackaged-cli) Windows app |
| `WindowsAppSDKSelfContained`, `PublishSelfContained` | `true` on Windows | Bundle Windows App SDK and .NET runtimes |
| `TwoDogAndroidGameAssembly`, `TwoDogIosGameAssembly` | Game assembly name | Game assembly extracted/rooted on mobile |
| `AndroidPackageFormats` | `apk` | Use `aab` for store distribution |

For mobile builds, see [Android signing and trimming](/configuration/android)
or [iOS settings](/configuration/ios). Both use Mono AOT in Release.
MAUI doesn't support Native AOT.

## View properties

Set these properties before adding `GodotView` to the page. Once the
view starts, read `ActivePresentationMode` to check how it displays frames.

| Property | Default | Purpose |
| --- | --- | --- |
| `Project` | Required | Game assembly name |
| `ProjectPath` | `null` | Windows project directory (published builds use their pack) |
| `Arguments` | Empty | Godot startup arguments (Windows GPU mode defaults to Vulkan Mobile unless overridden) |
| `PresentationMode` | `Auto` | Choose how the Windows view displays frames |
| `ActivePresentationMode` | `null` before startup | Read the active mode after startup |

On Windows, `Auto` shares a GPU texture when possible and falls back to
copying frames through the CPU. The Compatibility renderer uses the CPU
in this mode. Set `PresentationMode` to `Gpu` to require sharing or `Cpu`
to force readback.

## Publish

From the game directory, choose the command for your target. For iOS,
replace `Apple Development` with your signing identity.

```bash
dotnet publish MyGame.maui -f net10.0-windows10.0.19041.0 -c Release
dotnet publish MyGame.maui -f net10.0-android -c Release -r android-arm64
dotnet publish MyGame.maui -f net10.0-ios -c Release -r ios-arm64 -p:CodesignKey="Apple Development"
```

See the [MAUI host guide](/hosts/maui) for setup, lifecycle, rendering details, and `Dispatch`.
