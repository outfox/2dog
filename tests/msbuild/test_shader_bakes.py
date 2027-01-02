"""The bake list is an incremental export input, including an explicit opt-out."""
import os
import shutil
import subprocess
import sys
import tempfile
import unittest
import zipfile
from pathlib import Path
from xml.sax.saxutils import escape

TARGETS = Path(__file__).resolve().parents[2] / "twodog.engine/build/2dog.engine.targets"


class ShaderBakeTests(unittest.TestCase):
    @unittest.skipUnless(os.environ.get("TWODOG_TEST_BAKE_EDITOR"), "requires a rendering-capable editor")
    def test_pinned_editor_cache_paths(self):
        listing = self.export_with_editor("vulkan", "forward_plus;mobile:webgpu")
        self.assertRegex(listing, r"\.godot/shader_cache/SceneForwardClusteredShaderRD/\S+\.vulkan\.cache")
        self.assertRegex(listing, r"\.godot/shader_cache/SceneForwardMobileShaderRD/\S+\.webgpu\.cache")

    @unittest.skipUnless(os.name == "nt" and os.environ.get("TWODOG_TEST_BAKE_EDITOR")
                         and not os.environ.get("TWODOG_TEST_VULKAN_LOADER"), "requires Windows with D3D12 hardware")
    def test_pinned_editor_renderer_only_uses_windows_project_device(self):
        listing = self.export_with_editor("d3d12", "forward_plus")
        self.assertRegex(listing, r"\.godot/shader_cache/SceneForwardClusteredShaderRD/\S+\.d3d12\.cache")

    def editor_project(self, game, driver):
        repo = TARGETS.parents[2]
        helper = Path(os.environ["TWODOG_TEST_BAKE_HELPER"]).resolve() if os.environ.get("TWODOG_TEST_BAKE_HELPER") \
            else repo / "twodog.import/bin/Release/net10.0/2dog.import.dll"
        editor = Path(os.environ["TWODOG_TEST_BAKE_EDITOR"]).resolve()
        sharp = repo / "godot/bin/GodotSharp"
        (game / "project.godot").write_text(
            f'config_version=5\n[rendering]\nrendering_device/driver.windows="{driver}"\n')
        (game / "main.tscn").write_text('[gd_scene format=3]\n[node name="Main" type="Node3D"]\n')
        (game / "export_presets.cfg").write_text(
            '[preset.0]\nname="Windows Desktop"\nplatform="Windows Desktop"\n'
            'export_filter="all_resources"\ninclude_filter=""\nexclude_filter=""\n'
            '[preset.0.options]\nshader_baker/enabled=true\n')
        return ["dotnet", helper, "--libgodot", editor, "--api-dir", sharp / "Api/Debug",
                "--tools-dir", sharp / "Tools", "--export-pack", "Windows Desktop"]

    def export_with_editor(self, driver, selection):
        with tempfile.TemporaryDirectory() as scratch:
            game = Path(scratch)
            command = self.editor_project(game, driver)
            pack = game / "out/game.pck"
            result = subprocess.run(
                [*command, "--output", pack, "--bake-shaders", selection, game],
                capture_output=True, text=True, timeout=180)
            self.assertEqual(0, result.returncode, result.stdout + result.stderr)
            return subprocess.check_output([*command[:2], "--list-pack", pack], text=True, timeout=30)

    @unittest.skipUnless(os.environ.get("TWODOG_TEST_BAKE_EDITOR"), "requires a rendering-capable editor")
    def test_pinned_editor_reports_only_shader_errors_and_replaces_markers(self):
        with tempfile.TemporaryDirectory() as scratch:
            game = Path(scratch)
            command = self.editor_project(game, "vulkan")
            plugin = game / "addons/probe"
            plugin.mkdir(parents=True)
            shutil.copyfile(Path(__file__).with_name("BakeProbe.gd"), plugin / "plugin.gd")
            (plugin / "plugin.cfg").write_text(
                '[plugin]\nname="Probe"\nauthor="2dog"\nversion="1"\ndescription="Bake probe"\nscript="plugin.gd"\n')
            with (game / "project.godot").open("a") as project:
                project.write('[editor_plugins]\nenabled=PackedStringArray("res://addons/probe/plugin.cfg")\n')

            archive = game / ".out/bake.zip"
            archive.parent.mkdir()
            archive.with_suffix(".zip.baked").write_text("stale")
            archive.with_suffix(".zip.skip").write_text("stale")
            for bad_shader, marker, expected in [("1", "failed", "invalid_probe_value"), ("0", "baked", "vulkan")]:
                result = subprocess.run(
                    [*command, "--output", archive, "--rendering-method", "mobile", "--rendering-driver", "vulkan", game],
                    env=dict(os.environ, TWODOG_SHADER_BAKE_DIR=str(archive.parent), TWODOG_SHADER_BAKE_METHOD="mobile",
                             TWODOG_SHADER_BAKE_DRIVER="vulkan", TWODOG_TEST_BAD_SHADER=bad_shader),
                    capture_output=True, text=True, timeout=120)
                self.assertEqual(0, result.returncode, result.stdout + result.stderr)
                self.assertIn("Unrelated exporter error", result.stdout + result.stderr)
                with zipfile.ZipFile(archive) as caches:
                    self.assertTrue(any(name.endswith(".vulkan.cache") for name in caches.namelist()))
                current = archive.with_suffix(f".zip.{marker}")
                self.assertEqual([current], list(archive.parent.glob("bake.zip.*")))
                self.assertIn(expected, current.read_text())

    def test_only_a_verified_multi_driver_pack_is_published(self):
        with tempfile.TemporaryDirectory() as scratch:
            root = Path(scratch)
            game = root / "game"
            (game / ".git").mkdir(parents=True)
            (game / "project.godot").write_text("config_version=5\n")
            (game / "export_presets.cfg").write_text('[preset.0]\nname="Windows Desktop"\nplatform="Windows Desktop"\n')
            # Run the actual helper and worker processes. Only the external editor is synthetic.
            for name in ("helper", "editor"):
                folder = root / name
                folder.mkdir()
                source = TARGETS.parents[2] / "twodog.import/*.cs" if name == "helper" else Path(__file__).with_name("BakeEditor.cs")
                (folder / f"{name}.csproj").write_text(f"""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><AllowUnsafeBlocks>true</AllowUnsafeBlocks>
    <RollForward>LatestMajor</RollForward>
  </PropertyGroup>
  <ItemGroup><Compile Include="{escape(source.as_posix())}"/></ItemGroup>
</Project>""")
                result = subprocess.run(["dotnet", "build", "-nologo"], cwd=folder, capture_output=True, text=True, timeout=90)
                self.assertEqual(0, result.returncode, result.stdout + result.stderr)
            editor = root / "editor/bin/Debug/net10.0" / ("editor.exe" if os.name == "nt" else "editor")
            helper = root / "helper/bin/Debug/net10.0/helper.dll"
            (root / "host.proj").write_text(f"""<Project>
  <PropertyGroup>
    <GodotProjectDir>game</GodotProjectDir><GodotEditor>{escape(editor.as_posix())}</GodotEditor>
    <TwoDogImportHelperPath>{escape(helper.as_posix())}</TwoDogImportHelperPath>
    <PublishDir>game/shipping/</PublishDir><TargetName>game</TargetName>
    <RuntimeIdentifier>win-x64</RuntimeIdentifier><Configuration Condition="'$(Configuration)' == ''">Release</Configuration>
    <IntermediateOutputPath>obj/$(Configuration)/</IntermediateOutputPath>
    <TwoDogBakeShaders>forward_plus:vulkan+webgpu+metal;mobile:vulkan</TwoDogBakeShaders>
  </PropertyGroup>
  <Import Project="{escape(TARGETS.as_posix())}"/>
  <Target Name="ResolveReferences"/>
  <Target Name="Publish" DependsOnTargets="TwoDogImportGodotProject"/>
</Project>""")
            pack = game / "shipping/game.pck"
            log = root / "calls.txt"

            def publish(failure="", *options, preset="Windows Desktop"):
                (game / ".git/checkpoint.index").touch()
                return subprocess.run(["dotnet", "msbuild", "host.proj", "-t:Publish", "-nologo", *options], cwd=root,
                                      capture_output=True, text=True, timeout=60,
                                      env=dict(os.environ, BAKE_FAILURE=failure, EXPECTED_PRESET=preset))

            result = publish()
            self.assertEqual(0, result.returncode, result.stdout + result.stderr)
            self.assertFalse((game / ".git/checkpoint.index").exists())
            expected = ["forward_plus:vulkan", "forward_plus:webgpu", "mobile:vulkan", "pack"]
            self.assertEqual(expected, log.read_text().splitlines())
            devices = root / "devices.txt"
            host = "metal" if sys.platform == "darwin" else "vulkan"
            self.assertEqual([f"{bake}:{host}" for bake in expected[:-1]], devices.read_text().splitlines())
            original = pack.read_bytes()
            self.assertIn(b"scene.vulkan.cache", original)
            self.assertIn(b"scene.webgpu.cache", original)
            self.assertEqual(0, publish().returncode)
            self.assertEqual(expected, log.read_text().splitlines())
            self.assertEqual(original, pack.read_bytes())
            imports = root / "imports.txt"
            self.assertEqual(1, len(imports.read_text().splitlines()))
            (game / "script.gd.uid").write_text("new uid")
            self.assertEqual(0, publish().returncode)
            self.assertEqual(1, len(imports.read_text().splitlines()))
            self.assertEqual(expected * 2, log.read_text().splitlines())
            for count, action in enumerate(("edit", "add", "delete"), start=2):
                if action == "edit":
                    (game / "texture.png.import").write_text("new settings")
                elif action == "add":
                    (game / "raw.asset").touch()
                    os.utime(game / "raw.asset", (1, 1))
                else:
                    (game / "raw.asset").unlink()
                self.assertEqual(0, publish().returncode)
                self.assertEqual(count, len(imports.read_text().splitlines()))
                self.assertEqual(expected * (count + 1), log.read_text().splitlines())
            for mode, error in [("drop", "Final pack"), ("drop-archive", "Final pack"), ("skip", "Required shader bake"),
                                ("wrong", "No forward_plus-webgpu"), ("fail", "Shader bake"),
                                ("compile", "compiler failure 42"), ("unconfirmed", "did not report completion")]:
                (game / f"{mode}.glsl").touch()
                result = publish(mode)
                self.assertNotEqual(0, result.returncode, mode)
                self.assertIn(error, result.stdout + result.stderr)
                self.assertFalse(pack.exists())
                self.assertFalse(list((root / "obj/Release/twodog-pack").glob("*.pck")))
            self.assertEqual(0, publish().returncode)
            self.assertEqual(original, pack.read_bytes())
            sidecar = pack.parent / "plugins/game.dll"
            before = log.read_text().splitlines()
            result = publish("", "-p:Configuration=Debug", "-p:TwoDogBakeShaders=none")
            self.assertEqual(0, result.returncode, result.stdout + result.stderr)
            self.assertNotIn(b".cache", pack.read_bytes())
            self.assertEqual("debug", sidecar.read_text())
            self.assertEqual(0, publish().returncode)
            self.assertEqual(original, pack.read_bytes())
            self.assertEqual("baked", sidecar.read_text())
            self.assertEqual(before + ["pack"], log.read_text().splitlines())

            with (game / "export_presets.cfg").open("a") as presets:
                presets.write('[preset.1]\nname="Shipping \\"HD\\" (A\\\\B)"\nplatform="Windows Desktop"\n')
            result = publish("", r"-p:TwoDogDesktopExportPreset=Shipping %22HD%22 (A\B)", preset=r'Shipping "HD" (A\B)')
            self.assertEqual(0, result.returncode, result.stdout + result.stderr)
            self.assertEqual(original, pack.read_bytes())
            result = publish("", "-p:TwoDogBakeShaders=mobile:metal")
            self.assertNotEqual(0, result.returncode)
            self.assertIn("No requested shader driver applies", result.stdout + result.stderr)
            self.assertFalse(pack.exists())
            result = publish("", "-p:TwoDogImportHelperPath=missing.dll")
            self.assertNotEqual(0, result.returncode)
            self.assertIn("requires the 2dog import helper", result.stdout + result.stderr)
            self.assertFalse(pack.exists())

            # Call the helper directly. MSBuild's OnError would otherwise mask stale outputs.
            def bake(selection, failure="", preset_driver="vulkan", preset="Windows Desktop"):
                return subprocess.run(
                    ["dotnet", str(helper), "--editor", str(editor), "--export-pack", preset,
                     "--output", str(pack), "--bake-shaders", selection, str(game)],
                    cwd=root, capture_output=True, text=True, timeout=60,
                    env=dict(os.environ, BAKE_FAILURE=failure, PRESET_DRIVER=preset_driver))

            for mode in ("compile", "merge", "drop"):
                pack.write_bytes(original)
                result = bake("forward_plus:webgpu", mode)
                self.assertNotEqual(0, result.returncode, mode)
                self.assertFalse(pack.exists(), mode)
            result = bake("mobile", "noise", "webgpu")
            self.assertEqual(0, result.returncode, result.stdout + result.stderr)
            self.assertIn(b"scene.webgpu.cache", pack.read_bytes())
            result = bake("mobile", "wrong", "webgpu")
            self.assertNotEqual(0, result.returncode)
            self.assertFalse(pack.exists())
            with (game / "export_presets.cfg").open("a") as presets:
                presets.write('[preset.2]\nname="Apple"\nplatform="macOS"\n')
            for preset, driver, supported, host_name in [
                ("Windows Desktop", "d3d12", os.name == "nt", "Windows"),
                ("Apple", "metal", sys.platform == "darwin", "macOS"),
            ]:
                with self.subTest(driver=driver):
                    explicit = f"forward_plus:{driver}"
                    if supported:
                        device = "project" if driver == "d3d12" else "metal"
                        for selection, expected in [("forward_plus", f"preset:{device}"), (explicit, f"{driver}:{driver}")]:
                            result = bake(selection, preset_driver=driver, preset=preset)
                            self.assertEqual(0, result.returncode, result.stdout + result.stderr)
                            self.assertEqual(f"forward_plus:{expected}", devices.read_text().splitlines()[-1])
                            self.assertIn(f"scene.{driver}.cache".encode(), pack.read_bytes())
                    else:
                        result = bake(explicit, preset=preset)
                        self.assertNotEqual(0, result.returncode)
                        self.assertIn(f"requires a {host_name} build host", result.stderr)
                        self.assertFalse(pack.exists())

                    # The editor reports the expected driver but writes a Vulkan-only archive.
                    result = bake(explicit if supported else "forward_plus", "wrong", driver, preset)
                    self.assertNotEqual(0, result.returncode)
                    self.assertIn("shader caches in the export", result.stderr)
                    self.assertNotEqual("pack", log.read_text().splitlines()[-1])
                    self.assertFalse(pack.exists())

    def test_bake_list_is_validated_and_tracked(self):
        with tempfile.TemporaryDirectory() as scratch:
            project = Path(scratch, "host.proj")
            project.write_text(f"""<Project>
  <PropertyGroup>
    <TwoDogGodotProjectFullPath>$(MSBuildProjectDirectory)</TwoDogGodotProjectFullPath>
    <TwoDogImportHelperPath>$(MSBuildProjectFullPath)</TwoDogImportHelperPath>
    <IntermediateOutputPath>obj/</IntermediateOutputPath>
    <TwoDogBakeShaders>forward_plus;mobile</TwoDogBakeShaders>
  </PropertyGroup>
  <Import Project="{escape(TARGETS.as_posix())}"/>
  <Target Name="ResolveReferences"/>
</Project>""", encoding="utf-8")
            command = ["dotnet", "msbuild", str(project), "-nologo", "-t:TwoDogPrepareExport"]
            stamp = Path(scratch, "obj/twodog-export-inputs.list")
            for value, expected in [(None, "forward_plus,mobile"), ("mobile", "mobile"), ("none", "none"),
                                    ("forward_plus:vulkan+d3d12%3Bmobile:metal+webgpu", "forward_plus:vulkan+d3d12,mobile:metal+webgpu"),
                                    ("forward_plus:vulkan%3Bmobile:metal", "forward_plus:vulkan,mobile:metal")]:
                args = command if value is None else [*command, f"-p:TwoDogBakeShaders={value}"]
                result = subprocess.run([*args, "-getProperty:_TwoDogShaderBakeArg"], cwd=scratch, capture_output=True, text=True)
                self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
                self.assertEqual(result.stdout.strip(), f'--bake-shaders "{expected}"')
                self.assertIn(f"shaders={expected}", stamp.read_text(encoding="utf-8"))
            for invalid in ("vulkan", "mobile:dx11", "forward_plus:vulkan+", "gl_compatibility:metal", "none:metal"):
                result = subprocess.run([*command, f"-p:TwoDogBakeShaders={invalid}"], cwd=scratch, capture_output=True, text=True)
                self.assertNotEqual(result.returncode, 0, invalid)
                self.assertIn("TwoDogBakeShaders accepts", result.stdout)


if __name__ == "__main__":
    unittest.main()
