"""Exercise pack invalidation with the real targets and a stub exporter, without Godot or workloads."""

import os
from pathlib import Path
import subprocess
import tempfile
import unittest
import xml.etree.ElementTree as ET
from xml.sax.saxutils import escape


ROOT = Path(__file__).resolve().parents[2]


class ExportInputsTests(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory(prefix="2dog-export-inputs-")
        self.root = Path(scratch.name)
        self.addCleanup(scratch.cleanup)

    def fixture(self, platform):
        root = self.root / platform
        game = root / "game"
        game.mkdir(parents=True)
        (game / "project.godot").write_text("config_version=5\n")
        (game / "export_presets.cfg").write_text(
            'name="Windows Desktop"\nname="Web"\nname="Android"\nname="iOS"\n')
        target_name = {"desktop": "TwoDogExportDesktopPack", "web": "TwoDogExportGamePack",
                       "android": "TwoDogExportAndroidPack", "ios": "TwoDogExportIosPack"}[platform]
        targets = []
        sources = [ROOT / "twodog.engine/build/2dog.engine.targets"]
        if platform == "web":
            sources.append(ROOT / "platforms/twodog.browser-wasm/build/2dog.browser-wasm.targets")
        for source in sources:
            tree = ET.parse(source)
            target = tree.find(f"Target[@Name='{target_name}']")
            if target is not None:
                # OnError must stay the target's last element, and the probes below are appended.
                for task in target.findall("Exec") + target.findall("OnError"):
                    target.remove(task)
                ET.SubElement(target, "WriteLinesToFile", File="$(ProbePack)",
                              Lines="exported", Overwrite="true")
                ET.SubElement(target, "WriteLinesToFile", File="$(ProbeLog)", Lines="exported")
            path = root / source.name
            tree.write(path, encoding="unicode")
            targets.append(f'<Import Project="{escape(path.as_posix())}"/>')
        project = root / "consumer.proj"
        project.write_text(f'''<Project>
  <PropertyGroup>
    <GodotProjectDir>game</GodotProjectDir>
    <BaseIntermediateOutputPath>obj/</BaseIntermediateOutputPath>
    <IntermediateOutputPath>obj/Debug/</IntermediateOutputPath>
    <PublishDir>out/</PublishDir><TargetName>game</TargetName>
    <RuntimeIdentifier>{'browser-wasm' if platform == 'web' else 'win-x64'}</RuntimeIdentifier>
    <TargetPlatformIdentifier>{platform if platform in ('android', 'ios') else ''}</TargetPlatformIdentifier>
    <TwoDogAutoImport>false</TwoDogAutoImport>
    <TwoDogExternalGodotEditor>stub</TwoDogExternalGodotEditor>
    <TwoDogWebVariant>release</TwoDogWebVariant>
    <Configuration>Debug</Configuration>
    <ProbeLog>exports.log</ProbeLog>
  </PropertyGroup>
  {''.join(targets)}
  <PropertyGroup>
    <ProbePack>{'$(IntermediateOutputPath)twodog-pack/game.pck' if platform == 'desktop' else '$(_TwoDogWebPackPath)' if platform == 'web' else '$(IntermediateOutputPath)twodog/game.pck'}</ProbePack>
  </PropertyGroup>
  <Target Name="ResolveReferences"/>
  <Target Name="TwoDogResolveContentCapability"/>
  <Target Name="TwoDogWebExportSideModuleImports"/>
  <Target Name="PrepareProbe" BeforeTargets="{target_name}">
    <Delete Files="game/.git/checkpoint.index" Condition="Exists('game/.git/checkpoint.index')"/>
    <MakeDir Directories="$([System.IO.Path]::GetDirectoryName('$(ProbePack)'))"/>
  </Target>
</Project>''')
        return root, game, project, target_name

    def export(self, fixture):
        root, _, project, target = fixture
        result = subprocess.run(["dotnet", "msbuild", str(project), "-nologo", f"-t:{target}"],
                                cwd=root, capture_output=True, text=True, timeout=60)
        self.assertEqual(0, result.returncode, result.stdout + result.stderr)
        return (root / "exports.log").read_text().splitlines()

    def test_webgpu_default_includes_the_mobile_fallback(self):
        root, game, project, target = self.fixture("web")
        (game / "project.godot").write_text('[rendering]\nrenderer/rendering_method.web="forward_plus"\n')
        (game / "export_presets.cfg").write_text(
            '[preset.0]\nname="Web \\"HD\\" (A\\\\B)"\n[preset.0.options]\nshader_baker/enabled=true\n')
        for overrides, expected in [([], "forward_plus,mobile"), (["-p:TwoDogBakeShaders=mobile"], "mobile")]:
            result = subprocess.run(
                ["dotnet", "msbuild", str(project), "-nologo", f"-t:{target}", "-getProperty:_TwoDogShaderBakeArg",
                 r"-p:TwoDogWebExportPreset=Web %22HD%22 (A\B)", "-p:_TwoDogWebGpuPort=fixture",
                 f"-p:TwoDogImportHelperPath={project}", *overrides],
                cwd=root, capture_output=True, text=True, timeout=60)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            self.assertEqual(result.stdout.strip().replace('"', ''), f"--bake-shaders {expected}")
        self.assertEqual(2, len((root / "exports.log").read_text().splitlines()))

    def test_resource_deletions_and_old_additions_invalidate_every_export(self):
        for platform in ("desktop", "web", "android", "ios"):
            with self.subTest(platform=platform):
                fixture = self.fixture(platform)
                _, game, _, _ = fixture
                asset = game / "removed.txt"
                asset.write_text("old content")
                self.assertEqual(1, len(self.export(fixture)))
                self.assertEqual(1, len(self.export(fixture)))
                asset.unlink()
                self.assertEqual(2, len(self.export(fixture)))
                asset.write_text("restored content")
                os.utime(asset, (1, 1))
                self.assertEqual(3, len(self.export(fixture)))
                self.assertEqual(3, len(self.export(fixture)))
                asset.write_text("changed")
                self.assertEqual(4, len(self.export(fixture)))
                ignored = game / "host"
                ignored.mkdir()
                (ignored / ".gdignore").touch()
                (ignored / "ignored.txt").write_text("not exported")
                self.assertEqual(4, len(self.export(fixture)))

    def test_export_filters_can_select_dotfiles_and_assets_in_build_named_folders(self):
        fixture = self.fixture("desktop")
        _, game, _, _ = fixture
        with (game / "export_presets.cfg").open("a") as presets:
            presets.write('include_filter="*.raw"\n')
        assets = [game / name for name in ("art/obj/level.raw", "packages/dlc.raw", ".license.raw",
                                           "art/other/control.raw", "build/level.raw", "publish/data.raw")]
        for asset in assets:
            asset.parent.mkdir(parents=True, exist_ok=True)
            asset.write_text("before")
        self.assertEqual(1, len(self.export(fixture)))
        for count, asset in enumerate(assets, start=2):
            asset.write_text("after")
            self.assertEqual(count, len(self.export(fixture)), asset)
        assets[2].unlink()
        self.assertEqual(len(assets) + 2, len(self.export(fixture)))
        self.assertEqual(len(assets) + 2, len(self.export(fixture)))

    @unittest.skipUnless(os.name == "posix", "Unix resolves symlinks in the process working directory")
    def test_relative_outputs_stay_excluded_through_a_symlinked_project_path(self):
        root, game, project, target = self.fixture("desktop")
        alias = self.root / "alias"
        alias.symlink_to(root, target_is_directory=True)
        project.write_text(project.read_text().replace("</Project>", """
  <PropertyGroup>
    <BaseIntermediateOutputPath>game/obj/</BaseIntermediateOutputPath>
    <IntermediateOutputPath>game/obj/Debug/</IntermediateOutputPath>
    <PublishDir>game/out/</PublishDir>
    <TwoDogImportExcludes>game/*.skip</TwoDogImportExcludes>
    <ProbePack>$(IntermediateOutputPath)twodog-pack/game.pck</ProbePack>
  </PropertyGroup>
</Project>"""))
        fixture = alias, alias / "game", alias / project.name, target
        self.assertEqual(1, len(self.export(fixture)))
        (game / "generated.skip").touch()
        self.assertEqual(1, len(self.export(fixture)))
        (game / "level.raw").touch()
        self.assertEqual(2, len(self.export(fixture)))

    def test_transient_git_files_and_generated_outputs_do_not_invalidate_pack(self):
        fixture = self.fixture("desktop")
        root, game, _, _ = fixture
        self.assertEqual(1, len(self.export(fixture)))
        for name in (".git/objects/pack/a", ".git/checkpoint.index", ".packages/2dog/cache.dll",
                     ".nuget/packages/game/a", ".idea/workspace.xml", ".vs/state", "src/.git/index",
                     "dist/stale.pck", "obj/staged/file", "bin/Debug/game", "build/bin/a",
                     "tools/obj/assets.json", "tools/bin/Debug/tool", "node_modules/test/index.js",
                     "TestResults/run.trx", "game.csproj.user", "build.binlog", "backup.old", ".gitignore",
                     "tool/obj/project.assets.json", "tool/obj/generated.dll",
                     "docs/.tool/a", "other/project.godot", "other/a.tscn", "art/deep/.gdignore",
                     "art/deep/nested/ignored.glsl", "art/deep/nested/.gdignore"):
            path = game / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text("noise")
        self.assertEqual(1, len(self.export(fixture)))
        self.assertFalse((game / ".git/checkpoint.index").exists())
        (game / ".git").rename(root / "git-dir")
        (game / ".git").write_text("gitdir: ../git-dir/worktrees/game\n")
        self.assertEqual(1, len(self.export(fixture)))
        (game / ".git").write_text("gitdir: ../git-dir/worktrees/updated\n")
        self.assertEqual(1, len(self.export(fixture)))
        (game / "art/deep/nested/.gdignore").unlink()
        self.assertEqual(1, len(self.export(fixture)))
        (game / "art/deep/.gdignore").unlink()
        self.assertEqual(2, len(self.export(fixture)))

    def test_import_and_export_share_exclusions_but_keep_their_own_inputs(self):
        root, game, project, _ = self.fixture("desktop")
        with (game / "export_presets.cfg").open("a") as presets:
            presets.write('include_filter="res://art/*.raw, manifest.old"\n')
        for name in ("source.gd.uid", "texture.png.import", "raw.custom", "raw.skip", "nested/data.skip",
                     "art/.license.raw", "manifest.old", ".other.raw", "art/.hidden/missing.raw",
                     "addons/importer/plugin.gd", "addons/bin/native.dll", "effects.glsl", "LICENSE", "ignored/.gdignore",
                     "ignored/native.dll", "ignored/other", "private/note", "shipping/output.pck",
                     "vendor/cache/nuget.dll", "art/excluded/nested/file.txt"):
            path = game / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.touch()
        project.write_text(project.read_text().replace("</Project>", """
  <PropertyGroup>
    <TwoDogAutoImport>true</TwoDogAutoImport>
    <PublishDir>game/shipping</PublishDir>
    <NuGetPackageRoot>game/vendor/cache/</NuGetPackageRoot>
    <TwoDogImportExcludes>$(TwoDogGodotProjectFullPath)/private/**;$(TwoDogGodotProjectFullPath)/**/*.skip;game/**/excluded/**/*</TwoDogImportExcludes>
  </PropertyGroup>
  <ItemGroup><TwoDogDesktopExportInputs Include="game/ignored/native.dll"/></ItemGroup>
  <Target Name="Scan" DependsOnTargets="_TwoDogPrepareImport;_TwoDogCollectExportInputs">
    <WriteLinesToFile File="export.txt" Lines="@(TwoDogDesktopExportInputs)" Overwrite="true"/>
  </Target>
</Project>"""))
        result = subprocess.run(["dotnet", "msbuild", str(project), "-nologo", "-t:Scan"],
                                cwd=root, capture_output=True, text=True, timeout=60)
        self.assertEqual(0, result.returncode, result.stdout + result.stderr)
        def names(file):
            return {(root / line).relative_to(game).as_posix() for line in file.read_text().splitlines()}
        shared = {"texture.png.import", "raw.custom", "addons/importer/plugin.gd", "effects.glsl",
                  "addons/bin/native.dll", "LICENSE", "project.godot", "export_presets.cfg"}
        self.assertEqual(shared, names(game / ".godot/2dog.import.stamp.inputs"))
        self.assertEqual(shared | {"source.gd.uid", "ignored/native.dll", "art/.license.raw", "manifest.old"},
                         names(root / "export.txt"))


if __name__ == "__main__":
    unittest.main()
