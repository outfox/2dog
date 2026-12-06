"""A publish clears its PublishDir only below the Godot project's dist/, never anywhere else."""

from pathlib import Path
import subprocess
import tempfile
import unittest
from xml.sax.saxutils import escape


ROOT = Path(__file__).resolve().parents[2]


class DistPublishDirTests(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory(prefix="2dog-dist-publish-")
        self.addCleanup(scratch.cleanup)
        self.game = Path(scratch.name).resolve() / "Game"
        self.host = self.game / "Game.2dog"
        self.host.mkdir(parents=True)

    def clean(self, publish_dir, folder=None):
        stale = (self.host / (folder or publish_dir)).resolve() / "stale.dll"
        stale.parent.mkdir(parents=True, exist_ok=True)
        stale.write_text("from an earlier publish")
        targets = escape((ROOT / "twodog.engine/build/2dog.engine.targets").as_posix())
        project = self.host / "Game.2dog.csproj"
        project.write_text(f'''<Project>
  <PropertyGroup>
    <GodotProjectDir>..</GodotProjectDir>
    <PublishDir>{escape(publish_dir)}</PublishDir>
  </PropertyGroup>
  <Import Project="{targets}"/>
</Project>''', encoding="utf-8")
        result = subprocess.run(["dotnet", "msbuild", str(project), "-nologo", "-t:TwoDogCleanDistPublishDir"],
                                cwd=ROOT, capture_output=True, text=True, timeout=60)
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        return stale.exists()

    def test_profile_publish_dir_below_dist_is_cleared(self):
        self.assertFalse(self.clean("$(MSBuildProjectDirectory)/../dist/$(MSBuildProjectName)/win-x64/",
                                    "../dist/Game.2dog/win-x64"))

    def test_relative_publish_dir_below_dist_is_cleared(self):
        self.assertFalse(self.clean("../dist/Game.2dog/linux-x64/"))

    def test_dist_itself_is_kept(self):
        self.assertTrue(self.clean("../dist/"))

    def test_publish_dir_outside_dist_is_kept(self):
        self.assertTrue(self.clean("bin/Release/net10.0/win-x64/publish/"))
        self.assertTrue(self.clean("../"))

    def test_sibling_with_a_dist_prefix_is_kept(self):
        self.assertTrue(self.clean("../distribution/win-x64/"))


if __name__ == "__main__":
    unittest.main()
