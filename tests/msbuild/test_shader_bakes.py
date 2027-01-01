"""The bake list is an incremental export input, including an explicit opt-out."""
import subprocess
import tempfile
import unittest
from pathlib import Path
from xml.sax.saxutils import escape

TARGETS = Path(__file__).resolve().parents[2] / "twodog.engine/build/2dog.engine.targets"


class ShaderBakeTests(unittest.TestCase):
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
