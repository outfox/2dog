---
title: MAUI Configuration
description: "Configure MAUI targets, GodotView rendering, and publishing."
tagline: "Learn how to configure Godot in MAUI, from targets to publishing."
---

# MAUI Configuration

Set build properties in `MyGame.maui.csproj`; package versions come from the root `Directory.Build.props`. Setup pins the .NET 10 SDK in `MyGame.maui/global.json` (and creates a root `global.json` if absent) – run commands from `MyGame.maui/` if your root `global.json` pins a different SDK.

See [global settings](/configuration#properties) for `GodotProjectDir`, analyzers, and `TwoDogVariant` (`debug` in Debug, `editor` in Editor on Windows only, `release` otherwise; Android and iOS do not support `editor`).

## Platform properties

Properties configured in the generated `MyGame.maui.csproj`:

| Property | Generated default | Purpose |
| --- | --- | --- |
| `TargetFrameworks` | `net10.0-android`, plus `net10.0-windows10.0.19041.0` on Windows and `net10.0-ios` on macOS | Select one with `-f` (omitting `-f` prompts during `dotnet run`) |
| `RuntimeIdentifier` | `win-x64` (Windows), `android-arm64` (Android), `ios-arm64` (iOS) | Native architecture (`android-x64` and `iossimulator-arm64` also supported) |
| `WindowsPackageType` | `None` | [Unpackaged](https://learn.microsoft.com/dotnet/maui/windows/deployment/publish-unpackaged-cli) Windows app |
| `WindowsAppSDKSelfContained`, `PublishSelfContained` | `true` on Windows | Bundle Windows App SDK and .NET runtimes |
| `TwoDogAndroidGameAssembly`, `TwoDogIosGameAssembly` | Game assembly name | Game assembly extracted/rooted on mobile |
| `AndroidPackageFormats` | `apk` | Use `aab` for store distribution |

Android builds inherit [Android export, signing, and trimming](/configuration/android); iOS builds inherit [iOS settings](/configuration/ios). Both use Mono AOT in Release. MAUI does not support Native AOT.

## View properties

Set startup properties before adding `GodotView` to a page:

| Property | Default | Purpose |
| --- | --- | --- |
| `Project` | Required | Game assembly name |
| `ProjectPath` | `null` | Windows project directory (published builds use their pack) |
| `Arguments` | Empty | Godot startup arguments (Windows GPU mode defaults to Vulkan Mobile unless overridden) |
| `PresentationMode` | `Auto` | Windows only: prefer GPU sharing with CPU fallback; `Gpu` requires sharing, `Cpu` forces readback (Compatibility uses CPU in `Auto`) |
| `ActivePresentationMode` | `null` before startup | Read-only active mode (`Gpu` or `Cpu`) |

## Publish

```bash
dotnet publish MyGame.maui -f net10.0-windows10.0.19041.0 -c Release
dotnet publish MyGame.maui -f net10.0-android -c Release -r android-arm64
dotnet publish MyGame.maui -f net10.0-ios -c Release -r ios-arm64 -p:CodesignKey="Apple Development"
```

See the [MAUI host guide](/hosts/maui) for setup, lifecycle, rendering details, and `Dispatch`.
