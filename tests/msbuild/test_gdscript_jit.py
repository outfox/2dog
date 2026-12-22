"""Check that legacy JIT settings cannot opt hosts into a removed runtime."""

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

    def metadata_values(self, project):
        result = subprocess.run(
            ["dotnet", "msbuild", str(project), "-nologo", "-getItem:AssemblyAttribute"],
            cwd=ROOT, capture_output=True, text=True, timeout=60, check=True,
        )
        output = json.loads(result.stdout)
        return [
            item["_Parameter2"]
            for item in output["Items"]["AssemblyAttribute"]
            if item.get("_Parameter1") == "TwoDogGDScriptJIT"
        ]

    def test_retired_property_does_not_change_runtime_arguments(self):
        project = self.write_project("<TwoDogGDScriptJIT>true</TwoDogGDScriptJIT>")
        self.assertEqual([], self.metadata_values(project))

    def test_no_local_scons_overrides(self):
        self.assertFalse((ROOT / "godot/custom.py").exists(), "godot/custom.py must not be committed")


if __name__ == "__main__":
    unittest.main()
