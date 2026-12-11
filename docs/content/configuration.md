---
title: MSBuild Configuration
description: "Shared 2dog settings, package versions, and configuration references for each host."
tagline: "Learn how to tune 2dog's MSBuild settings for every host."
---

# MSBuild Configuration

![Illus. Moritz Voss: a white anthro dog in a hacker hoodie and their blue robot dog tinkering with electronics](img/2dog-tinker.png)
*"Let's put it together exactly like you need it."*

Set host properties inside a `<PropertyGroup>` in the host's `.csproj`. Set
shared settings in the root
[`Directory.Build.props`](https://learn.microsoft.com/visualstudio/msbuild/customize-by-directory).

## Global Properties {#properties}

| Property | Default | Purpose |
| --- | --- | --- |
| `GodotProjectDir` | None | Directory containing `project.godot`; enables resource import and is embedded for `Engine.ResolveProjectDir()` |
| `TwoDogVariant` | `debug` in Debug, `editor` in Editor, `release` otherwise | Desktop/Android/iOS native variant; explicit settings override the default. Android and iOS do not support `editor`; browser hosts use `TwoDogWebVariant` |
| `TwoDogRemoveDuplicateGodotAnalyzers` | `false` | Removes duplicate analyzers from a host that also references a `Godot.NET.Sdk` game project |

For a host nested directly inside the Godot project:

```xml
<PropertyGroup>
  <GodotProjectDir>..</GodotProjectDir>
  <TwoDogRemoveDuplicateGodotAnalyzers>true</TwoDogRemoveDuplicateGodotAnalyzers>
</PropertyGroup>
```

The build resolves `GodotProjectDir` relative to the project file and embeds
it as an absolute path. The game project keeps its Godot source generator; only the
host should remove duplicate analyzers. Blazor clients are nested an extra
level and normally use `../..`.

See [Build Variants](./build-variants) for native selection and
[Resource Import](./import-tool) for import controls, including
`TwoDogAutoImport`, `TwoDogRequireImport`, and `GodotEditor`.

## Packages and Versions

Package versions begin with the embedded Godot version. Reference exact
versions. Projects that 2dog sets up keep them in one block of the root
`Directory.Build.props`:

```xml
<PropertyGroup Label="2dog">
  <TwoDogVersion>:2dog-version:</TwoDogVersion>
  <TwoDogNativesVersion>:natives-version:</TwoDogNativesVersion>
  <TwoDogGodotVersion>:godot-version:</TwoDogGodotVersion>
  <!-- TwoDogAvaloniaVersion, TwoDogWindowsAppSdkVersion, TwoDogAspNetCoreVersion, TwoDogMauiVersion,
       TwoDogQtBridgeVersion -->
</PropertyGroup>
```

Hosts reference those properties:

```xml
<PackageReference Include="2dog.engine" Version="$(TwoDogVersion)"/>
<PackageReference Include="2dog.browser-wasm" Version="[$(TwoDogNativesVersion)]"/>
```

`TwoDogAspNetCoreVersion` is a floating version on the patch level
(`major.minor.*`). Each restore of a Blazor host takes the newest ASP.NET Core
servicing release and its security fixes.

[`2dog update`](/cli/update) rewrites the version block and the game project's
`Godot.NET.Sdk` version, which cannot come from a property.
[`2dog doctor`](/cli/doctor) reports remaining literal versions and mismatched
Godot lines.

`2dog.engine` references the desktop meta packages `2dog.win-x64`,
`2dog.linux-x64`, and `2dog.osx-arm64`. Their targets select the native
library for the build or publish platform. Each pins the release, debug, and
editor packages. The build copies the selected library as
`libgodot-<variant>.dll`, `.so`, or `.dylib`.
`2dog.browser-wasm` pins both release and debug browser natives.

## Desktop Publishing

These properties apply to the generic, Avalonia, WinForms and WinUI hosts:

| Property                    | Default                   | Purpose                                                                                                         |
|-----------------------------|---------------------------|-----------------------------------------------------------------------------------------------------------------|
| `TwoDogExportPack`          | `true`                    | Export game content to a `.pck` next to the executable; `false` skips export, so supply game content separately |
| `TwoDogBakeShaders` | Unset on desktop | Rendering methods to bake for the target driver. Use `forward_plus;mobile`, either method alone, or `none`. Enable `shader_baker/enabled` in the preset. |
| `TwoDogDesktopExportPreset` | RID-mapped                | Preset in `export_presets.cfg`: `Windows Desktop`, `Linux`, or `macOS`, according to the publish target         |
| `TwoDogEmbedPack`           | `false`                   | Ship the `.pck` [inside the app](#single-file): in the executable, or a `.app` bundle on macOS                  |
| `PublishSelfContained`      | `true` in generated hosts | Bundle the .NET runtime; `false` requires an installed runtime                                                  |
| `PublishSingleFile`         | `false`                   | Pack the .NET runtime and your C# code into the [executable](#single-file)                                      |
| `PublishAot`                | `false`                   | Compile the host and managed game code into a [native executable](#native-aot)                                  |
| `PublishReadyToRun`         | `false`                   | Precompile the engine and host assemblies for [faster startup](#readytorun)                                     |

Generated desktop hosts build as `WinExe`, which hides the Windows console.
The generic host does this only in Release. To keep console output, set
`OutputType=Exe`. Linux and macOS treat `WinExe` as `Exe`.

## Native AOT

Generic, Avalonia, and WinUI hosts support `PublishAot=true` with debug or
release natives. The editor variant loads GodotTools at runtime and cannot
use Native AOT. WinForms does not support trimming or Native AOT.

Desktop Native AOT requires the platform's native toolchain:

- Windows: Visual Studio C++ build tools
- Linux: `clang` and `zlib1g-dev`
- macOS: Xcode command-line tools

Publish on the operating system that you target. See the
[.NET prerequisites](https://learn.microsoft.com/dotnet/core/deploying/native-aot/#prerequisites).

Native AOT trims the app. See [Trimming](#trimming) for assemblies that your
code uses only through reflection. Android has [experimental Native AOT](./configuration/android#native-aot)
with NDK requirements and different trimmer roots. Browser hosts use Mono's
AOT compiler through `RunAOTCompilation`, described in their host references.

## Single-file

A [single-file](https://learn.microsoft.com/dotnet/core/deploying/single-file/overview)
publish packs the .NET runtime and all of your C# code into the executable.
The generic, Avalonia, WinForms and WinUI hosts support it. Add
`TwoDogEmbedPack` to put the game pack inside the app as well:

```bash
dotnet publish MyGame.2dog -c Release -r win-x64 \
  -p:PublishSingleFile=true -p:TwoDogEmbedPack=true
```

The publish folder then holds:

| File                     | Contents                                                          |
|--------------------------|-------------------------------------------------------------------|
| `MyGame.2dog.exe`        | The .NET runtime, your code and the game pack                     |
| `libgodot-release.dll`   | The Godot engine, with the graphics libraries it loads beside it  |
| `licenses`               | License texts of those libraries; ship them with your game        |
| GDExtension libraries    | Only if your game uses GDExtensions; Godot loads them from here   |

Copy the whole folder. Linux has the same layout, with `.so` libraries. On
macOS you get an app bundle, described below.

### Pack Inside the App

`TwoDogEmbedPack=true` moves the game pack (`MyGame.2dog.pck`) into the app:

- **Windows and Linux:** into the executable.
- **macOS:** the publish creates `MyGame.2dog.app`. The executable and the
  libraries go to `Contents/MacOS`, the pack goes to `Contents/Resources`.
  `ApplicationId` sets the bundle identifier; the default is
  `com.example.MyGame.2dog`.

It also works for folder publishes and for [Native AOT](#native-aot).

### Sign After You Publish

Sign the executable or the `.app` as the last step, with
[SignTool](https://learn.microsoft.com/dotnet/framework/tools/signtool-exe) on
Windows or
[codesign](https://developer.apple.com/documentation/security/notarizing-macos-software-before-distribution)
on macOS. On Windows, the signature also covers the embedded pack. 2dog does
not embed a pack into an executable that is already signed, because that
would break the signature.

### Pack the whole Kitten Kaboodle

```bash
dotnet publish MyGame.2dog -c Release -r win-x64 \
  -p:PublishSingleFile=true -p:TwoDogEmbedPack=true -p:IncludeNativeLibrariesForSelfExtract=true
```

`IncludeNativeLibrariesForSelfExtract=true` also packs the Godot libraries
and your GDExtension libraries into the executable. Your game is then one
executable and the `licenses` folder. It is off by default, because:

- On first start, .NET unpacks the libraries, about 110 MB on Windows plus
  your GDExtensions, to
  `%TEMP%\.net\MyGame.2dog\` on Windows or `~/.net/MyGame.2dog/` on Linux and
  macOS. Later starts reuse them.
- Each update with new code unpacks again, into a new folder. Nothing deletes
  the old folders. If a folder is deleted, the next start unpacks it again.
- .NET does not check the unpacked files after that. Another program that runs
  as the same user could change them, and signing the executable does not
  prevent this.
- Some virus scanners distrust programs that unpack libraries and load them.
- Only native libraries move. Data files that Godot exports with a
  GDExtension stay next to the executable. If a GDExtension looks for a
  library next to the executable instead of next to itself, it fails; test
  each GDExtension that ships extra libraries.

See
[native libraries](https://learn.microsoft.com/dotnet/core/deploying/single-file/overview#native-libraries)
for how .NET handles them.

### Publish Profiles

New generic hosts come with a
[publish profile](https://learn.microsoft.com/visualstudio/deployment/publish-overview)
per desktop platform in `MyGame.2dog/Properties/PublishProfiles`:
`win-x64`, `linux-x64` and `osx-arm64`. Each one publishes a self-contained,
single-file [ReadyToRun](#readytorun) build with the game pack and the native
libraries inside, as above:

```bash
dotnet publish MyGame.2dog -p:PublishProfile=win-x64
```

The profiles publish to `dist/MyGame.2dog/<platform>/` at the project root,
next to the web hosts' `dist/MyGame.web/`. `dist/.gdignore` keeps the Godot
editor out of it. Each publish empties its folder first, so files from
earlier settings never ship; 2dog only empties folders inside `dist/`. Edit
the profiles to change the defaults or the `PublishDir`, or add your own.
Visual Studio lists them in its Publish dialog.

#### MSIX packages

The generic desktop host also has a `win-x64-msix` profile. On Windows it
publishes the same self-contained game, then packages it with the Windows
SDK's MakeAppx tool. For an existing host, copy `win-x64-msix.pubxml` and
`win-x64.pubxml` into `Properties/PublishProfiles/`.

Create `Properties/MSIX/AppxManifest.xml` in the host. This example packages
`MyGame.2dog.exe` and registers its generated URI scheme during installation.
Set the executable and scheme to the ones your host uses. Choose your own
package identity, publisher and four-part version. For Store distribution,
use the identity assigned in Partner Center.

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

Add your PNG artwork under `Properties/MSIX/Assets/` as `StoreLogo.png`
(50 x 50), `Square150.png` (150 x 150) and `Square44.png` (44 x 44).
Run this from the Godot project directory.

```bash
dotnet publish MyGame.2dog -c Release -p:PublishProfile=win-x64-msix
```

The unsigned package is `dist/MyGame.2dog/win-x64-msix/MyGame.2dog.msix`.
For direct distribution, sign it with a trusted code-signing certificate whose
subject matches the manifest's `Publisher`. With MSIX, Windows registers the
scheme at install time and passes links to the host's existing
`PrepareUriStartup` handler. For an ordinary executable, use
[runtime URI registration](/configuration/new-tricks/uri-schemas).
[Microsoft's MSIX signing guide](https://learn.microsoft.com/en-us/windows/msix/package/sign-app-package-using-signtool)

### Limits

- WinUI always unpacks all of its files on first start, because the Windows
  App SDK requires that for single-file apps.
- The editor variant cannot publish as a single file, because it loads Godot's
  editor tools from disk.
- REPL hosts cannot publish as a single file; see
  [REPL publishing](/configuration/repl#publishing).

## ReadyToRun

Generic, Avalonia, WinForms, and WinUI hosts support
[ReadyToRun](https://learn.microsoft.com/dotnet/core/deploying/ready-to-run)
with a runtime identifier:

```bash
dotnet publish MyGame.2dog -c Release -r win-x64 -p:PublishReadyToRun=true
```

It precompiles the host assembly and the engine assemblies `GodotSharp` and
`twodog`. The JIT still compiles game scripts, because Godot loads the game
assembly from a stream.

Browser and Android hosts run on Mono, which has no ReadyToRun; use
`RunAOTCompilation` there.

## Trimming

Native AOT, browser, Blazor and Android publishes are trimmed. 2dog keeps
`GodotSharp`, `twodog`, the host and your game assembly whole. If your code
uses another assembly only through reflection, add it as a trimmer root:

```xml
<ItemGroup>
  <TrimmerRootAssembly Include="MyLibrary"/>
</ItemGroup>
```
