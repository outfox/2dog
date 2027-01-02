"""Integration tests against packed bindings; no native engine or window is started.

Run after packing bindings, engine and the precision-neutral integrations (poe build-managed
or poe pack-double):
    uv run tests/bindings/test_packages.py [--precision double] [--feed packages] [--version VERSION]
"""
import argparse
import json
import os
import platform
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest
import xml.etree.ElementTree as ET
import zipfile

REPO = Path(__file__).resolve().parents[2]
parser = argparse.ArgumentParser()
parser.add_argument("--feed", type=Path, default=REPO / "packages")
parser.add_argument("--version")
parser.add_argument("--precision", choices=["single", "double"], default="single")
args, remaining = parser.parse_known_args()
if not args.version:
    # MSBuild owns the rule: CI builds other than tags add a ci suffix.
    args.version = subprocess.run(["dotnet", "msbuild", str(REPO / "twodog.engine/twodog.engine.csproj"),
                                   "-getProperty:TwoDogVersion"], check=True, capture_output=True, text=True).stdout.strip()
FEED = args.feed.resolve()
VERSION = args.version
GODOT = ET.parse(REPO / "Directory.Build.props").findtext(".//GodotVersion")
SUFFIX = ".double" if args.precision == "double" else ""
CORE = "2dog.godotsharp" + SUFFIX
EDITOR = "2dog.godotsharp.editor" + SUFFIX
ENGINE = "2dog.engine" + SUFFIX
# Avalonia's build telemetry collector outlives the build and locks its DLL in the temporary package folder.
ENV = {**os.environ, "AVALONIA_TELEMETRY_OPTOUT": "1"}


def xml(value):
    return str(value).replace("&", "&amp;").replace('"', "&quot;")


class BindingPackages(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.temp = tempfile.TemporaryDirectory(prefix="2dog-bindings-")
        cls.root = Path(cls.temp.name)
        shutil.copyfile(REPO / "global.json", cls.root / "global.json")
        cls.local = cls.root / "feed"
        cls.local.mkdir()
        for pkg in (CORE, EDITOR):
            shutil.copyfile(FEED / f"{pkg}.{VERSION}.nupkg", cls.local / f"{pkg}.{VERSION}.nupkg")
        with zipfile.ZipFile(cls.local / f"{CORE}.{VERSION}.nupkg") as z:
            cls.core_bytes = z.read("lib/net10.0/GodotSharp.dll")
        with zipfile.ZipFile(cls.local / f"{EDITOR}.{VERSION}.nupkg") as z:
            cls.editor_bytes = z.read("lib/net10.0/GodotSharpEditor.dll")
        # A newer binding revision with identical bytes exercises exact version guards independently of hashes.
        with zipfile.ZipFile(cls.local / f"{CORE}.{VERSION}.nupkg") as original:
            with zipfile.ZipFile(cls.local / f"{CORE}.99.0.0-test.nupkg", "w") as newer:
                for entry in original.namelist():
                    data = original.read(entry)
                    if entry.endswith(".nuspec"):
                        data = data.replace(f"<version>{VERSION}</version>".encode(), b"<version>99.0.0-test</version>")
                    newer.writestr(entry, data)
        # The test feed contains stock-named packages without relying on nuget.org's Godot release.
        for name, data in (("GodotSharp", cls.core_bytes), ("GodotSharpEditor", cls.editor_bytes)):
            with zipfile.ZipFile(cls.local / f"{name}.0.0.1-test.nupkg", "w") as z:
                z.writestr(f"{name}.nuspec", f'<package><metadata><id>{name}</id><version>0.0.1-test</version>'
                           '<authors>Test</authors><description>Stock identity fixture</description></metadata></package>')
                z.writestr(f"lib/net10.0/{name}.dll", data)
        (cls.root / "Directory.Build.props").write_text("<Project />")
        (cls.root / "Directory.Build.targets").write_text("<Project />")
        # A private packages folder keeps the local Godot builds and test fixtures out of the user's global cache,
        # and stops same-version fixtures from an earlier run being reused.
        (cls.root / "NuGet.Config").write_text(
            '<configuration><config>'
            f'<add key="globalPackagesFolder" value="{xml(cls.root / "nuget-packages")}"/>'
            '</config><packageSources><clear/>'
            f'<add key="test" value="{xml(cls.local)}"/>'
            f'<add key="packages" value="{xml(FEED)}"/>'
            f'<add key="sdk" value="{xml(REPO / "godot/bin/GodotSharp/Tools/nupkgs")}"/>'
            '<add key="nuget" value="https://api.nuget.org/v3/index.json"/>'
            '</packageSources></configuration>')

    @classmethod
    def tearDownClass(cls):
        try:
            cls.temp.cleanup()
        except PermissionError:
            # Only shut down warm MSBuild nodes if Windows still holds a DLL lock inside the temp feed.
            subprocess.run(["dotnet", "build-server", "shutdown"], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
            cls.temp.cleanup()

    def setUp(self):
        self.dir = self.root / self._testMethodName
        self.dir.mkdir()

    def dotnet(self, *command, error=None):
        result = subprocess.run(["dotnet", *map(str, command), "--nologo"], cwd=self.dir,
                                text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=180,
                                env={**ENV, "AVALONIA_TELEMETRY_OPTOUT": "1"})
        # Preserve diagnostics outside the temporary fixtures on failure.
        if (error is None and result.returncode) or (error and (not result.returncode or error not in result.stdout)):
            self.fail(f"dotnet {' '.join(map(str, command))}\n{result.stdout}")
        return result.stdout

    def project(self, name="Consumer", packages=None, extra="", sdk="Microsoft.NET.Sdk", source=None):
        directory = self.dir / name
        directory.mkdir()
        packages = packages if packages is not None else [(CORE, VERSION)]
        references = "".join(f'<PackageReference Include="{p}" Version="{v}"/>' for p, v in packages)
        csproj = directory / f"{name}.csproj"
        csproj.write_text(f'<Project Sdk="{sdk}"><PropertyGroup><TargetFramework>net10.0</TargetFramework>'
                          '<WarningsAsErrors>IL2125;CS8785;CS0433</WarningsAsErrors>'
                          '</PropertyGroup><ItemGroup>' + references + '</ItemGroup>' + extra + '</Project>')
        (directory / "Code.cs").write_text(source or "public class Api { public Godot.Vector2 Value; }")
        return csproj

    def test_math_struct_precision_matches_package(self):
        expected = "System.Double" if SUFFIX else "System.Single"
        project = self.project(extra="<PropertyGroup><OutputType>Exe</OutputType></PropertyGroup>",
            source='System.Console.Write(typeof(Godot.Vector2).GetField("X").FieldType.FullName);')
        self.dotnet("build", project)
        output = subprocess.run(["dotnet", str(self.dir / "Consumer/bin/Debug/net10.0/Consumer.dll")],
                                capture_output=True, text=True, check=True)
        self.assertEqual(expected, output.stdout)

    def test_neutral_integrations_have_no_precision_dependency(self):
        for name in ("avalonia", "blazor", "xunit", "nunit", "repl"):
            with self.subTest(package=name):
                with zipfile.ZipFile(FEED / f"2dog.{name}.{VERSION}.nupkg") as archive:
                    spec = ET.fromstring(archive.read(next(p for p in archive.namelist() if p.endswith(".nuspec"))))
                    dependencies = [e.attrib["id"] for e in spec.iter() if e.tag.split("}")[-1] == "dependency"]
                    self.assertFalse(any(p.startswith("2dog.") or p.startswith("GodotSharp") for p in dependencies), dependencies)
                    self.assertFalse(any(p.endswith("2dog.precision.props") for p in archive.namelist()))

    def test_same_integration_binaries_run_with_selected_precision(self):
        names = ("avalonia", "blazor", "nunit", "repl")
        expected = "1_000_000_000.125" if SUFFIX else "(double)(float)1_000_000_000.125"
        project = self.project(packages=[(ENGINE, VERSION), *[(f"2dog.{name}", VERSION) for name in names]],
            extra='<PropertyGroup><OutputType>Exe</OutputType><AssemblyName>twodog.tests</AssemblyName>'
                  '<TwoDogAutoImport>false</TwoDogAutoImport><TwoDogExportPack>false</TwoDogExportPack>'
                  '</PropertyGroup><ItemGroup><FrameworkReference Include="Microsoft.AspNetCore.App"/></ItemGroup>',
            source='''using System;
using Avalonia;
using twodog;
using Godot;
using twodog.Repl;
using twodog.Testing.NUnit;
using var session = new GodotSession(new GodotSessionOptions { Project = "precision-probe" });
using var forwarder = new GodotInputForwarder(new GodotControl(), session);
var position = forwarder.ToViewport(new Point(1_000_000_000.125, -20.25));
if ((double)position.X != EXPECTED || (double)position.Y != -20.25) throw new Exception("Lost coordinate precision");
if (!ReplSession.IsComplete("new Vector2(1, 2)")) throw new Exception("REPL did not load");
if (typeof(SignalExpectation<Vector2>).GetProperty("Values") is null) throw new Exception("NUnit did not load");
var component = Activator.CreateInstance(typeof(GodotView));
if (component is null) throw new Exception("Blazor did not load");
Console.WriteLine("Shared integration binaries loaded with " + typeof(Vector2).GetField("X").FieldType);
'''.replace("EXPECTED", expected))
        self.dotnet("build", project, "-c", "Release")
        output = project.parent / "bin/Release/net10.0"
        for name in names:
            with zipfile.ZipFile(FEED / f"2dog.{name}.{VERSION}.nupkg") as archive:
                self.assertEqual(archive.read(f"lib/net10.0/twodog.{name}.dll"),
                                 (output / f"twodog.{name}.dll").read_bytes())
        result = self.dotnet(output / "twodog.tests.dll")
        self.assertIn("System.Double" if SUFFIX else "System.Single", result)

    def test_source_pack_rejects_wrong_precision_label(self):
        api = self.dir / "api/Release"
        api.mkdir(parents=True)
        (api / "GodotSharp.dll").write_bytes(self.core_bytes)
        wrong = "single" if SUFFIX else "double"
        self.dotnet("msbuild", REPO / "twodog.godotsharp/twodog.godotsharp.csproj",
            "-t:TwoDogValidateManagedPrecision", f"-p:TwoDogPrecision={wrong}",
            f"-p:TwoDogGodotSharpApiDir={(self.dir / 'api').as_posix()}/", error="TDG006")

    def test_engine_pack_checks_the_editor_sdk_that_import_will_write(self):
        tools_id = "2dog.tools" + SUFFIX
        with zipfile.ZipFile(FEED / f"{ENGINE}.{VERSION}.nupkg") as package:
            spec = ET.fromstring(package.read(f"{ENGINE}.nuspec"))
            native_version = spec.find(f".//{{*}}dependency[@id='{tools_id}']").get("version").strip("[]")
        with zipfile.ZipFile(FEED / f"{tools_id}.{native_version}.nupkg") as package:
            dll = "GodotTools.Shared.dll"
            (self.dir / dll).write_bytes(package.read("tools/GodotSharp/Tools/" + dll))
        target = ["msbuild", REPO / "twodog.engine/twodog.engine.csproj", "-t:TwoDogCheckEditorSdk",
                  f"-p:TwoDogGodotToolsDir={self.dir.as_posix()}"]
        self.dotnet(*target)
        self.dotnet(*target, "-p:GodotVersion=0.0.1-test", error=f"editor tools target SDK {GODOT}")

    def test_package_payload_and_dependencies(self):
        for pkg, assembly in ((CORE, "GodotSharp"), (EDITOR, "GodotSharpEditor")):
            with zipfile.ZipFile(self.local / f"{pkg}.{VERSION}.nupkg") as z:
                self.assertIn(f"lib/net10.0/{assembly}.dll", z.namelist())
                spec = ET.fromstring(z.read(f"{pkg}.nuspec"))
                deps = {e.attrib["id"]: e.attrib["version"] for e in spec.iter()
                        if e.tag.split("}")[-1] == "dependency"}
                self.assertEqual({} if pkg == CORE else {CORE: f"[{VERSION}]"}, deps)
                self.assertFalse(any("/runtimes/" in n or "libgodot" in n for n in z.namelist()))

    def test_game_library_host_build_and_publish(self):
        library = self.project("Library", extra="<PropertyGroup><IsTrimmable>true</IsTrimmable>"
                               "<VerifyReferenceTrimCompatibility>true</VerifyReferenceTrimCompatibility></PropertyGroup>")
        # Use the actual scaffolded game project, so its first restore and generator setup are exercised.
        game_dir = self.dir / "Game"
        game_dir.mkdir()
        template = (REPO / "templates/twodog/Company.Product1.csproj").read_text(encoding="utf-8-sig")
        template = template.replace("TWODOG_PRECISION_SUFFIX", SUFFIX)
        template = template.replace("GODOT_SDK_VERSION", GODOT).replace("TPLRAWNAME", "Game")
        template = template.replace("$(TwoDogVersion)", VERSION).replace("</Project>",
            '<ItemGroup><ProjectReference Include="../Library/Library.csproj"/></ItemGroup>'
            '<PropertyGroup><WarningsAsErrors>IL2125;CS8785;CS0433</WarningsAsErrors>'
            '<EmitCompilerGeneratedFiles>true</EmitCompilerGeneratedFiles></PropertyGroup></Project>')
        game = game_dir / "Game.csproj"
        game.write_text(template)
        (game_dir / "Example.cs").write_text("public partial class Example : Godot.Node { public Api Value = new(); }")
        host = self.project("Host", packages=[], extra='<PropertyGroup><OutputType>Exe</OutputType></PropertyGroup>'
                            '<ItemGroup><ProjectReference Include="../Game/Game.csproj"/></ItemGroup>',
                            # The game assembly generates TwoDogWebBoot; the template ships no TwoDogWebBoot.cs here.
                            source="System.Console.WriteLine(typeof(Example).Name);"
                                   "System.Console.WriteLine(TwoDogWebBoot.PluginsInitializer() != System.IntPtr.Zero);")
        for config in ("Debug", "Release", "Editor"):
            with self.subTest(config=config):
                output = self.dotnet("build", host, "-c", config)
                self.assertNotIn("IL2125", output)
                assets = (game_dir / ".godot/mono/temp/obj/project.assets.json").read_text()
                self.assertIn(f'"{CORE}/', assets)
                self.assertTrue(list((game_dir / ".godot").rglob("*ScriptPath.generated.cs")))
                publish = self.dir / ("publish-" + config)
                self.dotnet("publish", host, "-c", config, "--no-build", "-o", publish)
                self.assertEqual(self.core_bytes, (publish / "GodotSharp.dll").read_bytes())
                if config in ("Debug", "Editor"):
                    self.assertEqual(self.editor_bytes, (publish / "GodotSharpEditor.dll").read_bytes())
                else:
                    self.assertFalse((publish / "GodotSharpEditor.dll").exists())

    def test_trimmed_publish_accepts_original_binding_inputs(self):
        rid_os = {"Windows": "win", "Linux": "linux", "Darwin": "osx"}[platform.system()]
        rid_arch = "arm64" if platform.machine().lower() in ("arm64", "aarch64") else "x64"
        project = self.project(extra="<PropertyGroup><OutputType>Exe</OutputType></PropertyGroup>",
                               source="System.Console.WriteLine(typeof(Godot.Vector2).Name);")
        publish = self.dir / "trimmed"
        self.dotnet("publish", project, "-c", "Release", "-r", f"{rid_os}-{rid_arch}",
                    "--self-contained", "true", "-p:PublishTrimmed=true", "-o", publish)
        self.assertTrue((publish / "GodotSharp.dll").exists())
        # ILLink is allowed to rewrite the validated binding payload.
        self.assertNotEqual(self.core_bytes, (publish / "GodotSharp.dll").read_bytes())

    def test_sdk_defaults_with_core_only_first_and_second_restore(self):
        project = self.project(sdk=f"Godot.NET.Sdk/{GODOT}",
                               source="public partial class Api : Godot.EditorPlugin { }",
                               extra="<PropertyGroup><IsTrimmable>true</IsTrimmable>"
                               "<VerifyReferenceTrimCompatibility>true</VerifyReferenceTrimCompatibility></PropertyGroup>")
        for iteration in range(2):
            with self.subTest(restore=iteration):
                self.dotnet("build", project, "-c", "Debug")
                publish = self.dir / "published"
                self.dotnet("publish", project, "-c", "Debug", "--no-build", "-o", publish)
                self.assertEqual(self.core_bytes, (publish / "GodotSharp.dll").read_bytes())
                self.assertEqual(self.editor_bytes, (publish / "GodotSharpEditor.dll").read_bytes())

    def test_legacy_game_host_accepts_sdk_dependencies(self):
        game = self.project("Legacy", packages=[], sdk=f"Godot.NET.Sdk/{GODOT}")
        host = self.project("Host", packages=[(ENGINE, VERSION)],
                            extra='<ItemGroup><ProjectReference Include="../Legacy/Legacy.csproj"/></ItemGroup>'
                            '<PropertyGroup><TwoDogAutoImport>false</TwoDogAutoImport>'
                            '<TwoDogExportPack>false</TwoDogExportPack></PropertyGroup>')
        host.write_text(host.read_text().replace("</Project>",
            "<PropertyGroup><OutputType>Exe</OutputType></PropertyGroup></Project>"))
        (host.parent / "Code.cs").write_text("System.Console.WriteLine(new Api().Value.LengthSquared());")
        self.dotnet("build", host, "-c", "Debug")
        publish = self.dir / "published"
        self.dotnet("publish", host, "-c", "Debug", "--no-build", "-o", publish)
        self.assertEqual(self.core_bytes, (publish / "GodotSharp.dll").read_bytes())
        self.assertEqual(self.editor_bytes, (publish / "GodotSharpEditor.dll").read_bytes())

        self.dotnet(publish / "Host.dll")

    def test_godot_editor_exports_use_stock_bindings(self):
        # Godot editor exports publish beside stock templates; 2dog hosts never build ExportDebug/ExportRelease.
        project = self.project(sdk=f"Godot.NET.Sdk/{GODOT}", source="public partial class Api : Godot.Node { }")
        expected = {"Release": CORE, "ExportDebug": "GodotSharp", "ExportRelease": "GodotSharp"}
        for config, package in expected.items():
            with self.subTest(config=config):
                output = self.dotnet("msbuild", project, "-restore", f"-p:Configuration={config}",
                                     "-t:Build;ComputeResolvedFilesToPublishList",
                                     "-getItem:ReferencePath,ResolvedFileToPublish")
                items = json.loads(output[output.index("{"):])["Items"]
                for kind in ("ReferencePath", "ResolvedFileToPublish"):
                    sources = {item.get("NuGetPackageId") for item in items[kind]
                               if item["Filename"] + item["Extension"] == "GodotSharp.dll"}
                    self.assertEqual({package}, sources, kind)

    def test_godot_generator_selection(self):
        def check(project, count, *properties):
            output = self.dotnet("msbuild", project, "-restore", "-t:Build", "-getItem:Analyzer", *properties)
            items = json.loads(output[output.index("{"):])["Items"]["Analyzer"]
            generators = [Path(item["FullPath"]) for item in items if item["Filename"] == "Godot.SourceGenerators"]
            self.assertEqual(count, len(generators), (project, properties, generators))
            for path in generators:
                self.assertIn(CORE, path.parts)

        game = self.project("Game", sdk=f"Godot.NET.Sdk/{GODOT}", source="public partial class Code : Godot.Node { }")
        (game.parent / "project.godot").write_text("")
        check(game, 1)

        settings = ('<PropertyGroup><GodotProjectDir>../Game</GodotProjectDir>'
                    '<TwoDogAutoImport>false</TwoDogAutoImport><TwoDogExportPack>false</TwoDogExportPack></PropertyGroup>')
        host = self.project("Host", packages=[(ENGINE, VERSION)], extra=settings +
                            '<ItemGroup><ProjectReference Include="../Game/Game.csproj"/></ItemGroup>')
        check(host, 0)
        editor = self.project("Editor", packages=[(ENGINE, VERSION), (EDITOR, VERSION)], extra=settings +
                              '<PropertyGroup><TwoDogVariant>editor</TwoDogVariant></PropertyGroup>'
                              '<ItemGroup><ProjectReference Include="../Game/Game.csproj" '
                              'ReferenceOutputAssembly="false"/></ItemGroup>',
                              source="public partial class Shortcuts : Godot.Node { }")
        check(editor, 0)
        enable = "-p:TwoDogEnableGodotSourceGenerators=true"
        check(editor, 1, enable)
        check(editor, 0, enable, "-p:TwoDogRemoveDuplicateGodotAnalyzers=true")

    def test_incompatible_stock_core_package_rejected(self):
        project = self.project(packages=[(CORE, VERSION), ("GodotSharp", "0.0.1-test")])
        self.dotnet("build", project, error="TDG001")

    def test_editor_build_accepts_other_godot_version_but_host_rejects_it(self):
        game = self.project("Game", sdk=f"Godot.NET.Sdk/{GODOT}",
                            extra="<PropertyGroup><PackageVersion_GodotSharp>0.0.1-test</PackageVersion_GodotSharp>"
                                  "</PropertyGroup>", source="public partial class Example : Godot.Node { }")
        (game.parent / "project.godot").write_text("")  # What marks the reference as the game for a host.
        for config in ("Debug", "ExportRelease"):
            with self.subTest(config=config):
                output = self.dotnet("msbuild", game, "-restore", f"-p:Configuration={config}",
                                     "-t:Build;ComputeResolvedFilesToPublishList",
                                     "-getItem:ReferencePath,ResolvedFileToPublish,Analyzer")
                items = json.loads(output[output.index("{"):])["Items"]
                expected = {"GodotSharp", "GodotSharpEditor"} if config == "Debug" else {"GodotSharp"}
                for kind in ("ReferencePath", "ResolvedFileToPublish"):
                    sources = {item.get("NuGetPackageId") for item in items[kind]
                               if item["Filename"] in ("GodotSharp", "GodotSharpEditor")}
                    self.assertEqual(expected, sources, kind)
                generators = [item.get("NuGetPackageId") for item in items["Analyzer"]
                              if item["Filename"] == "Godot.SourceGenerators"]
                self.assertEqual(["Godot.SourceGenerators"], generators)

        host = self.project("Host", packages=[(ENGINE, VERSION)],
                            extra='<ItemGroup><ProjectReference Include="../Game/Game.csproj"/></ItemGroup>')
        solution = self.dir / "Game.slnx"
        solution.write_text('<Solution><Project Path="Game/Game.csproj"/><Project Path="Host/Host.csproj"/></Solution>')
        self.dotnet("build", solution, error="TDG001")

        # Even when the host cannot see the game's private packages, its project reference must enforce the guard.
        game.write_text(game.read_text().replace("</Project>", "<ItemDefinitionGroup><PackageReference>"
                        "<PrivateAssets>all</PrivateAssets></PackageReference></ItemDefinitionGroup></Project>"))
        output = self.dotnet("build", host, error="TDG001")
        self.assertIn(f"[{game}]", output)

    def test_host_builds_each_referenced_library_once(self):
        # The host's flag changes a project's identity for MSBuild. Reaching a library both with and without it
        # builds that library twice in parallel, and the two builds collide on its output files.
        compiled = ('<Target Name="Say" BeforeTargets="CoreCompile"><Message Importance="high" Text="LIB_COMPILED"/>'
                    '</Target>')
        library = '<ItemGroup><ProjectReference Include="../Lib/Lib.csproj"/></ItemGroup>'
        self.project("Lib", packages=[], extra=compiled, source="public class LibApi { }")
        self.project("Mid", packages=[], extra=library, source="public class MidApi { }")
        game = self.project("Game", sdk=f"Godot.NET.Sdk/{GODOT}", extra=library,
                            source="public partial class Example : Godot.Node { }")
        # A game on the plain .NET SDK receives the flag as well and must not pass it on either.
        plain = self.project("Plain", extra=library)
        for project in (game, plain):
            (project.parent / "project.godot").write_text("")
        host = self.project("Host", packages=[(ENGINE, VERSION)], source="public class HostApi { }",
                            extra='<ItemGroup><ProjectReference Include="../Game/Game.csproj"/>'
                                  '<ProjectReference Include="../Plain/Plain.csproj"/>'
                                  '<ProjectReference Include="../Mid/Mid.csproj"/></ItemGroup>')
        output = self.dotnet("build", host)
        self.assertEqual(1, output.count("LIB_COMPILED"), output)

    def test_incompatible_stock_editor_package_rejected(self):
        project = self.project(packages=[(CORE, VERSION), ("GodotSharpEditor", "0.0.1-test")])
        self.dotnet("build", project, error="TDG001")

    def inject(self, assembly, phase):
        bad_dir = self.dir / "stale"
        bad_dir.mkdir()
        original = self.core_bytes if assembly == "GodotSharp" else self.editor_bytes
        bad = bad_dir / (assembly + ".dll")
        # Same loadable PE and assembly version, different contents.
        bad.write_bytes(original + b"stale-copy")
        item = "ReferencePath" if phase == "Compile" else "ResolvedFileToPublish"
        return (f'<Target Name="InjectStaleBinding" BeforeTargets="TwoDogValidate{phase}Bindings">'
                f'<ItemGroup><{item} Include="{xml(bad)}" /></ItemGroup></Target>')

    def test_stale_compile_core_rejected(self):
        project = self.project(extra=self.inject("GodotSharp", "Compile"))
        self.dotnet("build", project, error="TDG003")

    def test_stale_compile_editor_rejected(self):
        project = self.project(packages=[(EDITOR, VERSION)], extra=self.inject("GodotSharpEditor", "Compile"))
        self.dotnet("build", project, error="TDG003")

    def test_stale_editor_without_explicit_editor_package_rejected(self):
        project = self.project(extra=self.inject("GodotSharpEditor", "Compile"))
        self.dotnet("build", project, error="TDG003")

    def test_stale_publish_binding_rejected_without_build(self):
        project = self.project()
        self.dotnet("build", project, "-c", "Release")
        project.write_text(project.read_text().replace("</Project>", self.inject("GodotSharp", "Publish") + "</Project>"))
        self.dotnet("publish", project, "-c", "Release", "--no-build", error="TDG003")

    def test_editor_core_version_mismatch_rejected(self):
        project = self.project(packages=[(CORE, "99.0.0-test"), (EDITOR, VERSION)])
        self.dotnet("build", project, error="TDG004")

    def test_engine_package_build_publish_and_version_guard(self):
        self.assertTrue((FEED / f"{ENGINE}.{VERSION}.nupkg").exists(), "Pack 2dog.engine before running these tests")
        project = self.project(packages=[(ENGINE, VERSION), (EDITOR, VERSION)],
                               extra="<PropertyGroup><TwoDogAutoImport>false</TwoDogAutoImport>"
                               "<TwoDogExportPack>false</TwoDogExportPack></PropertyGroup>")
        self.dotnet("build", project, "-c", "Release")
        publish = self.dir / "published"
        self.dotnet("publish", project, "-c", "Release", "--no-build", "-o", publish)
        self.assertEqual(self.core_bytes, (publish / "GodotSharp.dll").read_bytes())
        self.assertEqual(self.editor_bytes, (publish / "GodotSharpEditor.dll").read_bytes())
        project.write_text(project.read_text().replace("</Project>",
            f'<ItemGroup><PackageReference Include="{CORE}" Version="99.0.0-test"/></ItemGroup></Project>'))
        # Remove the editor dependency so this failure must come from the engine's version guard.
        project.write_text(project.read_text().replace(f'<PackageReference Include="{EDITOR}" Version="{VERSION}"/>', ""))
        self.dotnet("build", project, "-c", "Release", error="TDG004")

    def test_equal_copy_allowed(self):
        copy = self.dir / "copy"
        copy.mkdir()
        (copy / "GodotSharp.dll").write_bytes(self.core_bytes)
        extra = ('<Target Name="UseCopiedBinding" BeforeTargets="TwoDogValidateCompileBindings">'
                 f'<ItemGroup><ReferencePath Include="{xml(copy / "GodotSharp.dll")}"/></ItemGroup></Target>')
        project = self.project(extra=extra)
        self.dotnet("build", project)


if __name__ == "__main__":
    unittest.main(argv=[__file__, *remaining], verbosity=2)
