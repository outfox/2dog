"""Precision build and NuGet integration tests; no engine or platform workload required.

Run with: uv run python -m unittest discover -s tests/precision -v
"""
import argparse
from contextlib import chdir
import importlib.util
import io
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch
from xml.sax.saxutils import escape
import zipfile
from rich.console import Console

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location("precision_build", ROOT / "build-godot.py")
build = importlib.util.module_from_spec(spec)
sys.modules[spec.name] = build
spec.loader.exec_module(build)


class NativePrecisionTests(unittest.TestCase):
    def test_web_rejects_incompatible_emscripten_versions(self):
        with patch.object(build, "read_pinned_emscripten_version", return_value="3.1.56"):
            for version in ("3.1.560", "4.0.1"):
                with patch.object(build.subprocess, "run", return_value=argparse.Namespace(
                        stdout=f"emcc version {version}", returncode=0)), self.assertRaises(SystemExit):
                    build.check_emscripten_version()

    def test_web_payload_directory_follows_the_active_emscripten(self):
        pins = {"EmscriptenVersion": "3.1.56", "EmscriptenVersionNet11": "6.0.3"}
        with patch.object(build, "read_pinned_emscripten_version", side_effect=lambda name="EmscriptenVersion": pins[name]):
            for version, suffix in (("3.1.56", ""), ("6.0.3", "-net11")):
                with patch.object(build.subprocess, "run", return_value=argparse.Namespace(
                        stdout=f"emcc version {version}", returncode=0)):
                    self.assertEqual(suffix, build.check_emscripten_version())

    def test_fork_sdk_copy_target_stays_in_shared_feed(self):
        target = ROOT / "godot/modules/mono/Directory.Build.targets"
        if not target.is_file():
            self.skipTest("requires the fork checkout; also run by the native GodotSharp job")
        with tempfile.TemporaryDirectory(prefix="2dog-sdk-copy-") as scratch:
            root = Path(scratch)
            package_id = root.name
            filename = f"{package_id}.1.0.0.nupkg"
            (root / filename).write_bytes(b"SDK copy contract")
            project = root / "copy.proj"
            project.write_text(f'<Project><Import Project="{escape(str(target))}"/></Project>')
            shared = ROOT / "godot/bin/GodotSharp/Tools/nupkgs" / filename
            try:
                for precision in ("single", "double"):
                    selected = root / precision / "GodotSharp"
                    result = subprocess.run(["dotnet", "msbuild", str(project), "-nologo",
                        "-t:CopyNupkgToSConsOutputDir", "-p:GeneratePackageOnBuild=true",
                        f"-p:PackageId={package_id}", "-p:PackageVersion=1.0.0",
                        f"-p:PackageOutputPath={root.as_posix()}/",
                        f"-p:GodotOutputDataDir={selected.as_posix()}/"],
                        capture_output=True, text=True, timeout=60)
                    self.assertEqual(0, result.returncode, result.stdout + result.stderr)
                    self.assertEqual(b"SDK copy contract", shared.read_bytes())
                    self.assertFalse((selected / "Tools/nupkgs" / filename).exists())
                    shared.unlink()
            finally:
                shared.unlink(missing_ok=True)


class BuildOutputTests(unittest.TestCase):
    def test_linux_shared_libraries_hide_static_cpp_symbols(self):
        args = build.parse_arguments(["--target", "all", "--webgpu", "no"])
        with patch.object(build, "run_with_live_output") as run:
            build.build_libgodot(args, build.get_platform_config("linuxbsd", "x86_64"))
        self.assertEqual(3, run.call_count)
        for call in run.call_args_list:
            self.assertIn("linkflags=-Wl,--exclude-libs,libstdc++.a", call.args[0])

    def test_windows_clang_target_settings_and_staged_files(self):
        flags = {
            "template_release": ("optimize=size", "lto=thin", "debug_symbols=no"),
            "editor": ("optimize=speed", "ccflags=/clang:-O2", "lto=thin", "debug_symbols=no"),
            "template_debug": ("optimize=custom", "lto=none", "debug_symbols=yes", "separate_debug_symbols=yes",
                               "ccflags=/clang:-Og /Ob0 /clang:-fno-omit-frame-pointer /clang:-fno-optimize-sibling-calls",
                               "linkflags=/OPT:NOICF /OPT:NOREF /PDBALTPATH:libgodot-debug.pdb"),
        }
        for precision, suffix in (("single", ""), ("double", ".double")):
            with self.subTest(precision=precision), tempfile.TemporaryDirectory() as scratch, chdir(scratch):
                output = Path("godot/bin")
                output.mkdir(parents=True)
                for target in flags:
                    stem = f"godot.windows.{target}{suffix}.x86_64"
                    (output / f"{stem}.shared_library.dll").write_bytes(b"old MSVC output")
                    (output / f"{stem}.llvm.shared_library.dll").write_bytes(target.encode())
                    if target == "template_debug":
                        (output / f"{stem}.llvm.shared_library.pdb").write_bytes(precision.encode())
                args = build.parse_arguments(["--target", "all", "--precision", precision,
                                              "--windows-clang", "--no-d3d12", "--webgpu", "no"])
                with patch.object(build, "run_with_live_output") as run:
                    build.build_libgodot(args, build.get_platform_config("windows", "x86_64", precision))
                destination = output / "double" if suffix else output
                self.assertEqual(3, run.call_count)
                for target, expected in flags.items():
                    command, = (c.args[0] for c in run.call_args_list if f"target={target}" in c.args[0])
                    for flag in ("use_mingw=no", "use_llvm=yes", *expected):
                        self.assertIn(flag, command)
                    name = f"godot.windows.{target}{suffix}.x86_64.shared_library.dll"
                    self.assertEqual(target.encode(), (destination / name).read_bytes())
                self.assertEqual(precision.encode(), (destination / "libgodot-debug.pdb").read_bytes())

    def test_clang_only_affects_opted_in_windows_x64_targets(self):
        for platform, arch, target, enabled in (
            ("windows", "x86_64", "template_release", False),
            ("windows", "x86_64", "template_debug", False),
            ("windows", "x86_64", "editor", False),
            ("windows", "arm64", "template_release", True),
            ("linuxbsd", "x86_64", "template_release", True),
        ):
            with self.subTest(platform=platform, arch=arch, target=target), patch.object(build, "run_with_live_output") as run:
                args = build.parse_arguments(["--target", target, "--no-d3d12", "--webgpu", "no"])
                args.windows_clang = enabled
                build.build_libgodot(args, build.get_platform_config(platform, arch))
                self.assertFalse({"use_llvm=yes", "optimize=size", "lto=thin"}.intersection(run.call_args.args[0]))

    def test_legacy_clang_option_still_only_selects_release(self):
        args = build.parse_arguments(["--windows-release-clang"])
        config = build.get_platform_config("windows", "x86_64")
        self.assertTrue(build.windows_clang(args, config, "template_release"))
        self.assertFalse(build.windows_clang(args, config, "editor"))
        self.assertFalse(build.windows_clang(args, config, "template_debug"))

    def test_windows_editor_and_library_enable_d3d12(self):
        def download(url, archive, digest):
            archive.parent.mkdir(parents=True, exist_ok=True)
            with zipfile.ZipFile(archive, "w") as mesa:
                mesa.writestr("bin/libNIR.windows.x86_64.lib", b"NIR")

        args = build.parse_arguments(["--target", "template_debug", "--webgpu", "no"])
        config = build.get_platform_config("windows", "x86_64")
        with tempfile.TemporaryDirectory() as scratch:
            old = Path.cwd()
            try:
                os.chdir(scratch)
                with patch.object(build.webgpu, "download", side_effect=download), patch.object(build, "run_with_live_output") as run:
                    build.build_editor(args, config)
                    build.build_libgodot(args, config)
                self.assertEqual(2, run.call_count)
                for call in run.call_args_list:
                    command = call.args[0]
                    self.assertIn("d3d12=yes", command)
                    self.assertIn("agility_sdk_path=", command)
                    mesa_path = next(flag.removeprefix("mesa_libs=") for flag in command if flag.startswith("mesa_libs="))
                    self.assertEqual(b"NIR", (Path(mesa_path) / "bin/libNIR.windows.x86_64.lib").read_bytes())
            finally:
                os.chdir(old)

    def test_silent_success_and_failure_preserve_exit_codes_and_complete_logs(self):
        with tempfile.TemporaryDirectory() as scratch, patch.object(build, "console", Console(file=io.StringIO(), force_terminal=False)):
            old = Path.cwd()
            try:
                os.chdir(scratch)
                build.run_with_live_output([sys.executable, "-c", "pass"])
                with self.assertRaises(SystemExit) as error:
                    build.run_with_live_output([sys.executable, "-c", "print('early diagnostic'); print('line\\n' * 70); raise SystemExit(7)"])
                self.assertEqual(7, error.exception.code)
                self.assertTrue(any("early diagnostic" in path.read_text() for path in Path("artifacts/native-logs").glob("*.log")))
            finally:
                os.chdir(old)

    def test_desktop_stages_only_the_double_native(self):
        with tempfile.TemporaryDirectory() as scratch:
            old = Path.cwd()
            try:
                os.chdir(scratch)
                output = Path("godot/bin")
                output.mkdir(parents=True)
                name = "godot.windows.template_debug.double.x86_64.shared_library.dll"
                (output / name).write_bytes(b"double native")
                (output / name.replace(".double", "")).write_bytes(b"single native")
                args = argparse.Namespace(precision="double", target="template_debug", dev_build="no",
                                          scu_build="yes", debug_symbols="no", cache_path="", no_d3d12=True)
                with patch.object(build, "run_with_live_output") as run:
                    build.build_libgodot(args, build.get_platform_config("windows", "x86_64", "double"))
                self.assertIn("precision=double", run.call_args.args[0])
                self.assertEqual(b"double native", (output / "double" / name).read_bytes())
                self.assertFalse((output / "double" / name.replace(".double", "")).exists())
            finally:
                os.chdir(old)


class PackagePrecisionTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.scratch = tempfile.TemporaryDirectory(prefix="2dog-precision-")
        cls.root = Path(cls.scratch.name)
        shutil.copyfile(ROOT / "global.json", cls.root / "global.json")
        (cls.root / "Directory.Build.props").write_text("<Project/>")
        (cls.root / "Directory.Build.targets").write_text("<Project/>")
        cls.feed = cls.root / "feed"
        cls.feed.mkdir()
        (cls.root / "NuGet.Config").write_text(
            '<configuration><config><add key="globalPackagesFolder" value="cache"/></config>'
            f'<packageSources><clear/><add key="fixture" value="{escape(str(cls.feed))}"/>'
            '</packageSources></configuration>')
        for precision in ("single", "double"):
            package = "2dog.precision-test" + (".double" if precision == "double" else "")
            directory = cls.root / precision
            directory.mkdir()
            (directory / "buildTransitive").mkdir()
            (directory / "buildTransitive/2dog.precision-test.targets").write_text(
                '<Project><PropertyGroup><PrecisionTargetsImported>true</PrecisionTargetsImported></PropertyGroup></Project>')
            (directory / "fixture.csproj").write_text(
                '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework>'
                f'<PackageId>{package}</PackageId><Version>1.0.0</Version><TwoDogPrecision>{precision}</TwoDogPrecision>'
                f'<PackageOutputPath>{escape(str(cls.feed))}</PackageOutputPath>'
                '<IncludeBuildOutput>false</IncludeBuildOutput><SuppressDependenciesWhenPacking>true</SuppressDependenciesWhenPacking>'
                '</PropertyGroup>'
                f'<Import Project="{escape(str(ROOT / "build/2dog.precision-pack.targets"))}"/></Project>')
            cls.run_dotnet("pack", directory / "fixture.csproj", cwd=cls.root)

        # Legacy meta packages and browser payload leaves carry no precision stamp. The wrapper exercises transitive
        # resolution.
        for package, dependencies in (("2dog.engine", ""), ("2dog.browser-wasm.threads.release.net11", ""),
                ("2dog.browser-wasm.debug.net10", ""),
                ("2dog.precision-neutral-wrapper", '<dependencies><dependency id="2dog.engine" version="[1.0.0]"/></dependencies>')):
            with zipfile.ZipFile(cls.feed / f"{package}.1.0.0.nupkg", "w") as archive:
                archive.writestr(package + ".nuspec", '<package><metadata>'
                    f'<id>{package}</id><version>1.0.0</version><authors>Test</authors>'
                    f'<description>Legacy fixture</description>{dependencies}</metadata></package>')
                archive.writestr("lib/net10.0/_._", "")

    @classmethod
    def tearDownClass(cls):
        cls.scratch.cleanup()

    @classmethod
    def run_dotnet(cls, *command, cwd, error=None):
        result = subprocess.run(["dotnet", *map(str, command), "--nologo"], cwd=cwd,
                                text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=120)
        if error:
            if not result.returncode or error not in result.stdout:
                raise AssertionError(result.stdout)
        elif result.returncode or "warning " in result.stdout:
            raise AssertionError(result.stdout)
        return result.stdout

    def project(self, name, packages, properties=""):
        directory = self.root / name
        directory.mkdir()
        refs = "".join(f'<PackageReference Include="{package}" Version="1.0.0"/>' for package in packages)
        project = directory / "consumer.csproj"
        project.write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework>'
                           f'{properties}</PropertyGroup><ItemGroup>{refs}</ItemGroup></Project>')
        return project

    def test_double_assets_auto_import_on_first_restore(self):
        project = self.project("double-consumer", ["2dog.precision-test.double"])
        self.run_dotnet("build", project, cwd=self.root)
        values = json.loads(self.run_dotnet("msbuild", project,
            "-getProperty:TwoDogPrecision,GodotFloat64,PrecisionTargetsImported,DefineConstants", cwd=self.root))["Properties"]
        self.assertEqual("double", values["TwoDogPrecision"])
        self.assertEqual("true", values["GodotFloat64"])
        self.assertEqual("true", values["PrecisionTargetsImported"])
        self.assertIn("REAL_T_IS_DOUBLE", values["DefineConstants"])
        with zipfile.ZipFile(self.feed / "2dog.precision-test.double.1.0.0.nupkg") as package:
            self.assertIn("buildTransitive/2dog.precision-test.double.targets", package.namelist())
            self.assertNotIn("buildTransitive/2dog.precision-test.targets", package.namelist())

    def test_single_assets_keep_their_existing_identity(self):
        project = self.project("single-consumer", ["2dog.precision-test"])
        self.run_dotnet("build", project, cwd=self.root)
        value = self.run_dotnet("msbuild", project, "-getProperty:TwoDogPrecision", cwd=self.root)
        self.assertEqual("single", value.strip())

    def test_mixed_precision_packages_fail_before_compilation(self):
        for precision in ("single", "double"):
            with self.subTest(precision=precision):
                project = self.project("mixed-" + precision,
                    ["2dog.precision-test", "2dog.precision-test.double"],
                    f"<TwoDogPrecision>{precision}</TwoDogPrecision>")
                self.run_dotnet("build", project, cwd=self.root, error="TDG005")

    def test_legacy_single_packages_are_rejected_in_direct_and_transitive_dependencies(self):
        for package in ("2dog.engine", "2dog.browser-wasm.threads.release.net11", "2dog.browser-wasm.debug.net10",
                        "2dog.precision-neutral-wrapper"):
            with self.subTest(package=package):
                project = self.project("legacy-" + package, ["2dog.precision-test.double", package])
                self.run_dotnet("build", project, cwd=self.root, error="TDG005")

    def test_explicit_precision_must_match_the_package(self):
        project = self.project("wrong-precision", ["2dog.precision-test.double"],
                               "<TwoDogPrecision>single</TwoDogPrecision>")
        self.run_dotnet("build", project, cwd=self.root, error="TDG005")


class NativeResolverPrecisionTests(unittest.TestCase):
    def test_double_resolvers_select_double_packages_and_local_files(self):
        platforms = (("win-x64", "windows", "x86_64", "godot", "dll", "TwoDogWinX64PackageVersion"),
                     ("linux-x64", "linuxbsd", "x86_64", "libgodot", "so", "TwoDogLinuxX64PackageVersion"),
                     ("osx-arm64", "macos", "arm64", "libgodot", "dylib", "TwoDogOsxArm64PackageVersion"))
        with tempfile.TemporaryDirectory(prefix="2dog-resolve-double-") as scratch:
            directory = Path(scratch)
            cache, local = directory / "cache", directory / "local"
            local.mkdir()
            for rid, platform, arch, prefix, extension, version_property in platforms:
                for variant, target in (("debug", "template_debug"), ("release", "template_release"), ("editor", "editor")):
                    with self.subTest(rid=rid, variant=variant):
                        targets = ROOT / f"platforms/twodog.{rid}/build/2dog.{rid}.targets"
                        project = directory / "resolve.proj"
                        project.write_text(f'<Project><PropertyGroup><TwoDogPackageSuffix>.double</TwoDogPackageSuffix>'
                            '<TwoDogNativePrecisionSuffix>.double</TwoDogNativePrecisionSuffix>'
                            f'<TwoDogVariant>{variant}</TwoDogVariant><{version_property}>1.0.0</{version_property}>'
                            f'<NuGetPackageRoot>{escape(str(cache))}/</NuGetPackageRoot>'
                            f'<TwoDogLocalGodotBin>{escape(str(local))}/</TwoDogLocalGodotBin>'
                            f'</PropertyGroup><Import Project="{escape(str(targets))}"/></Project>')
                        payload = cache / f"2dog.{rid}.{variant}.double/1.0.0/runtimes/{rid}/native/libgodot-{variant}.{extension}"
                        single = cache / f"2dog.{rid}.{variant}/1.0.0/runtimes/{rid}/native/libgodot-{variant}.{extension}"
                        for file in (payload, single):
                            file.parent.mkdir(parents=True, exist_ok=True)
                            file.write_bytes(b"fixture")
                        def resolve():
                            result = subprocess.run(["dotnet", "msbuild", str(project), "-nologo",
                                "-t:TwoDogResolveNativeLibs", "-getItem:_TwoDogNativeResolved"],
                                capture_output=True, text=True, timeout=60)
                            self.assertEqual(0, result.returncode, result.stdout + result.stderr)
                            return json.loads(result.stdout)["Items"]["_TwoDogNativeResolved"][0]
                        self.assertEqual(payload.resolve(), Path(resolve()["Resolved"]).resolve())
                        payload.unlink()
                        # A restored single-precision variant must never satisfy a double request.
                        self.assertEqual("", resolve()["Resolved"])
                        fallback = local / f"{prefix}.{platform}.{target}.double.{arch}.shared_library.{extension}"
                        fallback.write_bytes(b"double local")
                        self.assertEqual(fallback.resolve(), Path(resolve()["Resolved"]).resolve())
                        fallback.unlink()


class PrecisionOutputIsolationTests(unittest.TestCase):
    def test_switching_precision_does_not_compile_other_generated_outputs(self):
        with tempfile.TemporaryDirectory(prefix="2dog-output-isolation-") as scratch:
            root = Path(scratch)
            shutil.copyfile(ROOT / "global.json", root / "global.json")
            (root / "Directory.Build.props").write_text(
                f'<Project><Import Project="{escape(str(ROOT / "Directory.Build.props"))}"/></Project>')
            (root / "Probe.csproj").write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>'
                '<TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>')
            (root / "Code.cs").write_text('public class Probe {}')
            for precision in ("single", "double", "single"):
                result = subprocess.run(["dotnet", "build", str(root / "Probe.csproj"),
                    f"-p:TwoDogPrecision={precision}", "-nologo", "-m:2"],
                    capture_output=True, text=True, timeout=120)
                self.assertEqual(0, result.returncode, result.stdout + result.stderr)
            self.assertTrue((root / "bin/Debug/net10.0/Probe.dll").is_file())
            self.assertTrue((root / "bin/double/Debug/net10.0/Probe.dll").is_file())


if __name__ == "__main__":
    unittest.main()
