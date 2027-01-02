import json
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest
from unittest.mock import patch
import uuid
import zipfile

from scripts import publish_windows_symbols as symbols


class WindowsSymbolTests(unittest.TestCase):
    def setUp(self):
        work = tempfile.TemporaryDirectory()
        self.addCleanup(work.cleanup)
        self.root = Path(work.name)
        self.pdb = self.root / symbols.PDB
        self.pdb.write_bytes(b"debug info")
        self.asset = dict(name=symbols.PDB, digest="sha256:" + symbols.sha256(self.pdb))
        self.native = dict(tag="godot-abc", godot="abc", precision="single")

    def test_both_packages_use_their_own_pdb_and_symsrv_key(self):
        def download(args, **kwargs):
            self.assertEqual(["gh", "release", "download"], args[:3])
            shutil.copyfile(self.root / args[3], Path(args[-1]) / symbols.ARCHIVE)

        expected = set()
        summaries = {}
        for precision, suffix in (("single", ""), ("double", ".double")):
            guid = uuid.uuid4()
            summaries[precision] = f"  Age: 1\n  GUID: {{{guid}}}\n"
            expected.add(f"libgodot-debug.pdb/{guid.hex.upper()}1")
            native = self.root / f"godot-{precision}"
            with zipfile.ZipFile(native, "w") as archive:
                archive.writestr(symbols.PDB, precision)
            metadata = dict(precision=precision, tag=native.name, assets={symbols.ARCHIVE: symbols.sha256(native)})
            (self.root / f"native-build-{precision}.json").write_text(json.dumps(metadata))
            with zipfile.ZipFile(self.root / f"2dog.win-x64.debug{suffix}.1.2.3.nupkg", "w") as package:
                package.writestr(symbols.DLL, b"RSDS" + guid.bytes_le + b"\x01\0\0\0libgodot-debug.pdb\0")

        swapped = {"single": summaries["double"], "double": summaries["single"]}

        def dump_summary(args, **kwargs):
            return summaries[Path(args[-1]).read_text()]

        def dump_swapped(args, **kwargs):
            return swapped[Path(args[-1]).read_text()]

        with patch.object(subprocess, "run", side_effect=download), patch.object(
                subprocess, "check_output", side_effect=dump_summary) as dump, patch.object(symbols, "publish") as publish:
            symbols.publish_symbols(self.root, "outfox/2dog", "commit", "llvm-pdbutil")
            self.assertEqual(expected, {call.args[2] for call in publish.call_args_list})
            dump.side_effect = dump_swapped
            with self.assertRaisesRegex(ValueError, "does not match"):
                symbols.publish_symbols(self.root, "outfox/2dog", "commit", "llvm-pdbutil")
            dump.side_effect = dump_summary
            (self.root / "godot-single").write_bytes(b"changed")
            with self.assertRaisesRegex(ValueError, "checksum mismatch"):
                symbols.publish_symbols(self.root, "outfox/2dog", "commit", "llvm-pdbutil")
            self.assertEqual(2, publish.call_count)

    def test_publish_only_after_verified_draft_upload(self):
        empty = dict(isDraft=True, assets=[])
        ready = dict(isDraft=True, assets=[self.asset])
        with patch.object(symbols, "release", side_effect=[None, empty, ready]), patch.object(subprocess, "run") as run:
            symbols.publish("outfox/2dog", "commit", "tag", self.pdb, self.native)
            create, upload, edit = [call.args[0] for call in run.call_args_list]
            self.assertEqual(["create", "upload", "edit"], [create[2], upload[2], edit[2]])
            self.assertIn("--draft", create)
            self.assertIn(str(self.pdb), upload)
            for flag in ("--draft=false", "--prerelease", "--latest=false"):
                self.assertIn(flag, edit)

    def test_retry_resumes_verified_draft_and_never_replaces_public_assets(self):
        with patch.object(symbols, "release") as view, patch.object(subprocess, "run") as run:
            view.return_value = dict(isDraft=True, assets=[self.asset])
            symbols.publish("repo", "commit", "tag", self.pdb, self.native)
            run.assert_called_once()
            self.assertEqual("edit", run.call_args.args[0][2])
            run.reset_mock()
            view.return_value = dict(isDraft=False, assets=[self.asset])
            symbols.publish("repo", "commit", "tag", self.pdb, self.native)
            for assets in ([], [dict(self.asset, digest="sha256:wrong")]):
                view.return_value = dict(isDraft=False, assets=assets)
                with self.assertRaisesRegex(ValueError, "conflicting PDB"):
                    symbols.publish("repo", "commit", "tag", self.pdb, self.native)
            run.assert_not_called()

    def test_lookup_error_is_not_a_missing_release(self):
        result = subprocess.CompletedProcess([], 1, stderr="release not found\n")
        with patch.object(subprocess, "run", return_value=result):
            self.assertIsNone(symbols.release("repo", "tag"))
            result.stderr = "HTTP 403"
            with self.assertRaisesRegex(RuntimeError, "403"):
                symbols.release("repo", "tag")
