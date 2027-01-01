---
title: MSBuild Configuration
description: "Set MSBuild properties for one 2dog host or share them across your solution."
tagline: "Choose what to include when you publish your game."
---

# MSBuild Configuration

Run [`dnx 2dog configure`](/cli/configure) to choose settings for an
existing host, including [how it runs GDScript](/cli/configure#choose-how-to-run-gdscript).
You can also edit the host's `.csproj` directly. To share settings
across projects, put them in the root [`Directory.Build.props`](https://learn.microsoft.com/visualstudio/msbuild/customize-by-directory).

![Illus. Moritz Voss: a white anthro dog in a hacker hoodie and their blue robot dog tinkering with electronics](img/2dog-tinker.png)

## Global properties {#properties}

A typical host lives one level below `project.godot`. Set the path to the
game directory in the host's `.csproj`.

```xml
<PropertyGroup>
  <GodotProjectDir>..</GodotProjectDir>
</PropertyGroup>
```

For a Blazor client, use `../..` because it sits one level deeper.

| Property | Default | Purpose |
| --- | --- | --- |
| `GodotProjectDir` | Unset | Find `project.godot` and enable resource import |
| `TwoDogVariant` | Follows the build configuration | Select the native engine |
| `TwoDogEnableGodotSourceGenerators` | Unset | Enable Godot source generation in a `Microsoft.NET.Sdk` project |

2dog embeds the absolute game path for `Engine.ResolveProjectDir()`.
See [Resource Import](/import-tool#properties) to force an import or
choose a different editor.

An explicit [build variant](/build-variants) overrides the default.
Browser hosts use `TwoDogWebVariant`. Android and iOS support the debug
and release engines.

### Godot source generators

2dog selects one matching generator for a `Godot.NET.Sdk` game. A host
that just launches the game needs no generator settings.

If a `Microsoft.NET.Sdk` host defines its own Godot scripts, such as a
`Node` that handles editor shortcuts in `_Input`, add this property to the
host's `.csproj` alongside `GodotProjectDir`.

```xml
<TwoDogEnableGodotSourceGenerators>true</TwoDogEnableGodotSourceGenerators>
```

In older hosts, remove `TwoDogRemoveDuplicateGodotAnalyzers` when you opt
in. Setting it to `true` disables the generator even when explicitly enabled.

## Packages and versions

To align the engine, native packages and Godot SDK, run
[`dnx 2dog update`](/cli/update). Generated projects keep the versions
in the root `Directory.Build.props`. The managed and native revisions can
differ, so use the matching property for each reference.

```xml
<PropertyGroup Label="2dog">
  <TwoDogVersion>:2dog-version:</TwoDogVersion>
  <TwoDogNativesVersion>:natives-version:</TwoDogNativesVersion>
  <TwoDogGodotVersion>:godot-version:</TwoDogGodotVersion>
  <!-- TwoDogAvaloniaVersion, TwoDogWindowsAppSdkVersion, TwoDogAspNetCoreVersion, TwoDogMauiVersion,
       TwoDogQtBridgeVersion -->
</PropertyGroup>
```

In the host's `.csproj`, use `TwoDogVersion` for the managed engine and
`TwoDogNativesVersion` for a native package. The brackets pin the native
package to that exact version.

```xml
<PackageReference Include="2dog.engine" Version="$(TwoDogVersion)"/>
<PackageReference Include="2dog.browser-wasm" Version="[$(TwoDogNativesVersion)]"/>
```

[`2dog doctor`](/cli/doctor) flags literal package versions and mismatched
Godot versions. The game project's `Godot.NET.Sdk` version stays literal
and `2dog update` keeps it in sync. Blazor uses `major.minor.*` for
`TwoDogAspNetCoreVersion` so restores include ASP.NET Core servicing fixes.

::: details Which native packages does a host restore?
`2dog.engine` brings in `2dog.win-x64`, `2dog.linux-x64` and `2dog.osx-arm64`.
Each pins the release, debug and editor libraries. The build copies the
selected `libgodot` file. Browser packages include debug and release.
:::

## Desktop publishing

For a generic desktop host, start with a [publish profile](#publish-profiles).
For example, the following command writes a Windows build to
`dist/MyGame.2dog/win-x64/`. Publishing cleans this folder first.

```bash
dotnet publish MyGame.2dog -p:PublishProfile=win-x64
```

To customize a generic, Avalonia, WinForms or WinUI 3 build, set the
properties below. Check [Native AOT support](#native-aot) before enabling
it for your framework.

| Property | Default | Purpose |
| --- | --- | --- |
| `TwoDogExportPack` | `true` | Export game content to a `.pck` next to the executable; `false` skips export |
| `TwoDogBakeShaders` | Unset on desktop | [Bake shaders](#shader-baking) for one or more renderers and drivers, or use `none` to skip baking |
| `TwoDogDesktopExportPreset` | RID-mapped | Preset in `export_presets.cfg`: `Windows Desktop`, `Linux`, or `macOS` |
| `TwoDogEmbedPack` | `false` | Ship the `.pck` [inside the app](#pack-inside-the-app) (executable or macOS `.app`) |
| `ApplicationIcon` | `2dog.ico` in generated hosts | Windows icon for the executable; the generic host's window also uses it unless the Godot project sets `application/config/icon` |
| `PublishSelfContained` | `true` in generated hosts | Bundle the .NET runtime; `false` requires an installed runtime |
| `PublishSingleFile` | `false` | Pack the .NET runtime and managed code into the [executable](#single-file) |
| `PublishAot` | `false` | Compile host and managed game code to a [native executable](#native-aot) |
| `PublishReadyToRun` | `false` | Precompile host and engine assemblies for [faster startup](#readytorun) |

If you need console output on Windows, set `OutputType` to `Exe` in the
host project. The generated desktop UI hosts use `WinExe` to hide the
console. The generic host does this in Release builds. Linux and macOS
treat `WinExe` as `Exe`.

## Shader baking

Set `shader_baker/enabled=true` in the export preset's options in
`export_presets.cfg`. In the host project, list the renderers to bake in
`TwoDogBakeShaders`. To choose the drivers for a renderer, append a colon
and join their names with `+`.

```xml
<PropertyGroup>
  <TwoDogBakeShaders>forward_plus:vulkan+d3d12+metal;mobile:vulkan+metal</TwoDogBakeShaders>
</PropertyGroup>
```

On Windows, this packs Forward+ shaders for Vulkan and Direct3D 12, and
Mobile shaders for Vulkan. When publishing the same project for Linux,
both renderers get Vulkan shaders. Each export uses the platform of the
selected preset and skips drivers outside its row.

| Export platform | Shader drivers |
| --- | --- |
| Windows | `vulkan`, `d3d12`, `webgpu` |
| Linux | `vulkan`, `webgpu` |
| macOS | `metal`, `vulkan`, `webgpu` |
| Android | `vulkan` |
| iOS | `metal` |
| Web | `webgpu` |

Bake Direct3D 12 on Windows and Metal on macOS. Publishing fails if none of
the requested drivers apply to the preset, or if the build machine can't
bake a driver that applies. Baking leaves the game's settings unchanged.

2dog runs a separate bake for each renderer and driver, then merges the
caches into one pack. It checks each bake for scene shaders and verifies
that the final pack contains the caches from every bake, including custom
shader caches. A failed bake or missing cache stops publishing.

A renderer without a driver list uses the preset's project settings.
For example, `forward_plus;mobile` bakes both for the preset's driver.
Use `none` to skip baking. Compatibility (`gl_compatibility`) always
compiles shaders at runtime. See also [WebGPU baking defaults](/configuration/new-tricks/web-renderers).

## Native AOT

Use Native AOT to compile the host and game ahead of time. For a generic,
Avalonia or WinUI 3 host, publish on the target operating system with
`PublishAot` set to `true`. Choose the debug or release engine. The editor
engine loads GodotTools at runtime and can't use Native AOT.

| Build machine | Required tools |
| --- | --- |
| Windows | Visual Studio C++ build tools |
| Linux | `clang` and `zlib1g-dev` |
| macOS | Xcode command-line tools |

Check the [.NET prerequisites](https://learn.microsoft.com/dotnet/core/deploying/native-aot/#prerequisites)
and [preserve code loaded through reflection](#trimming).

WinForms, iOS and MAUI don't support Native AOT.
[Android's experimental support](/configuration/android#native-aot)
requires the NDK. [Web](/configuration/web#trimming-and-aot) and
[Blazor](/configuration/blazor) use Mono's `RunAOTCompilation`.

## Single-file

For generic, Avalonia, WinForms and WinUI 3 hosts, a
[single-file publish](https://learn.microsoft.com/dotnet/core/deploying/single-file/overview)
bundles the .NET runtime and managed code in the executable. Add
`TwoDogEmbedPack=true` to include the game pack. Native libraries still
ship separately unless you [enable extraction](#single-file-executable).

```bash
dotnet publish MyGame.2dog -c Release -r win-x64 \
  -p:PublishSingleFile=true -p:TwoDogEmbedPack=true
```

On Windows, distribute the files below together. On Linux, look for
`.so` libraries. On macOS, distribute the `.app` bundle.

| File | Contents |
| --- | --- |
| `MyGame.2dog.exe` | .NET runtime, managed code, and embedded game pack |
| `libgodot-release.dll` and adjacent graphics libraries | Godot engine and graphics dependencies |
| `licenses` | Third-party license texts to ship with your game |
| GDExtension libraries | Present only if your game uses GDExtensions |

### Pack inside the app

Set `TwoDogEmbedPack` to `true` to include `MyGame.2dog.pck` in a folder,
single-file or [Native AOT](#native-aot) publish.

On Windows and Linux, the pack goes inside the executable. On macOS,
2dog creates `MyGame.2dog.app`, places binaries in `Contents/MacOS` and
writes the pack to `Contents/Resources`. Set `ApplicationId` to change the
default bundle ID, `com.example.MyGame.2dog`.

### Sign after you publish

On Windows, 2dog refuses to embed a pack in an already signed executable.
Publish first so your signature covers the pack. Sign the finished
executable with [SignTool](https://learn.microsoft.com/dotnet/framework/tools/signtool-exe)
or the macOS app with [codesign](https://developer.apple.com/documentation/security/notarizing-macos-software-before-distribution).

### Single-file executable

To bundle the native libraries too, add `IncludeNativeLibrariesForSelfExtract`.
The first launch extracts them to disk. Keep the `licenses/` folder beside
the executable.

```bash
dotnet publish MyGame.2dog -c Release -r win-x64 \
  -p:PublishSingleFile=true -p:TwoDogEmbedPack=true -p:IncludeNativeLibrariesForSelfExtract=true
```

The executable includes native GDExtension libraries. Keep their data
files beside the executable and test extensions that locate companion
libraries by path.

On first launch, .NET extracts about 110 MB plus your extensions. It
creates a new directory for each update and leaves older copies on disk.

| Platform | Extraction directory |
| --- | --- |
| Windows | `%TEMP%\.net\MyGame.2dog\` |
| Linux and macOS | `$HOME/.net/MyGame.2dog/` |

The default folder publish avoids extraction. Some antivirus scanners flag
self-extracting binaries. Signing the executable doesn't make .NET recheck
files after extraction. See [.NET native library extraction](https://learn.microsoft.com/dotnet/core/deploying/single-file/overview#native-libraries).

### Publish profiles

Choose `win-x64`, `linux-x64` or `osx-arm64` in Visual Studio's Publish
dialog or pass the name on the command line as in the
[Windows example](#desktop-publishing).

Each [profile](https://learn.microsoft.com/visualstudio/deployment/publish-overview)
produces a self-contained [ReadyToRun](#readytorun) build with the game
pack and native libraries inside the executable. It cleans
`dist/MyGame.2dog/<platform>/` before writing. Godot ignores the output
because of `dist/.gdignore`.

To change a profile, edit its `.pubxml` file in
`MyGame.2dog/Properties/PublishProfiles/`.

#### MSIX packages

The `win-x64-msix` profile uses MakeAppx to package the self-contained
Windows build. For an older host, copy `win-x64-msix.pubxml` and
`win-x64.pubxml` into `Properties/PublishProfiles/`.

Create `Properties/MSIX/AppxManifest.xml`. Replace the identity, publisher,
executable and protocol name in the example with your own values. For
Store distribution, use the identity from Partner Center.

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

Put three logos in `Properties/MSIX/Assets/`. Use 50 by 50 pixels for
`StoreLogo.png`, 150 by 150 for `Square150.png` and 44 by 44 for
`Square44.png`.

Publish from the game directory.

```bash
dotnet publish MyGame.2dog -c Release -p:PublishProfile=win-x64-msix
```

The unsigned package is `dist/MyGame.2dog/win-x64-msix/MyGame.2dog.msix`.
For direct distribution, [sign the package](https://learn.microsoft.com/en-us/windows/msix/package/sign-app-package-using-signtool)
with a certificate matching `Publisher`.

Windows registers the protocol on installation and routes links to
`PrepareUriStartup`. For executables distributed without MSIX, use
[runtime URI registration](/configuration/new-tricks/uri-schemas).

### Limits

WinUI 3 extracts all files on first launch because the Windows App SDK
requires them on disk.

The editor engine also needs its tools on disk. Neither the editor
variant nor the [REPL host](/configuration/repl#publishing) supports
single-file publishing.

## ReadyToRun

To precompile a generic, Avalonia, WinForms or WinUI 3 host with
[ReadyToRun](https://learn.microsoft.com/dotnet/core/deploying/ready-to-run),
specify the target runtime with `-r`. This example targets Windows x64.

```bash
dotnet publish MyGame.2dog -c Release -r win-x64 -p:PublishReadyToRun=true
```

ReadyToRun precompiles the host, `GodotSharp` and `twodog`. Godot loads
your game assembly from a stream, so the runtime compiles game scripts
as they run. For browsers and mobile hosts that run on Mono, use Mono AOT.

## Trimming

If a library works in development but disappears from a published game,
check whether you load it through reflection. The trimmer can remove code
it can't see your game calling.

Native AOT, browser, Blazor, Android, iOS and mobile MAUI builds use
trimming. 2dog preserves `GodotSharp`, `twodog`, the host and the game
assembly. To keep another library, add it to the host project.

```xml
<ItemGroup>
  <TrimmerRootAssembly Include="MyLibrary"/>
</ItemGroup>
```
