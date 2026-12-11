---
title: Android Configuration
description: "MSBuild configuration for experimental Android hosts: native variants, game packs, signing, trimming, and Native AOT."
tagline: "Learn how to configure, sign and slim down your Android builds."
---

# Android Configuration

Set properties in `MyGame.android.csproj`, which references `2dog.engine`, `2dog.android`, and the native meta package for `android-arm64` or `android-x64`.
See [global settings](/configuration#properties) for `GodotProjectDir`, import controls, and `TwoDogVariant` (Android supports `debug` and `release` only).

## Properties

| Property | Default | Purpose |
| --- | --- | --- |
| `TwoDogAndroidGameAssembly` | Set in generated host | Game assembly loaded by Godot and rooted for trimming |
| `TwoDogAndroidExportPreset` | `Android` | Preset in `export_presets.cfg` |
| `TwoDogAndroidPack` | Exported during build | Path to a pre-exported `.pck` to skip export |
| `TwoDogBakeShaders` | Unset | Rendering methods to bake (`forward_plus`, `mobile`, or `none`); requires `shader_baker/enabled=true` in the preset |
| `TwoDogAndroidGdExtensions` | `true` | Package Android native libraries declared by project `.gdextension` files |
| `TwoDogAndroidSigning` | `true` | Sign using .NET properties, Godot keystore env vars, or the debug keystore |
| `AndroidPackageFormats` | `apk` in generated host | `apk` for sideloading, `aab` for app stores |

Android exports and bundles the pack inside the APK/AAB during build; `TwoDogExportPack` does not apply.

## Signing

Publish signs with the first available keystore:

1. .NET `AndroidKeyStore` and `AndroidSigning*` MSBuild properties.
2. Godot's `GODOT_ANDROID_KEYSTORE_RELEASE_*` [environment variables](/configuration/environment-variables#net-and-android-tooling) (`DEBUG` variants for Debug builds); set `_PATH`, `_USER`, and `_PASSWORD` together.
3. Android's debug keystore (`~/.android/debug.keystore`).
4. The .NET debug keystore.

## Trimming and Mono AOT

Release builds use .NET for Android's default trimming and Mono AOT (`RunAOTCompilation`); see [.NET for Android build properties](https://learn.microsoft.com/dotnet/android/building-apps/build-properties). 2dog roots `GodotSharp`, `GodotPlugins`, `twodog`, and the game assembly; root additional reflection-only assemblies with `RootMode="All"`:

```xml
<ItemGroup>
  <TrimmerRootAssembly Include="MyLibrary" RootMode="All"/>
</ItemGroup>
```

## Native AOT

Experimental Native AOT supports `debug` and `release` variants and requires the Android NDK (replace the example version with your installed NDK):

```bash
dotnet publish MyGame.android -c Release -p:PublishAot=true \
  -p:AndroidNdkDirectory=$ANDROID_HOME/ndk/29.0.14206865
```

See the [Android host guide](/hosts/android) for SDK setup, installation, and runtime details.
