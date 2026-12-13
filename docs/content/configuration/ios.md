---
title: iOS Configuration
description: "Set the target, game pack and compiler options for the experimental iOS host."
tagline: "Configure a Simulator build or sign an app for your device."
---

# iOS Configuration

For a device, target `ios-arm64`. For an Apple silicon Simulator, use
`iossimulator-arm64`. Set the target in `MyGame.ios.csproj` or pass it
with `-r` as shown in the [iOS host guide](/hosts/ios).

The host references `2dog.engine`, `2dog.ios` and the native package for
your target. Set [`TwoDogVariant`](/configuration#properties) to `debug`
or `release`.

## Properties

| Property | Default | Purpose |
| --- | --- | --- |
| `TwoDogIosGameAssembly` | Set in generated host | Game assembly rooted for trimming |
| `TwoDogIosExportPreset` | `iOS` | Preset in `export_presets.cfg` |
| `TwoDogIosPack` | Exported during build | Path to a pre-exported `.pck` to skip export |
| `TwoDogBakeShaders` | Unset | Rendering methods to bake (`forward_plus`, `mobile`, or `none`); requires `shader_baker/enabled=true` in the preset |
| `TwoDogIosGdExtensions` | `true` | Link static libraries or `.xcframework` slices from `.gdextension` files for the active RID |
| `UseInterpreter` | `true` in Debug | Run the Mono interpreter in Debug; Release builds AOT-compile |
| `RuntimeIdentifier` | `ios-arm64` in generated host | Use `iossimulator-arm64` for Apple silicon Simulator |
| `SupportedOSPlatformVersion` | `15.0` in generated host | Minimum iOS version (Simulator runtime must match workload requirements) |
| `CodesignKey`, `CodesignProvision` | Unset | Signing identity and provisioning profile for device builds |

## What's in the app

The iOS build exports and bundles `game.pck` automatically. Leave
`TwoDogExportPack` disabled. If you're adapting a custom host, keep the generated
settings that register scripts through `IosHost`. The build sets
`TwoDogSkipGodotApiCopy` and omits `GodotPlugins.dll`. It also uses
`ForceLoad` for the engine archive and links the Swift runtime.

## Trimming and AOT

Release builds trim unused code and compile ahead of time with Mono.
The game assembly, `GodotSharp`, `twodog` and `twodog.ios` are preserved.
[Preserve additional libraries](/configuration#trimming) if your game
loads them through reflection.

## Build errors

| Error | What to check |
| --- | --- |
| `TDGI003` | Restore the native package for the selected target. |
| `TDGI004` | Remove `PublishAot=true`. iOS uses Mono AOT. |
| `TDGI005` | Choose a supported device or Simulator target. |
