"""Pack the iOS runtime NuGets from stub archives and exercise their targets, plus the 2dog.ios host targets from
source, without the ios workload, a Mac or a device."""
import hashlib
import json
import os
from pathlib import Path
import subprocess
import tempfile
import unittest
import zipfile

REPO = Path(__file__).resolve().parents[2]
RIDS = ("ios-arm64", "iossimulator-arm64")


def xml(value):
    return str(value).replace("&", "&amp;").replace('"', "&quot;")


def msbuild(project, target, cwd, timeout=60):
    return subprocess.run(["dotnet", "msbuild", str(project), f"-t:{target}", "-nologo"], cwd=cwd,
                          text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=timeout)


class IosSimulatorSigning(unittest.TestCase):
    def test_simulator_and_device_keep_the_sdk_runtime(self):
        # Ask the SDK to resolve Mono without installing the Apple workload or building the app.
        for rid in RIDS:
            result = subprocess.run([
                "dotnet", "msbuild", "tests/ios/host/ios-smoke.csproj", "-nologo",
                "-p:MSBuildEnableWorkloadResolver=false", "-p:UseMonoRuntime=true", "-p:SelfContained=true",
                f"-p:RuntimeIdentifier={rid}", "-t:ProcessFrameworkReferences", "-getItem:KnownRuntimePack,RuntimePack",
            ], cwd=REPO, check=True, capture_output=True, text=True, timeout=60)
            items = json.loads(result.stdout)["Items"]
            default = next(pack["LatestRuntimeFrameworkVersion"] for pack in items["KnownRuntimePack"]
                           if pack["TargetFramework"] == "net10.0" and pack.get("RuntimePackLabels") == "Mono")
            versions = {pack["Identity"]: pack["NuGetPackageVersion"] for pack in items["RuntimePack"]}
            self.assertEqual(default, versions[f"Microsoft.NETCore.App.Runtime.Mono.{rid}"], rid)

    def test_strip_the_defective_signature_before_the_sdk_rewrites_the_install_name(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            bundle = root / "Test App.app"
            bundle.mkdir()
            source = root / "libmono-component-hot_reload.dylib"
            source.write_bytes(b"original signature\n")
            original_hash = hashlib.sha256(source.read_bytes()).hexdigest()
            source_copy = root / "runtime-pack-copy"
            source_copy.hardlink_to(source)
            other = root / "other.dylib"
            other.write_bytes(source.read_bytes())

            tool = root / ("codesign.cmd" if os.name == "nt" else "codesign")
            tool.write_text(
                '@if not "%1"=="--remove-signature" exit /b 1\n@echo stripped>>"%2"\n' if os.name == "nt" else
                '#!/bin/sh\n[ "$1" = --remove-signature ] || exit 1\necho stripped >> "$2"\n')
            tool.chmod(0o755)
            project = root / "Signing.proj"
            project.write_text(f'''<Project>
  <PropertyGroup>
    <TargetFramework>net10.0-ios</TargetFramework>
    <OutputType>Exe</OutputType>
    <IsMacEnabled>true</IsMacEnabled>
    <_CodesignAppBundleCondition>$(EnableCodeSigning)</_CodesignAppBundleCondition>
    <AppBundleDir>Test App.app</AppBundleDir>
    <IntermediateOutputPath>obj/</IntermediateOutputPath>
    <CodesignExe>{xml(tool)}</CodesignExe>
  </PropertyGroup>
  <ItemGroup>
    <RuntimePack Include="Microsoft.NETCore.App.Runtime.Mono.$(RuntimeIdentifier)"
                 FrameworkName="Microsoft.NETCore.App" NuGetPackageVersion="$(Version)" />
  </ItemGroup>
  <Import Project="{xml(REPO / 'Directory.Build.targets')}" />
  <Target Name="_ComputePublishLocation">
    <ItemGroup>
      <_FileNativeReference Include="{source.name}" Kind="Dynamic" RelativePath="{source.name}" />
      <_FileNativeReference Include="{other.name}" Kind="Dynamic" RelativePath="{other.name}" />
    </ItemGroup>
  </Target>
  <Target Name="_ComputeDynamicLibrariesToReidentify">
    <ItemGroup>
      <_DynamicLibraryToReidentify Include="@(_FileNativeReference)" Condition="'%(Kind)' == 'Dynamic'" />
    </ItemGroup>
  </Target>
  <Target Name="_InstallNameTool" DependsOnTargets="_ComputePublishLocation;_ComputeDynamicLibrariesToReidentify">
    <Copy SourceFiles="@(_DynamicLibraryToReidentify)"
          DestinationFiles="@(_DynamicLibraryToReidentify->'$(AppBundleDir)/%(RelativePath)')" />
    <WriteLinesToFile File="$(AppBundleDir)/{source.name}" Lines="@executable_path/{source.name}" />
  </Target>
  <Target Name="_CodesignAppBundle" DependsOnTargets="_InstallNameTool">
    <Copy SourceFiles="$(AppBundleDir)/{source.name}" DestinationFiles="seen-by-signer" />
  </Target>
</Project>''')

            def sign(rid="iossimulator-arm64", version="10.0.16", enabled="true"):
                subprocess.run(["dotnet", "msbuild", str(project), "-nologo", "-t:_CodesignAppBundle",
                                f"-p:RuntimeIdentifier={rid}", f"-p:Version={version}",
                                f"-p:EnableCodeSigning={enabled}",
                                f"-p:_TwoDogMono1016Hash={original_hash}"],
                               cwd=REPO, check=True, timeout=60)
                return (root / "seen-by-signer").read_text()

            rewritten = f"@executable_path/{source.name}\n"
            self.assertEqual("original signature\n" + rewritten, sign(rid="ios-arm64"))
            self.assertEqual("original signature\n" + rewritten, sign(version="10.0.17"))
            self.assertEqual("original signature\n" + rewritten, sign(enabled="false"))
            self.assertEqual("original signature\nstripped\n" + rewritten, sign())
            self.assertEqual("original signature\nstripped\n" + rewritten, sign())
            self.assertEqual(b"original signature\n", (bundle / other.name).read_bytes())
            self.assertEqual(b"original signature\n", source_copy.read_bytes())
            self.assertEqual(b"original signature\n", source.read_bytes())
            source.write_bytes(b"new signature\n")
            self.assertEqual("new signature\n" + rewritten, sign())


class IosPackages(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.temp = tempfile.TemporaryDirectory(prefix="2dog-ios-packages-")
        cls.root = Path(cls.temp.name)
        cls.bin = cls.root / "natives"
        cls.feed = cls.root / "feed"
        # Packaging fixtures only need NETStandard.Library from nuget.org.
        cls.restore_config = cls.root / "NuGet.Config"
        cls.restore_config.write_text(
            '<configuration><packageSources><clear/>'
            '<add key="nuget.org" value="https://api.nuget.org/v3/index.json"/>'
            '</packageSources></configuration>')
        cls.restore_packages = os.environ.get("TWODOG_TEST_RESTORE_PACKAGES", str(cls.root / "restore"))
        # MSBuild owns the rule: CI builds other than tags add a ci suffix.
        cls.version = subprocess.run(["dotnet", "msbuild", str(REPO / "twodog.engine/twodog.engine.csproj"),
                                      "-getProperty:NativesVersion"], check=True, capture_output=True, text=True).stdout.strip()
        cls.packages = cls.root / "cache"
        for rid in RIDS:
            for target in ("template_debug", "template_release"):
                directory = cls.bin / "ios" / target / rid
                directory.mkdir(parents=True)
                (directory / "libgodot.a").write_bytes(f"{rid}/{target}".encode())
        for rid in RIDS:
            command = ["dotnet", "pack", str(REPO / f"platforms/twodog.{rid}/twodog.{rid}.csproj"),
                       "--nologo", f"-p:GodotBinDir={cls.bin.as_posix()}/", f"-p:PackageOutputPath={cls.feed}",
                       f"-p:RestoreConfigFile={cls.restore_config}", f"-p:RestorePackagesPath={cls.restore_packages}",
                       "-p:NuGetAudit=false"]
            result = subprocess.run(command, cwd=REPO, text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=180)
            if result.returncode:
                raise RuntimeError(f"{' '.join(command)}\n{result.stdout}")
        for package in cls.feed.glob("*.nupkg"):
            with zipfile.ZipFile(package) as archive:
                # NuGet global cache layout, consumed exactly as installed package targets would be.
                stem = package.name.removesuffix(f".{cls.version}.nupkg")
                archive.extractall(cls.packages / stem / cls.version)

    @classmethod
    def tearDownClass(cls):
        cls.temp.cleanup()

    def consumer(self, rid="ios-arm64", variant="release", platform="ios", missing=False):
        directory = Path(tempfile.mkdtemp(dir=self.root))
        imports = "".join(
            f'<Import Project="{xml(self.packages / f"2dog.{r}" / self.version / "build" / f"2dog.{r}.targets")}"/>' for r in RIDS)
        project = directory / "Consumer.proj"
        cache = directory / "empty-cache" if missing else self.packages
        project.write_text(f'''<Project>
<PropertyGroup><TargetPlatformIdentifier>{platform}</TargetPlatformIdentifier><RuntimeIdentifier>{rid}</RuntimeIdentifier>
<TwoDogVariant>{variant}</TwoDogVariant><NuGetPackageRoot>{xml(cache.as_posix())}</NuGetPackageRoot>
<TwoDogLocalGodotBin>{xml((directory / 'absent').as_posix())}/</TwoDogLocalGodotBin></PropertyGroup>
{imports}
<Target Name="Collect" DependsOnTargets="TwoDogResolveIosNatives">
<WriteLinesToFile File="{xml(directory / 'items.txt')}" Lines="@(NativeReference->'%(Kind)|%(ForceLoad)|%(LinkWithSwiftSystemLibraries)|%(FullPath)')" Overwrite="true"/>
</Target></Project>''')
        result = msbuild(project, "Collect", REPO)
        items = (directory / "items.txt").read_text().splitlines() if (directory / "items.txt").exists() else []
        return result, items

    def test_resolver_links_the_selected_variant_with_force_load(self):
        for rid in RIDS:
            for variant, target in (("release", "template_release"), ("debug", "template_debug")):
                with self.subTest(rid=rid, variant=variant):
                    result, items = self.consumer(rid, variant)
                    self.assertEqual(0, result.returncode, result.stdout)
                    self.assertEqual(1, len(items), items)
                    kind, force_load, swift, path = items[0].split("|")
                    self.assertEqual(("Static", "True", "True"), (kind, force_load, swift))
                    self.assertEqual(f"{rid}/{target}".encode(), Path(path).read_bytes())

    def test_editor_variant_and_missing_payload_fail_clearly(self):
        result, _ = self.consumer(variant="editor")
        self.assertNotEqual(0, result.returncode)
        self.assertIn("TDGI001", result.stdout)
        result, _ = self.consumer(missing=True)
        self.assertNotEqual(0, result.returncode)
        self.assertIn("TDGI003", result.stdout)

    def test_unsupported_rid_and_other_platforms_are_inert_or_refused(self):
        result, items = self.consumer(rid="ios-x64")
        self.assertNotEqual(0, result.returncode)
        self.assertIn("TDGI002", result.stdout)
        result, items = self.consumer(platform="android")
        self.assertEqual(0, result.returncode, result.stdout)
        self.assertEqual([], items)


class IosHostTargets(unittest.TestCase):
    """twodog.ios/build/2dog.ios.targets from source: the pack bundle resource, roots and validation."""

    def project(self, root, properties="", pack=None, rid="iossimulator-arm64"):
        targets = REPO / "twodog.ios/build/2dog.ios.targets"
        pack_property = f"<TwoDogIosPack>{xml(pack)}</TwoDogIosPack>" if pack else ""
        project = root / "Host.proj"
        project.write_text(f'''<Project>
<PropertyGroup><TargetPlatformIdentifier>ios</TargetPlatformIdentifier><RuntimeIdentifier>{rid}</RuntimeIdentifier>
<Configuration>Debug</Configuration><TwoDogIosGameAssembly>MyGame</TwoDogIosGameAssembly>{pack_property}{properties}</PropertyGroup>
<Import Project="{xml(targets)}"/>
<Target Name="ResolveReferences"/>
<Target Name="PrepareForBuild"/>
<Target Name="_CollectBundleResources"/>
<Target Name="Collect" DependsOnTargets="PrepareForBuild;_CollectBundleResources">
<WriteLinesToFile File="{xml(root / 'bundle.txt')}" Lines="@(BundleResource->'%(Link)|%(FullPath)')" Overwrite="true"/>
<WriteLinesToFile File="{xml(root / 'roots.txt')}" Lines="@(TrimmerRootAssembly)" Overwrite="true"/>
<WriteLinesToFile File="{xml(root / 'symbols.txt')}" Lines="@(ReferenceNativeSymbol->'%(Identity)|%(SymbolType)')" Overwrite="true"/>
<WriteLinesToFile File="{xml(root / 'natives.txt')}" Lines="@(NativeReference->'%(Identity)|%(Kind)|%(ForceLoad)')" Overwrite="true"/>
<WriteLinesToFile File="{xml(root / 'props.txt')}" Lines="$(TwoDogVariant)|$(TwoDogExportPack)|$(UseInterpreter)" Overwrite="true"/>
</Target></Project>''')
        return project

    def test_pack_becomes_the_bundle_resource_and_the_game_is_rooted(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            pack = root / "exported.pck"
            pack.write_bytes(b"pck")
            result = msbuild(self.project(root, pack=pack), "Collect", REPO)
            self.assertEqual(0, result.returncode, result.stdout)
            self.assertEqual([f"game.pck|{pack}"], (root / "bundle.txt").read_text().splitlines())
            roots = (root / "roots.txt").read_text().split()
            for expected in ("GodotSharp", "twodog", "twodog.ios", "MyGame"):
                self.assertIn(expected, roots)
            # The app links with -dead_strip: 2dog.engine's libgodot import survives only as a named symbol.
            self.assertEqual(["set_load_from_executable_fn|Function"], (root / "symbols.txt").read_text().split())
            self.assertEqual("debug|false|true", (root / "props.txt").read_text().strip())

    @staticmethod
    def gdextension_project(root, xcframework=True, dependency=True):
        """A Godot project with one .gdextension: an xcframework (device and Simulator slices) or a static library."""
        game = root / "game"
        (game / "bin").mkdir(parents=True)
        (game / "project.godot").write_text("")
        if xcframework:
            framework = game / "bin/probe.xcframework"
            for identifier, variant in (("ios-arm64", ""), ("ios-arm64_x86_64-simulator", "simulator")):
                (framework / identifier).mkdir(parents=True)
                (framework / identifier / "libprobe.a").write_bytes(b"!<arch>\n")
            # Pretty-printed like xcodebuild's output: whitespace between each key and its value.
            slices = "".join(f'''
		<dict>
			<key>LibraryIdentifier</key>
			<string>{identifier}</string>
			<key>LibraryPath</key>
			<string>libprobe.a</string>
			<key>SupportedArchitectures</key>
			<array>
				<string>arm64</string>{extra}
			</array>
			<key>SupportedPlatform</key>
			<string>ios</string>{variant}
		</dict>''' for identifier, extra, variant in (
                ("ios-arm64", "", ""),
                ("ios-arm64_x86_64-simulator", "\n\t\t\t\t<string>x86_64</string>",
                 "\n\t\t\t<key>SupportedPlatformVariant</key>\n\t\t\t<string>simulator</string>")))
            (framework / "Info.plist").write_text(f'''<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
	<key>AvailableLibraries</key>
	<array>{slices}
	</array>
	<key>CFBundlePackageType</key>
	<string>XFWK</string>
	<key>XCFrameworkFormatVersion</key>
	<string>1.0</string>
</dict>
</plist>
''')
            library = "res://bin/probe.xcframework"
        else:
            (game / "bin/libprobe.a").write_bytes(b"!<arch>\n")
            library = "res://bin/libprobe.a"
        (game / "bin/libdep.a").write_bytes(b"!<arch>\n")
        dependencies = '\n[dependencies]\n\nios.arm64 = {"res://bin/libdep.a": ""}\n' if dependency else ""
        (game / "probe.gdextension").write_text(f'''[configuration]

entry_symbol = "probe_init"
compatibility_minimum = "4.7"

[libraries]

macos = "res://bin/libprobe.dylib"
ios.arm64 = "{library}"
{dependencies}''')
        return game

    def test_gdextension_xcframework_slice_and_dependency_are_linked_with_the_entry_symbol(self):
        for rid, identifier in (("iossimulator-arm64", "ios-arm64_x86_64-simulator"), ("ios-arm64", "ios-arm64")):
            with self.subTest(rid=rid), tempfile.TemporaryDirectory() as directory:
                root = Path(directory)
                game = self.gdextension_project(root)
                pack = root / "exported.pck"
                pack.write_bytes(b"pck")
                properties = f"<TwoDogGodotProjectFullPath>{xml(game)}</TwoDogGodotProjectFullPath>"
                result = msbuild(self.project(root, properties, pack=pack, rid=rid), "Collect", REPO)
                self.assertEqual(0, result.returncode, result.stdout)
                natives = (root / "natives.txt").read_text().splitlines()
                self.assertEqual([f"{game / 'bin/probe.xcframework' / identifier / 'libprobe.a'}|Static|True",
                                  f"{game / 'bin/libdep.a'}|Static|True"], natives)
                symbols = (root / "symbols.txt").read_text().split()
                self.assertEqual(["set_load_from_executable_fn|Function", "probe_init|Function"], symbols)

    def test_gdextension_static_library_links_as_is_and_missing_files_fail_with_codes(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            game = self.gdextension_project(root, xcframework=False, dependency=False)
            pack = root / "exported.pck"
            pack.write_bytes(b"pck")
            properties = f"<TwoDogGodotProjectFullPath>{xml(game)}</TwoDogGodotProjectFullPath>"
            result = msbuild(self.project(root, properties, pack=pack), "Collect", REPO)
            self.assertEqual(0, result.returncode, result.stdout)
            self.assertEqual([f"{game / 'bin/libprobe.a'}|Static|True"], (root / "natives.txt").read_text().splitlines())
            # The listed library is gone: TDGI009; opting out skips the extension entirely.
            (game / "bin/libprobe.a").unlink()
            result = msbuild(self.project(root, properties, pack=pack), "Collect", REPO)
            self.assertNotEqual(0, result.returncode)
            self.assertIn("TDGI009", result.stdout)
            result = msbuild(self.project(root, properties + "<TwoDogIosGdExtensions>false</TwoDogIosGdExtensions>", pack=pack), "Collect", REPO)
            self.assertEqual(0, result.returncode, result.stdout)
            self.assertEqual("", (root / "natives.txt").read_text().strip())
        with tempfile.TemporaryDirectory() as directory:
            # An xcframework without a Simulator slice: TDGI010 for the Simulator, fine for devices.
            root = Path(directory)
            game = self.gdextension_project(root, dependency=False)
            plist = game / "bin/probe.xcframework/Info.plist"
            plist.write_text(plist.read_text().replace("<string>simulator</string>", "<string>maccatalyst</string>"))
            pack = root / "exported.pck"
            pack.write_bytes(b"pck")
            properties = f"<TwoDogGodotProjectFullPath>{xml(game)}</TwoDogGodotProjectFullPath>"
            result = msbuild(self.project(root, properties, pack=pack), "Collect", REPO)
            self.assertNotEqual(0, result.returncode)
            self.assertIn("TDGI010", result.stdout)
            result = msbuild(self.project(root, properties, pack=pack, rid="ios-arm64"), "Collect", REPO)
            self.assertEqual(0, result.returncode, result.stdout)

    def test_missing_pack_unsupported_rid_and_native_aot_fail_with_codes(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            result = msbuild(self.project(root), "Collect", REPO)
            self.assertNotEqual(0, result.returncode)
            self.assertIn("TDGI006", result.stdout)
            pack = root / "exported.pck"
            pack.write_bytes(b"pck")
            result = msbuild(self.project(root, "<PublishAot>true</PublishAot>", pack), "Collect", REPO)
            self.assertIn("TDGI004", result.stdout)
            result = msbuild(self.project(root, "<RuntimeIdentifier>ios-x64</RuntimeIdentifier>", pack), "Collect", REPO)
            self.assertIn("TDGI005", result.stdout)
            result = msbuild(self.project(root, "<TwoDogVariant>editor</TwoDogVariant>", pack), "Collect", REPO)
            self.assertIn("TDGI001", result.stdout)


if __name__ == "__main__":
    unittest.main()
