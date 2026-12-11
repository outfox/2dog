---
title: iOS Configuration
description: "MSBuild configuration for experimental iOS hosts: native variants, game packs, signing, trimming, and the interpreter."
tagline: "Learn how to configure, sign and slim down your iOS builds."
---

# iOS Configuration

Set properties in `MyGame.ios.csproj`, which references `2dog.engine`, `2dog.ios`, and the native meta package for `ios-arm64` or `iossimulator-arm64`.
See [global settings](/configuration#properties) for `GodotProjectDir`, import controls, and `TwoDogVariant` (iOS supports `debug` and `release` only).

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

iOS exports and bundles `game.pck` during build (`TwoDogExportPack` is disabled). Targets also set `TwoDogSkipGodotApiCopy` because iOS has no `GodotPlugins.dll` – the generated initializer registers scripts via `IosHost`.

The build force-links the engine archive (`ForceLoad`) and Swift runtime. Missing native payloads fail with `TDGI003`; unsupported RIDs fail with `TDGI005`.

## Trimming and AOT

Release builds are trimmed and Mono AOT-compiled. 2dog roots `GodotSharp`, `twodog`, `twodog.ios`, and the game assembly; see [Trimming](/configuration#trimming) to root reflection-only assemblies. Native AOT (`PublishAot=true`) is rejected with `TDGI004`.

See the [iOS host guide](/hosts/ios) for Xcode setup, Simulator runs, GDExtension packaging, and signing.
