"""Verify browser package restore graphs and selected archive bytes without linking a runtime."""
import json
from pathlib import Path
import subprocess
import tempfile
import unittest
from xml.sax.saxutils import quoteattr
import zipfile

ROOT = Path(__file__).resolve().parents[2]


class WebPackageTests(unittest.TestCase):
    def dotnet(self, *args, success=True):
        run = subprocess.run(["dotnet", *map(str, args)], cwd=ROOT, capture_output=True, text=True, timeout=240)
        self.assertEqual(run.returncode == 0, success, run.stdout + run.stderr)
        return run.stdout + run.stderr

    def test_net10_browser_run_defaults(self):
        props = ROOT / "platforms/twodog.browser-wasm/build/2dog.browser-wasm.props"
        with tempfile.TemporaryDirectory() as scratch:
            project = Path(scratch) / "host.csproj"
            for sdk, custom, expected in (("Microsoft.NET.Sdk", "false", ["browser"]),
                                          ("Microsoft.NET.Sdk", "true", ["nodejs"]),
                                          ("Microsoft.NET.Sdk.BlazorWebAssembly", "false", [])):
                project.write_text(f"""<Project Sdk="{sdk}">
  <Import Project={quoteattr(str(props))}/>
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <RuntimeIdentifier>browser-wasm</RuntimeIdentifier>
    <OutputType>Exe</OutputType>
  </PropertyGroup>
  <ItemGroup Condition="'$(CustomHost)' == 'true'"><HostConfig Include="custom" Host="nodejs"/></ItemGroup>
</Project>""")
                result = json.loads(self.dotnet("msbuild", project, f"-p:CustomHost={custom}",
                                                "-getProperty:SelfContained,UsingMicrosoftNETSdkBlazorWebAssembly",
                                                "-getItem:HostConfig"))
                self.assertEqual("true", result["Properties"]["SelfContained"])
                self.assertEqual(sdk.endswith(".BlazorWebAssembly"),
                                 result["Properties"]["UsingMicrosoftNETSdkBlazorWebAssembly"] == "true")
                self.assertEqual(expected, [item["Host"] for item in result["Items"]["HostConfig"]])

    def test_pack_and_restore(self):
        with tempfile.TemporaryDirectory(prefix="2dog-web-pack-") as scratch:
            root = Path(scratch)
            sln = root / "browser.slnf"
            config = root / "NuGet.Config"
            config.write_text('<configuration><packageSources><clear/>'
                              '<add key="nuget.org" value="https://api.nuget.org/v3/index.json"/>'
                              '</packageSources></configuration>')
            platforms = json.loads((ROOT / "platforms/platforms.slnf").read_text())["solution"]
            projects = [p for p in platforms["projects"] if "twodog.browser-wasm" in p]
            sln.write_text(json.dumps({"solution": {"path": str(ROOT / "2dog.slnx"), "projects": projects}}))
            for mode in ("web", "web-threads"):
                for framework in ("", "-net11"):
                    for variant in ("debug", "release"):
                        archive = root / "native" / (mode + framework) / ("template_" + variant) / "libgodot/libgodot.a"
                        archive.parent.mkdir(parents=True)
                        archive.write_text(mode + framework + variant)
                        port = archive.parent / "emdawnwebgpu/emdawnwebgpu.port.py"
                        port.parent.mkdir()
                        port.write_text("")
            project = root / "host.csproj"
            project.write_text("""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
  <ItemGroup>
    <PackageReference Include="2dog.browser-wasm$(Suffix)" Version="[$(NativeVersion)]" Condition="'$(WasmEnableThreads)' != 'true'"/>
    <PackageReference Include="2dog.browser-wasm.threads$(Suffix)" Version="[$(NativeVersion)]" Condition="'$(WasmEnableThreads)' == 'true'"/>
  </ItemGroup>
</Project>""")
            for line, precision in (("4.8.0", "single"), ("4.8.0", "double"), ("4.7.2", "single")):
                suffix = ".double" if precision == "double" else ""
                feed = root / (line + precision)
                version = line + ".987"
                self.dotnet("pack", sln, "-m:4", f"-p:GodotVersion={line}", f"-p:TwoDogPrecision={precision}",
                            f"-p:GodotBinDir={(root / 'native').as_posix()}/", f"-p:PackageOutputPath={feed}",
                            f"-p:Version={version}", f"-p:RestoreConfigFile={config}", "-p:NuGetAudit=false")
                for pkg in feed.glob("*.nupkg"):
                    with zipfile.ZipFile(pkg) as z:
                        archives = [p for p in z.namelist() if p.endswith("libgodot.a")]
                        # Every leaf, double included, carries the WebGPU port its archive links against.
                        ports = [p for p in z.namelist() if p.endswith("libgodot/emdawnwebgpu/emdawnwebgpu.port.py")]
                    self.assertEqual(len(archives), int(".net10." in pkg.name or ".net11." in pkg.name), pkg.name)
                    self.assertEqual(len(ports), len(archives), pkg.name)
                    if line.startswith("4.7."):
                        self.assertNotIn(".net11.", pkg.name)
                for tfm in ("net10", "net11"):
                    for threaded in (False, True):
                        with self.subTest(line=line, precision=precision, tfm=tfm, threaded=threaded):
                            mode = ".threads" if threaded else ""
                            args = [f"-p:TargetFramework={tfm}.0", f"-p:WasmEnableThreads={str(threaded).lower()}",
                                    f"-p:NativeVersion={version}", f"-p:Suffix={suffix}"]
                            self.dotnet("restore", project, "--source", feed, "--packages", root / "cache", *args)
                            assets = json.loads((root / "obj/project.assets.json").read_text())
                            base = "2dog.browser-wasm" + mode
                            expected = {base + part + suffix for part in ("", ".debug", ".release")}
                            unsupported = line.startswith("4.7.") and tfm == "net11"
                            if not unsupported:
                                expected.update(f"{base}.{v}.{tfm}{suffix}" for v in ("debug", "release"))
                            self.assertEqual({key.split("/")[0] for key in assets["libraries"]}, expected)
                            if unsupported:
                                error = self.dotnet("msbuild", project, *args, "-p:RuntimeIdentifier=browser-wasm",
                                                    "-t:TwoDogWebCheckNativeDir", success=False)
                                self.assertIn("Godot 4.7 browser hosts require net10.0", error)
                                continue
                            mismatch = [a for a in args if not a.startswith("-p:WasmEnableThreads=")]
                            mismatch.append(f"-p:WasmEnableThreads={str(not threaded).lower()}")
                            error = self.dotnet("msbuild", project, *mismatch, "-p:RuntimeIdentifier=browser-wasm",
                                                "-t:TwoDogWebCheckNativeDir", success=False)
                            self.assertIn("Update the browser PackageReference and restore", error)
                            for variant in ("debug", "release"):
                                selected = self.dotnet("msbuild", project, *args, f"-p:Configuration={variant.title()}",
                                                       "-getProperty:TwoDogWebNativeDir").strip()
                                flavor = "web" + ("-threads" if threaded else "") + ("-net11" if tfm == "net11" else "")
                                self.assertEqual((Path(selected) / "libgodot/libgodot.a").read_text(), flavor + variant)
