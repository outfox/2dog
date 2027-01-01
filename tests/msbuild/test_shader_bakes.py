"""The bake list is an incremental export input, including an explicit opt-out."""
import os
import subprocess
import tempfile
import unittest
from pathlib import Path
from xml.sax.saxutils import escape

TARGETS = Path(__file__).resolve().parents[2] / "twodog.engine/build/2dog.engine.targets"


class ShaderBakeTests(unittest.TestCase):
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
    <RuntimeIdentifier>win-x64</RuntimeIdentifier><IntermediateOutputPath>obj/</IntermediateOutputPath>
    <TwoDogBakeShaders>forward_plus:vulkan+webgpu+metal;mobile:vulkan</TwoDogBakeShaders>
  </PropertyGroup>
  <Import Project="{escape(TARGETS.as_posix())}"/>
  <Target Name="ResolveReferences"/>
  <Target Name="Publish" DependsOnTargets="TwoDogImportGodotProject"/>
</Project>""")
            pack = game / "shipping/game.pck"
            log = root / "calls.txt"

            def publish(failure="", *options):
                (game / ".git/checkpoint.index").touch()
                return subprocess.run(["dotnet", "msbuild", "host.proj", "-t:Publish", "-nologo", *options], cwd=root,
                                      capture_output=True, text=True, timeout=60, env=dict(os.environ, BAKE_FAILURE=failure))

            result = publish()
            self.assertEqual(0, result.returncode, result.stdout + result.stderr)
            self.assertFalse((game / ".git/checkpoint.index").exists())
            expected = ["forward_plus:vulkan", "forward_plus:webgpu", "mobile:vulkan", "pack"]
            self.assertEqual(expected, log.read_text().splitlines())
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
            for mode, error in [("drop", "Final pack"), ("skip", "Required shader bake"),
                                ("wrong", "No forward_plus-webgpu"), ("fail", "Shader bake"),
                                ("compile", "Shader bake forward_plus-vulkan failed")]:
                (game / f"{mode}.glsl").touch()
                result = publish(mode)
                self.assertNotEqual(0, result.returncode, mode)
                self.assertIn(error, result.stdout + result.stderr)
                self.assertFalse(pack.exists())
                self.assertFalse(list(pack.parent.glob(".2dog-*.pck")))
            self.assertEqual(0, publish().returncode)
            self.assertEqual(original, pack.read_bytes())
            result = publish("", "-p:TwoDogBakeShaders=mobile:metal")
            self.assertNotEqual(0, result.returncode)
            self.assertIn("No requested shader driver applies", result.stdout + result.stderr)
            self.assertFalse(pack.exists())
            result = publish("", "-p:TwoDogImportHelperPath=missing.dll")
            self.assertNotEqual(0, result.returncode)
            self.assertIn("requires the 2dog import helper", result.stdout + result.stderr)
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
