---
title: Android Configuration
description: "Configure game packs, signing and ahead-of-time compilation for the experimental Android host."
tagline: "Check which key signs your APK and keep the code your game loads."
---

# Android Configuration

To change how the game is packaged, edit `MyGame.android.csproj`.
The [Android host](/hosts/android) builds for `android-arm64` or
`android-x64` and includes the game pack in the APK or app bundle.
`TwoDogExportPack` has no effect.

The project references `2dog.engine`, `2dog.android` and the native package
for your target. Choose `debug` or `release` for
[`TwoDogVariant`](/configuration#properties).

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

## Signing

If the wrong key signs your build, check these sources in order.
Publishing uses the first available keystore.

1. The .NET `AndroidKeyStore` and `AndroidSigning*` project properties.
2. Godot's [keystore environment variables](/configuration/environment-variables#net-and-android-tooling).
3. The Android debug keystore in your home directory (`.android/debug.keystore`).
4. The .NET debug keystore.

For Godot's release key, set all three variables with the prefix
`GODOT_ANDROID_KEYSTORE_RELEASE_` and the endings `PATH`, `USER` and
`PASSWORD`. For Debug builds, substitute `DEBUG` for `RELEASE`.

## Trimming and Mono AOT

Release builds use [Android's default trimming and Mono AOT](https://learn.microsoft.com/dotnet/android/building-apps/build-properties).
The build preserves the game assembly, `GodotSharp`, `GodotPlugins` and
`twodog`. If your game loads another library through reflection, preserve
it explicitly.

```xml
<ItemGroup>
  <TrimmerRootAssembly Include="MyLibrary" RootMode="All"/>
</ItemGroup>
```

## Native AOT

Install the Android NDK to try Native AOT with the `debug` or `release`
engine. Replace the NDK version in this command with the name of the
directory under `$ANDROID_HOME/ndk/`. Native AOT on Android is experimental.

```bash
dotnet publish MyGame.android -c Release -p:PublishAot=true \
  -p:AndroidNdkDirectory=$ANDROID_HOME/ndk/29.0.14206865
```

See the [Android host guide](/hosts/android) for SDK setup, installation, and runtime details.
