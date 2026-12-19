"""Check TwoDogGDScriptJIT MSBuild property validation and metadata emission."""

import json
from pathlib import Path
import subprocess
import tempfile
import unittest
from xml.sax.saxutils import escape


ROOT = Path(__file__).resolve().parents[2]
ENGINE_TARGETS = ROOT / "twodog.engine/build/2dog.engine.targets"


class GdScriptJitPropertyTests(unittest.TestCase):
    def setUp(self):
        scratch_root = ROOT / "temp"
        scratch_root.mkdir(exist_ok=True)
        scratch = tempfile.TemporaryDirectory(prefix="msbuild-jit-", dir=scratch_root)
        self.scratch = Path(scratch.name).resolve()
        self.addCleanup(scratch.cleanup)

    def write_project(self, properties=""):
        project = self.scratch / "consumer.csproj"
        targets = escape(ENGINE_TARGETS.as_posix())
        project.write_text(f'''<Project>
  <Import Project="Sdk.props" Sdk="Microsoft.NET.Sdk"/>
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <ImportDirectoryBuildProps>false</ImportDirectoryBuildProps>
    <ImportDirectoryBuildTargets>false</ImportDirectoryBuildTargets>
    {properties}
  </PropertyGroup>
  <Import Project="Sdk.targets" Sdk="Microsoft.NET.Sdk"/>
  <Import Project="{targets}"/>
</Project>''', encoding="utf-8")
        return project

    def run_msbuild(self, project, *arguments, success=True):
        result = subprocess.run(
            ["dotnet", "msbuild", str(project), "-nologo", *arguments],
            cwd=ROOT, capture_output=True, text=True, timeout=60,
        )
        if success:
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            return result.stdout
        self.assertNotEqual(result.returncode, 0, result.stdout + result.stderr)
        return result.stdout + result.stderr

    def metadata_values(self, project, *arguments):
        output = json.loads(self.run_msbuild(project, "-getItem:AssemblyAttribute", *arguments))
        return [
            item["_Parameter2"]
            for item in output["Items"]["AssemblyAttribute"]
            if item.get("_Parameter1") == "TwoDogGDScriptJIT"
        ]

    def test_unset_property_emits_no_metadata_and_validates(self):
        project = self.write_project()
        self.assertEqual([], self.metadata_values(project))
        self.run_msbuild(project, "-t:TwoDogValidateGDScriptJIT")

    def test_boolean_values_emit_metadata_and_validate(self):
        for value in ("true", "True", "false", "False"):
            with self.subTest(value=value):
                project = self.write_project(f"<TwoDogGDScriptJIT>{value}</TwoDogGDScriptJIT>")
                self.assertEqual([value], self.metadata_values(project))
                self.run_msbuild(project, "-t:TwoDogValidateGDScriptJIT")

    def test_command_line_property_overrides_project_file(self):
        project = self.write_project("<TwoDogGDScriptJIT>true</TwoDogGDScriptJIT>")
        self.assertEqual(["false"], self.metadata_values(project, "-p:TwoDogGDScriptJIT=false"))

    def test_invalid_value_fails_validation(self):
        project = self.write_project("<TwoDogGDScriptJIT>maybe</TwoDogGDScriptJIT>")
        output = self.run_msbuild(project, "-t:TwoDogValidateGDScriptJIT", success=False)
        self.assertIn("invalid TwoDogGDScriptJIT 'maybe'", output)


class GodotJitBuildDefaultsTests(unittest.TestCase):
    def test_scons_option_defaults_to_desktop_platforms_only(self):
        config_path = ROOT / "godot/modules/gdscript/config.py"
        if not config_path.is_file():
            self.skipTest("godot submodule not checked out")
        self.assertFalse((ROOT / "godot/custom.py").exists(), "godot/custom.py must not be committed")

        import importlib.util

        spec = importlib.util.spec_from_file_location("gdscript_config", config_path)
        module = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(module)

        for platform in ("windows", "linuxbsd", "macos"):
            with self.subTest(platform=platform):
                opts = {opt[0]: opt[2] for opt in module.get_opts(platform)}
                self.assertTrue(opts["gdscript_mir_jit"])

        for platform in ("android", "ios", "visionos", "web"):
            with self.subTest(platform=platform):
                opts = {opt[0]: opt[2] for opt in module.get_opts(platform)}
                self.assertFalse(opts["gdscript_mir_jit"])


if __name__ == "__main__":
    unittest.main()
