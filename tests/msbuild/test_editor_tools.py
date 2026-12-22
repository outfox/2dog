"""Exercise editor tooling deployment without restoring packages or loading Godot."""

from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest
from xml.sax.saxutils import escape


ROOT = Path(__file__).resolve().parents[2]


class EditorToolsTests(unittest.TestCase):
    def setUp(self):
        scratch_root = ROOT / "temp"
        scratch_root.mkdir(exist_ok=True)
        scratch = tempfile.TemporaryDirectory(prefix="editor tools-", dir=scratch_root)
        self.scratch = Path(scratch.name).resolve()
        self.addCleanup(scratch.cleanup)
        package = self.scratch / "package"
        self.tools = package / "tools/GodotSharp/Tools"
        self.payload = {
            "GodotTools.dll": b"editor tooling",
            "GodotTools.deps.json": b"{}",
            "GodotTools.runtimeconfig.json": b"{}",
            "GodotTools.ProjectEditor.dll": b"tool dependency",
            "fr/GodotTools.resources.dll": b"localized resources",
        }
        for name, contents in {
            **self.payload,
            "GodotTools.pdb": b"debug symbols",
            "nupkgs/Godot.NET.Sdk.nupkg": b"build-time package feed",
        }.items():
            path = self.tools / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(contents)
        self.tools_targets = package / "build/2dog.tools.targets"
        self.tools_targets.parent.mkdir()
        shutil.copyfile(ROOT / "platforms/twodog.tools/build/2dog.tools.targets", self.tools_targets)
        # Match the package layout so a local godot/bin cannot satisfy a missing-tools test.
        self.engine_targets = self.scratch / "engine/build/2dog.engine.targets"
        self.engine_targets.parent.mkdir(parents=True)
        shutil.copyfile(ROOT / "twodog.engine/build/2dog.engine.targets", self.engine_targets)
        self.output = self.scratch / "build"
        self.publish = self.scratch / "publish"

    def run_target(self, target, configuration="Editor", *properties):
        engine = escape(self.engine_targets.as_posix())
        project = self.scratch / "consumer.proj"
        project.write_text(f'''<Project>
  <PropertyGroup>
    <!-- This fixture tests tools deployment, independently of built GodotPlugins in the checkout. -->
    <TwoDogSkipGodotApiCopy>true</TwoDogSkipGodotApiCopy>
    <OutputPath>{escape(self.output.as_posix())}/</OutputPath>
    <PublishDir>{escape(self.publish.as_posix())}/</PublishDir>
  </PropertyGroup>
  <Import Project="{engine}"/>
  <Import Project="{escape(self.tools_targets.as_posix())}"/>
  <Target Name="Build"/>
  <Target Name="Publish"/>
</Project>''', encoding="utf-8")
        result = subprocess.run(
            ["dotnet", "msbuild", str(project), "-nologo", f"-t:{target}",
             f"-p:Configuration={configuration}", *properties],
            cwd=ROOT, capture_output=True, text=True, timeout=60,
        )
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)

    def test_build_rechecks_restored_tools_when_evaluation_missed_them(self):
        package = self.tools_targets.parents[1]
        checkout = self.scratch / "local bin"
        local = checkout / "GodotSharp/Tools/GodotTools.dll"
        local.parent.mkdir(parents=True)
        local.write_bytes(b"checkout")
        # A global empty property models a cached project evaluation without the tools path.
        self.run_target("Build;Publish", "Editor", "-p:TwoDogGodotToolsDir=",
                        f"-p:Pkg2dog_tools={package}", f"-p:TwoDogGodotBinDir={checkout}")
        for folder in (self.output, self.publish):
            for name, contents in self.payload.items():
                self.assertEqual((folder / "GodotSharp/Tools" / name).read_bytes(), contents)

    def test_repack_can_use_checkout_when_package_is_temporarily_absent(self):
        self.run_target("Build", "Editor", "-p:TwoDogGodotToolsDir=",
                        f"-p:Pkg2dog_tools={self.scratch / 'absent'}",
                        f"-p:TwoDogGodotBinDir={self.tools.parents[1]}")
        self.assertEqual((self.output / "GodotSharp/Tools/GodotTools.dll").read_bytes(), b"editor tooling")

    def test_double_build_never_uses_single_precision_tools(self):
        package = self.tools_targets.parents[1]
        args = ["-p:TwoDogGodotToolsDir=", "-p:TwoDogPackageSuffix=.double"]
        self.run_target("Build", "Editor", *args, f"-p:Pkg2dog_tools={package}")
        self.assertFalse(self.output.exists())
        self.run_target("Build", "Editor", *args, f"-p:Pkg2dog_tools_double={package}")
        self.assertTrue((self.output / "GodotSharp/Tools/GodotTools.dll").exists())

    def test_runtime_variants_do_not_copy_tools(self):
        for configuration in ("Debug", "Release"):
            with self.subTest(configuration=configuration):
                self.run_target("Build;Publish", configuration)
                self.assertFalse(self.output.exists())
                self.assertFalse(self.publish.exists())
        self.run_target("Build;Publish", "Editor", "-p:TwoDogVariant=debug")
        self.assertFalse(self.output.exists())
        self.assertFalse(self.publish.exists())


if __name__ == "__main__":
    unittest.main()
