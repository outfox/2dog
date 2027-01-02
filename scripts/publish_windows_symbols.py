"""Publish the Windows Debug PDBs for a validated release feed in SymSrv layout."""
from concurrent.futures import ThreadPoolExecutor
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import uuid
import zipfile

from scripts.release_packages import sha256

ARCHIVE = "libgodot-win-x64-debug-symbols.zip"
PDB = "libgodot-debug.pdb"
DLL = "runtimes/win-x64/native/libgodot-debug.dll"


def symbol_tag(pdb, package, pdbutil):
    summary = subprocess.check_output([pdbutil, "dump", "-summary", str(pdb)], text=True)
    fields = dict(re.findall(r"^\s*(GUID|Age):\s*(\S+)", summary, re.MULTILINE))
    guid = uuid.UUID(fields["GUID"])
    age = int(fields["Age"])
    # The DLL's CodeView record must request this exact GUID, age and basename.
    record = b"RSDS" + guid.bytes_le + age.to_bytes(4, "little") + PDB.encode() + b"\0"
    with zipfile.ZipFile(package) as archive:
        if record not in archive.read(DLL):
            raise ValueError(f"{PDB} does not match {package.name}")
    return f"{PDB}/{guid.hex.upper()}{age:x}"


def release(repo, tag):
    result = subprocess.run(["gh", "release", "view", tag, "--repo", repo, "--json", "isDraft,assets"],
                            capture_output=True, text=True)
    if result.returncode and result.stderr.strip() == "release not found":
        return None
    if result.returncode:
        raise RuntimeError(f"Cannot inspect {tag}: {result.stderr}")
    return json.loads(result.stdout)


def publish(repo, commit, tag, pdb, native):
    digest = "sha256:" + sha256(pdb)
    current = release(repo, tag)
    if current is None:
        subprocess.run(["gh", "release", "create", tag, "--repo", repo, "--target", commit,
                        "--draft", "--prerelease", "--latest=false",
                        "--title", f"Windows Debug symbols ({native['precision']}) {tag}",
                        "--notes", f"SymSrv symbols for `{native['tag']}`. Godot commit `{native['godot']}`."], check=True)
        current = release(repo, tag)
    # Resume an interrupted upload, but never replace published symbols.
    if current["isDraft"] and not current["assets"]:
        subprocess.run(["gh", "release", "upload", tag, str(pdb), "--repo", repo], check=True)
        current = release(repo, tag)
    if not any(a["name"] == PDB and a.get("digest") == digest for a in current["assets"]):
        raise ValueError(f"Missing or conflicting PDB for {tag}")
    if current["isDraft"]:
        subprocess.run(["gh", "release", "edit", tag, "--repo", repo,
                        "--draft=false", "--prerelease", "--latest=false"], check=True)
    print(f"Verified Windows symbols: {tag}/{PDB}")


def _prepare_precision(feed, repo, pdbutil, root, precision, suffix):
    native = json.loads((feed / f"native-build-{precision}.json").read_text())
    package, = feed.glob(f"2dog.win-x64.debug{suffix}.[0-9]*.nupkg")
    directory = root / precision
    directory.mkdir()
    subprocess.run(["gh", "release", "download", native["tag"], "--repo", repo,
                    "--pattern", ARCHIVE, "--dir", str(directory)], check=True)
    path = directory / ARCHIVE
    if sha256(path) != native["assets"][ARCHIVE]:
        raise ValueError(f"Windows symbol archive checksum mismatch for {native['tag']}")
    with zipfile.ZipFile(path) as archive:
        pdb = Path(archive.extract(PDB, directory))
    return symbol_tag(pdb, package, pdbutil), pdb, native


def publish_symbols(feed, repo, commit, pdbutil):
    # Verify both precisions before publishing either, while keeping downloads and uploads concurrent.
    with tempfile.TemporaryDirectory() as directory, ThreadPoolExecutor(max_workers=2) as pool:
        root = Path(directory)
        prepared = [future.result() for future in [
            pool.submit(_prepare_precision, feed, repo, pdbutil, root, precision, suffix)
            for precision, suffix in (("single", ""), ("double", ".double"))
        ]]
        for future in [pool.submit(publish, repo, commit, tag, pdb, native) for tag, pdb, native in prepared]:
            future.result()


if __name__ == "__main__":
    publish_symbols(Path(sys.argv[1]), os.environ["GITHUB_REPOSITORY"], os.environ["GITHUB_SHA"], sys.argv[2])
