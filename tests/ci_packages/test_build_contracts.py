"""Build identities and release gates must reject stale or incomplete inputs."""
import io
import fnmatch
import json
import os
from pathlib import Path
import re
import tempfile
import shutil
import subprocess
import unittest
from unittest.mock import patch
import xml.etree.ElementTree as ET
import zipfile

from scripts import check_published_natives, native_inputs, release_packages

ROOT = Path(__file__).resolve().parents[2]


class NativeArtifactTests(unittest.TestCase):
    def test_artifacts_and_downloads_isolate_godot_lines_and_precisions(self):
        workflow = (ROOT / ".github/workflows/build-natives.yml").read_text()
        templates = set(re.findall(
            r"^\s+name: ((?:godotsharp|godot-source-generators|godot-editor-linux-x64|godot-android-java|libgodot)-.+)$",
            workflow, re.MULTILINE))
        self.assertTrue(templates)
        pattern = re.search(r"pattern: '([^']+)'", workflow).group(1)

        def render(text, line, precision):
            return text.replace("${{ needs.preflight.outputs.line }}", line).replace("${{ inputs.precision }}", precision)

        builds = {(line, precision): {render(name, line, precision) for name in templates}
                  for line in ("4.7", "4.8") for precision in ("single", "double")}
        artifacts = set().union(*builds.values())
        self.assertEqual(sum(map(len, builds.values())), len(artifacts), "Native build artifacts overwrite another line")
        for (line, precision), expected in builds.items():
            with self.subTest(line=line, precision=precision):
                selected = {name for name in artifacts if fnmatch.fnmatchcase(name, render(pattern, line, precision))}
                self.assertEqual(expected, selected)


class NativeIdentityTests(unittest.TestCase):
    def test_native_stamp_is_only_the_fingerprint_with_locked_uv(self):
        with tempfile.TemporaryDirectory(prefix="2dog-native-stamp-") as directory:
            environment = os.environ | {"UV_LOCKED": "1", "UV_PROJECT_ENVIRONMENT": str(Path(directory) / "venv")}
            environment.pop("VIRTUAL_ENV", None)
            result = subprocess.run(["dotnet", "msbuild",
                str(ROOT / "platforms/twodog.win-x64/twodog.win-x64.release.csproj"),
                "-t:StampNativeInputs", f"-p:IntermediateOutputPath={Path(directory).as_posix()}/", "-nologo"],
                env=environment, capture_output=True, text=True, timeout=60)
            self.assertEqual(0, result.returncode, result.stdout + result.stderr)
            self.assertNotIn("warning", result.stdout + result.stderr)
            stamp = (Path(directory) / "native-inputs.txt").read_text().strip()
            self.assertEqual(native_inputs.fingerprint(kind="package"), stamp)

    def identity(self, props, tree=b"recipe", godot=b"a" * 40, kind="build", poe=None):
        def git(command, *args, **kwargs):
            if command == "rev-parse":
                return godot
            if command == "ls-tree":
                return tree
            if args[0].endswith(":pyproject.toml"):
                return (poe or '[tool.poe.tasks.build-godot]\ncmd = "python build-godot.py"\n').encode()
            return props.encode()
        with patch.object(native_inputs, "git", side_effect=git):
            return native_inputs.fingerprint(kind=kind)

    def test_build_inputs_change_identity_but_release_counters_do_not(self):
        props = "<Project><EmscriptenVersion>3.1.56</EmscriptenVersion><TwoDogRevision>1</TwoDogRevision></Project>"
        baseline = self.identity(props)
        self.assertEqual(baseline, self.identity(props.replace(">1<", ">2<")))
        self.assertNotEqual(baseline, self.identity(props, tree=b"new compiler flags"))
        self.assertNotEqual(baseline, self.identity(props, godot=b"b" * 40))
        self.assertNotEqual(baseline, self.identity(props.replace("3.1.56", "4.0.1")))
        net11 = props.replace("<TwoDogRevision>", "<EmscriptenVersionNet11>6.0.3</EmscriptenVersionNet11><TwoDogRevision>")
        self.assertNotEqual(baseline, self.identity(net11))
        self.assertNotEqual(self.identity(net11), self.identity(net11.replace("6.0.3", "6.0.4")))
        self.assertEqual(self.identity(props, kind="package"), self.identity(props.replace(">1<", ">2<"), kind="package"))

    def test_published_native_version_requires_matching_input_stamp(self):
        def package(stamp):
            data = io.BytesIO()
            with zipfile.ZipFile(data, "w") as archive:
                if stamp is not None:
                    archive.writestr("2dog-native-inputs.txt", stamp)
            return data.getvalue()
        check_published_natives.verify(package("new"), "new")
        for stamp in (None, "old"):
            with self.subTest(stamp=stamp), self.assertRaises(ValueError):
                check_published_natives.verify(package(stamp), "new")

    def test_managed_poe_edits_do_not_invalidate_native_builds(self):
        props = "<Project><EmscriptenVersion>3.1.56</EmscriptenVersion></Project>"
        poe = '[tool.poe.tasks.build-godot]\ncmd = "python build-godot.py"\n'
        baseline = self.identity(props, poe=poe)
        self.assertEqual(baseline, self.identity(props, poe=poe + '[tool.poe.tasks.build]\ncmd = "pack differently"\n'))
        self.assertNotEqual(baseline, self.identity(props, poe=poe.replace('build-godot.py', 'other-native-builder.py')))
        self.assertNotEqual(baseline, self.identity(props, poe=poe + '[tool.poe.executor]\ntype = "uv"\nlocked = true\n'))


class ReleaseGateTests(unittest.TestCase):
    def test_release_includes_precision_specific_project_packages(self):
        managed, _ = release_packages.expected_packages()
        for project in ROOT.glob("twodog*/*.csproj"):
            package_id = ET.fromstring(project.read_text()).findtext(".//PackageId", "")
            if "$(TwoDogPackageSuffix)" not in package_id:
                continue
            for precision in ("single", "double"):
                result = subprocess.run(["dotnet", "msbuild", str(project), "-nologo",
                    f"-p:TwoDogPrecision={precision}", "-getProperty:PackageId"],
                    capture_output=True, text=True, timeout=60)
                self.assertEqual(0, result.returncode, result.stdout + result.stderr)
                self.assertIn(result.stdout.strip().lower(), managed)

    def feed(self, root, line="4.8.0"):
        managed, native = release_packages.expected_packages()
        for name in managed | native:
            if line == "4.7.2" and ".net11" in name:
                continue
            version = f"{line}.200-beta3" if name in managed else f"{line}.199"
            with zipfile.ZipFile(root / f"{name}.{version}.nupkg", "w") as archive:
                archive.writestr("package.nuspec", f"<package><metadata><id>{name}</id><version>{version}</version></metadata></package>")
        for precision in ("single", "double"):
            (root / f"native-build-{precision}.json").write_text(json.dumps(dict(
                precision=precision, identity="a" * 64, tag="godot-" + "a" * 64 + ("-double" if precision == "double" else ""))))

    def test_net10_only_release_feed(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            self.feed(root, line="4.7.2")
            files = release_packages.validate(root, "v4.7.2.200-beta3")
            self.assertIn("2dog.browser-wasm.threads.release.net10.double.4.7.2.199.nupkg", files)

    def test_older_manifests(self):
        _, old = release_packages.expected_packages(split_web=False)
        _, current = release_packages.expected_packages()
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            self.feed(root)
            files = release_packages.validate(root, "v4.8.0.200-beta3")
            for name in current - old:
                asset = f"{name}.4.8.0.199.nupkg"
                (root / asset).unlink()
                del files[asset]
            for package in root.glob("2dog.gdscript.*.nupkg"):
                package.unlink()
                del files[package.name]
            release_packages.validate(root, "v4.8.0.200-beta3", dict(tag="v4.8.0.200-beta3", files=files))
            with self.assertRaisesRegex(ValueError, "Incomplete release"):
                release_packages.validate(root, "v4.8.0.200-beta3")

    def test_release_requires_both_precisions_and_all_integrations(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            self.feed(root)
            files = release_packages.validate(root, "v4.8.0.200-beta3")
            manifest = dict(tag="v4.8.0.200-beta3", files=files)
            release_packages.validate(root, manifest["tag"], manifest)
            path = root / "2dog.xunit.4.8.0.200-beta3.nupkg"
            original = path.read_bytes()
            path.unlink()
            with self.assertRaisesRegex(ValueError, "Incomplete release"):
                release_packages.validate(root, manifest["tag"])
            path.write_bytes(original + b"changed bytes")
            with self.assertRaisesRegex(ValueError, "differ from"):
                release_packages.validate(root, manifest["tag"], manifest)

    def test_production_gate_requires_the_latest_gate_attempts_to_pass(self):
        manifest = dict(run_id="42", run_attempt="2", commit="source", tag="v4.7.2.205")
        source = dict(head_sha="source", head_branch=manifest["tag"], path=".github/workflows/ci.yml",
                      run_attempt=3, status="completed", conclusion="success")
        for gate in ("iOS Release Smoke / Test iOS Simulator", "Release Gate"):
            for conclusion in ("success", None, "failure", "skipped"):
                others = [{"name": name, "conclusion": "success", "run_attempt": 3}
                          for name in ("iOS Release Smoke / Test iOS Simulator", "Release Gate") if name != gate]
                pages = [{"jobs": [{"name": gate, "conclusion": conclusion, "run_attempt": 3},
                                    {"name": gate, "conclusion": "success", "run_attempt": 2}, *others]}]
                with self.subTest(gate=gate, conclusion=conclusion), patch.object(release_packages.subprocess, "check_output",
                        side_effect=[json.dumps(source), json.dumps(pages)]) as command:
                    if conclusion == "success":
                        release_packages.require_passed_run(manifest, "outfox/2dog")
                    else:
                        with self.assertRaisesRegex(ValueError, "promotion is blocked"):
                            release_packages.require_passed_run(manifest, "outfox/2dog")
                    self.assertIn("repos/outfox/2dog/actions/runs/42/jobs?filter=all&per_page=30", command.call_args.args[0])

    def test_production_gate_requires_the_staged_run_to_finish_green(self):
        manifest = dict(run_id="42", run_attempt="2", commit="source", tag="v4.7.2.205")
        pages = [{"jobs": [{"name": name, "conclusion": "success", "run_attempt": 2} for name in release_packages.PROMOTION_GATES]}]
        for status, conclusion, attempt in (("in_progress", None, 2), ("completed", "failure", 2), ("completed", "cancelled", 2),
                                             ("completed", "success", 1)):
            source = dict(head_sha="source", head_branch=manifest["tag"], path=".github/workflows/ci.yml",
                          run_attempt=attempt, status=status, conclusion=conclusion)
            with self.subTest(status=status, conclusion=conclusion, attempt=attempt), patch.object(
                    release_packages.subprocess, "check_output", side_effect=[json.dumps(source), json.dumps(pages)]):
                with self.assertRaisesRegex(ValueError, "promotion is blocked"):
                    release_packages.require_passed_run(manifest, "outfox/2dog")

    def test_production_gate_rejects_a_different_tag_on_the_same_commit(self):
        manifest = dict(run_id="42", run_attempt="1", commit="source", tag="v4.7.2.205")
        source = dict(head_sha="source", head_branch="v4.8.0.205-beta3", path=".github/workflows/ci.yml")
        with patch.object(release_packages.subprocess, "check_output", return_value=json.dumps(source)):
            with self.assertRaisesRegex(ValueError, "does not identify the source CI run"):
                release_packages.require_passed_run(manifest, "outfox/2dog")

    def test_ios_download_uses_staged_package_and_sdk_checksums(self):
        for corrupt in (False, True):
            with self.subTest(corrupt=corrupt), tempfile.TemporaryDirectory() as directory:
                root = Path(directory)
                source, workspace = root / "source", root / "workspace"
                source.mkdir()
                workspace.mkdir()
                (workspace / "packages").mkdir()
                shutil.copyfile(ROOT / "packages/.gitkeep", workspace / "packages/.gitkeep")
                self.feed(source)
                sdk = root / "godotsharp-nupkgs.zip"
                with zipfile.ZipFile(sdk, "w") as archive:
                    archive.writestr("Godot.NET.Sdk.4.8.0-beta.3.nupkg", b"pinned fork SDK")
                path = source / "native-build-double.json"
                native = json.loads(path.read_text())
                native["assets"] = {sdk.name: release_packages.sha256(sdk)}
                path.write_text(json.dumps(native))
                manifest = dict(tag="v4.8.0.200-beta3", files=release_packages.validate(source, "v4.8.0.200-beta3"))
                (source / "release-manifest.json").write_text(json.dumps(manifest))

                def download(command, **kwargs):
                    destination = Path(command[command.index("--dir") + 1])
                    destination.mkdir(exist_ok=True)
                    patterns = [command[i + 1] for i, value in enumerate(command) if value == "--pattern"]
                    for path in (*source.iterdir(), sdk):
                        if any(fnmatch.fnmatch(path.name, pattern) for pattern in patterns):
                            shutil.copyfile(path, destination / path.name)
                    if corrupt and "release-manifest.json" in patterns:
                        target = next(destination.glob("2dog.engine.double*.nupkg"))
                        target.write_bytes(target.read_bytes() + b"wrong attempt")

                previous = Path.cwd()
                try:
                    os.chdir(workspace)
                    with patch.object(release_packages.subprocess, "run", side_effect=download):
                        if corrupt:
                            with self.assertRaisesRegex(ValueError, "checksum mismatch"):
                                release_packages.ios_inputs(Path("packages"), manifest["tag"], "outfox/2dog")
                            self.assertFalse(Path("godot").exists())
                        else:
                            release_packages.ios_inputs(Path("packages"), manifest["tag"], "outfox/2dog")
                            self.assertEqual(2, len(list(Path("packages").glob("2dog.gdscript.*.nupkg"))))
                            self.assertEqual(b"pinned fork SDK", Path("godot/bin/GodotSharp/Tools/nupkgs/Godot.NET.Sdk.4.8.0-beta.3.nupkg").read_bytes())
                finally:
                    os.chdir(previous)


if __name__ == "__main__":
    unittest.main()
