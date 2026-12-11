---
title: MSBuild Configuration
description: "Shared 2dog settings, package versions, and configuration references for each host."
tagline: "Learn how to tune 2dog's MSBuild settings for every host."
---

# MSBuild Configuration

![Illus. Moritz Voss: a white anthro dog in a hacker hoodie and their blue robot dog tinkering with electronics](img/2dog-tinker.png)
*"Let's put it together exactly like you need it."*

Set host properties in a `<PropertyGroup>` inside the host's `.csproj`, or share them across hosts in the root [`Directory.Build.props`](https://learn.microsoft.com/visualstudio/msbuild/customize-by-directory).

## Global properties {#properties}

| Property | Default | Purpose |
| --- | --- | --- |
| `GodotProjectDir` | None | Directory containing `project.godot`; enables resource import and embeds the absolute path for `Engine.ResolveProjectDir()` |
| `TwoDogVariant` | `debug` in Debug, `editor` in Editor, `release` otherwise | Native variant for desktop, Android, and iOS; explicit values override the default. Android and iOS do not support `editor`; browser hosts use `TwoDogWebVariant` |
| `TwoDogRemoveDuplicateGodotAnalyzers` | `false` | Removes duplicate Godot analyzers from a host that references a `Godot.NET.Sdk` game project |

For a host nested one level inside the Godot project (Blazor clients sit one level deeper and use `../..`):

```xml
<PropertyGroup>
  <GodotProjectDir>..</GodotProjectDir>
  <TwoDogRemoveDuplicateGodotAnalyzers>true</TwoDogRemoveDuplicateGodotAnalyzers>
</PropertyGroup>
```

Keep Godot's source generator on the game project; remove duplicate analyzers only on the host. See [Build Variants](/build-variants) for native selection and [Resource Import](/import-tool) for `TwoDogAutoImport`, `TwoDogRequireImport`, and `GodotEditor`.

## Packages and versions

Package versions start with the embedded Godot version and must match exactly. Generated projects centralize them in the root `Directory.Build.props`:

```xml
<PropertyGroup Label="2dog">
  <TwoDogVersion>:2dog-version:</TwoDogVersion>
  <TwoDogNativesVersion>:natives-version:</TwoDogNativesVersion>
  <TwoDogGodotVersion>:godot-version:</TwoDogGodotVersion>
  <!-- TwoDogAvaloniaVersion, TwoDogWindowsAppSdkVersion, TwoDogAspNetCoreVersion, TwoDogMauiVersion,
       TwoDogQtBridgeVersion -->
</PropertyGroup>
```

Hosts reference these properties:

```xml
<PackageReference Include="2dog.engine" Version="$(TwoDogVersion)"/>
<PackageReference Include="2dog.browser-wasm" Version="[$(TwoDogNativesVersion)]"/>
```

`TwoDogAspNetCoreVersion` floats on patch (`major.minor.*`) so Blazor restores pick up ASP.NET Core servicing fixes. [`2dog update`](/cli/update) updates this block and the game project's literal `Godot.NET.Sdk` version; [`2dog doctor`](/cli/doctor) flags literal versions and mismatched Godot lines.

`2dog.engine` pulls `2dog.win-x64`, `2dog.linux-x64`, and `2dog.osx-arm64`, each pinning `release`, `debug`, and `editor` natives and copying the selected `libgodot-<variant>.{dll,so,dylib}`. `2dog.browser-wasm` pins both `release` and `debug` browser natives.

## Desktop publishing

Applies to generic, Avalonia, WinForms, and WinUI 3 hosts:

| Property | Default | Purpose |
| --- | --- | --- |
| `TwoDogExportPack` | `true` | Export game content to a `.pck` next to the executable; `false` skips export |
| `TwoDogBakeShaders` | Unset on desktop | Rendering methods to bake (`forward_plus;mobile`, a single method, or `none`); requires `shader_baker/enabled=true` in the export preset |
| `TwoDogDesktopExportPreset` | RID-mapped | Preset in `export_presets.cfg`: `Windows Desktop`, `Linux`, or `macOS` |
| `TwoDogEmbedPack` | `false` | Ship the `.pck` [inside the app](#pack-inside-the-app) (executable or macOS `.app`) |
| `PublishSelfContained` | `true` in generated hosts | Bundle the .NET runtime; `false` requires an installed runtime |
| `PublishSingleFile` | `false` | Pack the .NET runtime and managed code into the [executable](#single-file) |
| `PublishAot` | `false` | Compile host and managed game code to a [native executable](#native-aot) |
| `PublishReadyToRun` | `false` | Precompile host and engine assemblies for [faster startup](#readytorun) |

Generated desktop hosts build as `WinExe` to hide the Windows console (generic hosts do this only in Release). Set `OutputType=Exe` to keep console output. Linux and macOS treat `WinExe` as `Exe`.

## Native AOT

Generic, Avalonia, and WinUI 3 hosts support `PublishAot=true` with `debug` or `release` natives. The `editor` variant loads GodotTools at runtime and cannot use Native AOT.

- **Unsupported:** WinForms, iOS, and MAUI (iOS and MAUI run on Mono).
- **Android:** [experimental Native AOT](/configuration/android#native-aot) requires the Android NDK.
- **Browser:** uses Mono's `RunAOTCompilation` instead; see [Web](/configuration/web#trimming-and-aot) and [Blazor](/configuration/blazor).

Desktop Native AOT must publish on the target OS with its native toolchain (Visual Studio C++ build tools on Windows, `clang` + `zlib1g-dev` on Linux, Xcode command-line tools on macOS). See the [.NET Native AOT prerequisites](https://learn.microsoft.com/dotnet/core/deploying/native-aot/#prerequisites) and [Trimming](#trimming).

## Single-file

A [single-file](https://learn.microsoft.com/dotnet/core/deploying/single-file/overview) publish packs the .NET runtime and managed code into the executable on generic, Avalonia, WinForms, and WinUI 3 hosts. Combine with `TwoDogEmbedPack=true` to embed the game pack too:

```bash
dotnet publish MyGame.2dog -c Release -r win-x64 \
  -p:PublishSingleFile=true -p:TwoDogEmbedPack=true
```

Publish output (Windows; Linux uses `.so`, macOS builds a `.app` bundle):

| File | Contents |
| --- | --- |
| `MyGame.2dog.exe` | .NET runtime, managed code, and embedded game pack |
| `libgodot-release.dll` | Godot engine and adjacent graphics libraries |
| `licenses` | Third-party license texts to ship with your game |
| GDExtension libraries | Present only if your game uses GDExtensions |

### Pack inside the app

`TwoDogEmbedPack=true` embeds `MyGame.2dog.pck` directly into the executable on Windows and Linux, or creates `MyGame.2dog.app` on macOS (`Contents/MacOS` for binaries, `Contents/Resources` for the pack; set `ApplicationId` to override the `com.example.MyGame.2dog` bundle ID). Works with folder, single-file, and [Native AOT](#native-aot) publishes.

### Sign after you publish

Sign the executable or `.app` last, using [SignTool](https://learn.microsoft.com/dotnet/framework/tools/signtool-exe) on Windows or [codesign](https://developer.apple.com/documentation/security/notarizing-macos-software-before-distribution) on macOS. On Windows, signing covers the embedded pack; 2dog refuses to embed a pack into an already-signed executable.

### Single-file executable

```bash
dotnet publish MyGame.2dog -c Release -r win-x64 \
  -p:PublishSingleFile=true -p:TwoDogEmbedPack=true -p:IncludeNativeLibrariesForSelfExtract=true
```

`IncludeNativeLibrariesForSelfExtract=true` also bundles Godot and GDExtension native libraries into the executable, leaving only the executable and `licenses/`. It is off by default because:

- First launch extracts ~110 MB (plus GDExtensions) to `%TEMP%\.net\MyGame.2dog\` (Windows) or `~/.net/MyGame.2dog/` (Linux/macOS); updates create new directories without deleting old ones.
- .NET does not re-verify extracted files after unpacking, even when the executable is signed, and some antivirus scanners flag self-extracting binaries.
- Only native libraries move; GDExtension data files stay beside the executable. Test any GDExtension that loads companion libraries by path.

See [.NET single-file native libraries](https://learn.microsoft.com/dotnet/core/deploying/single-file/overview#native-libraries).

### Publish profiles

Generated generic hosts include `win-x64`, `linux-x64`, and `osx-arm64` [publish profiles](https://learn.microsoft.com/visualstudio/deployment/publish-overview) in `MyGame.2dog/Properties/PublishProfiles/` configured as self-contained, single-file, [ReadyToRun](#readytorun) builds with embedded pack and self-extracting natives:

```bash
dotnet publish MyGame.2dog -p:PublishProfile=win-x64
```

Profiles write to `dist/MyGame.2dog/<platform>/` (hidden from Godot via `dist/.gdignore`) and clean their target folder inside `dist/` before each publish. Edit or add `.pubxml` files as needed; Visual Studio lists them in its Publish dialog.

#### MSIX packages

The generic host also ships a `win-x64-msix` profile that packages the self-contained Windows build with MakeAppx. For existing hosts, copy `win-x64-msix.pubxml` and `win-x64.pubxml` into `Properties/PublishProfiles/`.

Add `Properties/MSIX/AppxManifest.xml` (updating identity, publisher, executable, and protocol name; use your Partner Center identity for Store distribution):

```xml
<Package xmlns="http://schemas.microsoft.com/appx/manifest/foundation/windows10"
         xmlns:uap="http://schemas.microsoft.com/appx/manifest/uap/windows10"
         xmlns:uap3="http://schemas.microsoft.com/appx/manifest/uap/windows10/3"
         xmlns:rescap="http://schemas.microsoft.com/appx/manifest/foundation/windows10/restrictedcapabilities"
         IgnorableNamespaces="uap uap3 rescap">
  <Identity Name="Example.MyGame" Publisher="CN=Example" Version="1.0.0.0" ProcessorArchitecture="x64" />
  <Properties>
    <DisplayName>MyGame</DisplayName>
    <PublisherDisplayName>Example</PublisherDisplayName>
    <Logo>Assets\StoreLogo.png</Logo>
  </Properties>
  <Dependencies>
    <TargetDeviceFamily Name="Windows.Desktop" MinVersion="10.0.17763.0" MaxVersionTested="10.0.26100.0" />
  </Dependencies>
  <Resources><Resource Language="en-us" /></Resources>
  <Applications>
    <Application Id="Game" Executable="MyGame.2dog.exe" EntryPoint="Windows.FullTrustApplication">
      <uap:VisualElements DisplayName="MyGame" Description="MyGame" BackgroundColor="transparent"
                          Square150x150Logo="Assets\Square150.png" Square44x44Logo="Assets\Square44.png" />
      <Extensions>
        <uap3:Extension Category="windows.protocol">
          <uap3:Protocol Name="twodog-mygame-2dog" Parameters="--open-uri &quot;%1&quot;" />
        </uap3:Extension>
      </Extensions>
    </Application>
  </Applications>
  <Capabilities><rescap:Capability Name="runFullTrust" /></Capabilities>
</Package>
```

Place `StoreLogo.png` (50x50), `Square150.png` (150x150), and `Square44.png` (44x44) in `Properties/MSIX/Assets/`, then publish from the Godot project root:

```bash
dotnet publish MyGame.2dog -c Release -p:PublishProfile=win-x64-msix
```

The unsigned package is written to `dist/MyGame.2dog/win-x64-msix/MyGame.2dog.msix`. Sign it with a certificate matching `Publisher` for direct distribution (see [Microsoft's MSIX signing guide](https://learn.microsoft.com/en-us/windows/msix/package/sign-app-package-using-signtool)). Windows registers the protocol on install and routes links to `PrepareUriStartup`; for non-MSIX executables, use [runtime URI registration](/configuration/new-tricks/uri-schemas).

### Limits

- **WinUI 3:** single-file publishes always unpack all files on first launch (Windows App SDK requirement).
- **Editor variant:** cannot publish single-file (loads Godot editor tools from disk).
- **REPL:** cannot publish single-file; see [REPL publishing](/configuration/repl#publishing).

## ReadyToRun

Generic, Avalonia, WinForms, and WinUI 3 hosts support [ReadyToRun](https://learn.microsoft.com/dotnet/core/deploying/ready-to-run) with a RID:

```bash
dotnet publish MyGame.2dog -c Release -r win-x64 -p:PublishReadyToRun=true
```

ReadyToRun precompiles the host, `GodotSharp`, and `twodog`; game scripts remain JIT-compiled because Godot loads the game assembly from a stream. Browser, Android, iOS, and MAUI hosts run on Mono (no ReadyToRun) and use Mono AOT instead.

## Trimming

Native AOT, browser, Blazor, Android, iOS, and MAUI mobile publishes are trimmed. 2dog roots `GodotSharp`, `twodog`, the host, and your game assembly. Root any additional reflection-only assemblies explicitly:

```xml
<ItemGroup>
  <TrimmerRootAssembly Include="MyLibrary"/>
</ItemGroup>
```
