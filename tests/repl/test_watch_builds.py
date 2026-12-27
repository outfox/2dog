"""Build a native-free REPL host with the consumer imports at their NuGet evaluation points."""

import os
from pathlib import Path
import subprocess
import tempfile
import unittest
import zipfile


ROOT = Path(__file__).resolve().parents[2]


class WatchBuildTests(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory(prefix="2dog watch ")
        self.addCleanup(scratch.cleanup)
        self.root = Path(scratch.name).resolve()
        self.host = self.root / "host"
        self.host.mkdir()
        self.project = self.host / "Host.csproj"
        self.env = dict(os.environ, NUGET_PACKAGES=str(self.root / "packages"), MSBUILDDISABLENODEREUSE="1")
        self.env.pop("TWODOG_WATCH_PROJECT", None)
        for component in ("engine", "repl"):
            name = f"2dog.{component}"
            source = ROOT / f"twodog.{component}"
            with zipfile.ZipFile(self.root / f"{name}.1.0.0.nupkg", "w") as package:
                package.writestr(f"{name}.nuspec", f"""<package><metadata>
  <id>{name}</id><version>1.0.0</version><authors>Test</authors><description>Test</description>
</metadata></package>""")
                for folder in ("build", "buildTransitive"):
                    for file in (source / folder).glob("*.*"):
                        package.writestr(zipfile.ZipInfo(file.relative_to(source).as_posix()), file.read_bytes())
                if component == "repl":
                    package.writestr("THIRD-PARTY-NOTICES.txt", "")
        self.project.write_text("""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
    <OutputType>Exe</OutputType>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="2dog.engine" Version="1.0.0" />
    <PackageReference Include="2dog.repl" Version="1.0.0" />
  </ItemGroup>
  <Target Name="RecordPaths" AfterTargets="Build">
    <WriteLinesToFile File="../paths.txt" Lines="$(GeneratedAssemblyInfoFile);@(IntermediateAssembly);$(TargetPath)"
                      Overwrite="true" />
  </Target>
</Project>""")
        (self.host / "Program.cs").write_text("""using System;
using System.Linq;
using System.Reflection;
var metadata = Assembly.GetEntryAssembly().GetCustomAttributes<AssemblyMetadataAttribute>().ToDictionary(a => a.Key);
return metadata["TwoDogReplProject"].Value == args[0] && metadata["TwoDogReplOutput"].Value == AppContext.BaseDirectory ? 0 : 1;
""")

    def dotnet(self, *args, watch=False):
        env = self.env.copy()
        if watch:
            env["TWODOG_WATCH_PROJECT"] = str(self.host)
        run = subprocess.run(["dotnet", *args], cwd=ROOT, env=env, capture_output=True, text=True, timeout=60)
        self.assertEqual(0, run.returncode, run.stdout + run.stderr)

    def build(self, *args, watch=False):
        self.dotnet("build", self.project, "--no-restore", *args, watch=watch)
        info, assembly, target = (self.host / line for line in (self.root / "paths.txt").read_text().splitlines())
        self.dotnet(target, self.project)
        return {file: file.read_bytes() for file in (info, assembly, assembly.with_suffix(".pdb"))}

    def test_builds_cannot_rewrite_the_watchers_sources_or_binaries(self):
        self.dotnet("restore", self.project, "--source", self.root)
        regular = self.build()
        (self.host / "bin/Generated.cs").write_text("#error ordinary output leaked into the watched build")
        watched = self.build(watch=True)
        self.assertFalse(regular.keys() & watched.keys())
        self.build()
        redirected = self.build("--output", self.root / "alternate")
        # A direct dotnet watch uses regular intermediates. The 2dog launcher selects the watched ones.
        for files in (regular, watched):
            self.assertFalse(files.keys() & redirected.keys())
            for path, contents in files.items():
                self.assertTrue(path.read_bytes() == contents, f"Overwrote {path}")

    def test_editor_uses_the_sdk_layout_and_only_redirects_the_selected_host(self):
        (self.root / "Directory.Build.props").write_text("""<Project>
  <PropertyGroup>
    <BaseIntermediateOutputPath>scratch/</BaseIntermediateOutputPath>
    <BaseOutputPath>output/</BaseOutputPath>
    <CustomBeforeMicrosoftCommonTargets>$(MSBuildThisFileDirectory)before.targets</CustomBeforeMicrosoftCommonTargets>
  </PropertyGroup>
</Project>""")
        (self.root / "before.targets").write_text("""<Project>
  <PropertyGroup><IntermediateOutputPath>$(IntermediateOutputPath)custom/</IntermediateOutputPath></PropertyGroup>
</Project>""")
        self.dotnet("restore", self.project, "--source", self.root, watch=True)
        self.assertTrue((self.host / "scratch/project.assets.json").is_file())
        args = ("-c", "Editor", "-p:Platform=x64")
        watched = self.build(*args, watch=True)
        normal = self.host / "scratch/x64/Editor/net11.0/custom"
        self.assertTrue(all(path.parent == normal / "watch" for path in watched), list(watched))
        self.env["TWODOG_WATCH_PROJECT"] = str(self.root / "another-host")
        self.assertTrue(all(path.parent == normal for path in self.build(*args)))
