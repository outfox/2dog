"""Pack 2dog native and managed packages in parallel dependency tiers."""
import argparse
from concurrent.futures import ThreadPoolExecutor, as_completed
import os
from pathlib import Path
import re
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[1]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from scripts.dotnet_build import get_job_limit
from scripts import native_inputs


def dotnet_command(args, job_limit):
    command = ["dotnet", *args]
    environment = os.environ.copy()
    if job_limit is not None:
        limit = job_limit
        for argument in args:
            explicit = re.fullmatch(r"[-/](?:m|maxcpucount):(\d+)", argument, re.IGNORECASE)
            if explicit:
                limit = min(limit, int(explicit.group(1)))
        command.append(f"-maxcpucount:{limit}")
        environment["DOTNET_PROCESSOR_COUNT"] = str(limit)
    return command, environment


def run_step(label, args, job_limit):
    command, environment = dotnet_command(args, job_limit)
    result = subprocess.run(
        command, cwd=ROOT, env=environment, text=True,
        stdout=subprocess.PIPE, stderr=subprocess.STDOUT, encoding="utf-8", errors="replace",
    )
    return label, result.returncode, result.stdout


def run_tier(tasks, job_limit):
    if len(tasks) == 1:
        label, args = tasks[0]
        command, environment = dotnet_command(args, job_limit)
        print(f"==> {label}", flush=True)
        code = subprocess.call(command, cwd=ROOT, env=environment)
        if code != 0:
            raise SystemExit(code)
        return

    workers = min(len(tasks), job_limit) if job_limit is not None else len(tasks)
    per_task = max(1, job_limit // workers) if job_limit is not None else None
    print(f"==> Packing in parallel: {', '.join(label for label, _ in tasks)}", flush=True)
    failures = []
    in_ci = os.environ.get("GITHUB_ACTIONS") == "true"
    with ThreadPoolExecutor(max_workers=workers) as pool:
        futures = {pool.submit(run_step, label, args, per_task): label for label, args in tasks}
        for future in as_completed(futures):
            label, code, output = future.result()
            if code != 0:
                failures.append((label, code, output))
            elif in_ci:
                body = output if not output or output.endswith("\n") else output + "\n"
                print(f"::group::{label}\n{body}::endgroup::", flush=True)
            else:
                print(f"  ok: {label}", flush=True)
                for line in output.splitlines():
                    if ": warning " in line.lower():
                        print(f"    {line}", flush=True)
    if failures:
        for label, code, output in failures:
            print(f"\n--- FAILED: {label} (exit {code}) ---\n{output}", file=sys.stderr, flush=True)
        raise SystemExit(failures[0][1])


def stamp_properties():
    # Compute once instead of spawning git + uv/python inside every one of the 40 platform projects.
    godot_commit = native_inputs.git("rev-parse", "HEAD:godot", root=ROOT).decode().strip()
    package_hash = native_inputs.fingerprint(kind="package", root=ROOT)
    return [f"-p:GodotSubmoduleCommit={godot_commit}", f"-p:TwoDogNativeInputsHash={package_hash}"]


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--platforms", action="store_true", help="Pack all platform packages alongside managed packages")
    parser.add_argument("--no-restore-tests", action="store_true", help="Skip restoring 2dog.tests.slnf afterwards")
    parser.add_argument("--engine-configs", action="store_true", help="Also compile Debug and Editor twodog.engine configurations")
    args, extra = parser.parse_known_args(argv)
    if extra and extra[0] == "--":
        extra = extra[1:]

    try:
        job_limit = get_job_limit()
    except ValueError as error:
        print(error, file=sys.stderr)
        return 2

    # Ensure NuGet local package source exists before parallel restores race to create it.
    (ROOT / "godot/bin/GodotSharp/Tools/nupkgs").mkdir(parents=True, exist_ok=True)
    (ROOT / "packages").mkdir(parents=True, exist_ok=True)

    # Tier 1: independent roots (platforms + core bindings + CLI + templates).
    tier1 = []
    if args.platforms:
        tier1.append(("platforms", ["pack", "platforms", "-p:ForcePackAllPlatforms=true", *stamp_properties(), *extra]))
    tier1.extend([
        ("twodog.godotsharp", ["pack", "twodog.godotsharp", *extra]),
        ("twodog", ["pack", "twodog", *extra]),
        ("twodog.templates", ["pack", "twodog.templates", *extra]),
    ])
    run_tier(tier1, job_limit)

    # Tier 2: packages that depend on Tier 1 only (no shared ProjectReferences).
    tier2 = [
        ("twodog.godotsharp.editor", ["pack", "twodog.godotsharp.editor", *extra]),
        ("twodog.gdscript", ["pack", "twodog.gdscript", *extra]),
        ("twodog.engine", ["pack", "twodog.engine", *extra]),
    ]
    run_tier(tier2, job_limit)

    # Tier 3: integrations (single MSBuild graph deduplicates twodog.engine ProjectReference cleanly).
    run_tier([("integrations", ["pack", "build/integrations.slnf", *extra])], job_limit)
    if args.engine_configs:
        # Release was already compiled by Tier 2 pack; validate Debug and Editor without touching assets.
        run_tier([
            ("twodog.engine (Debug)", ["build", "twodog.engine", "-c", "Debug", "--no-restore", *extra]),
            ("twodog.engine (Editor)", ["build", "twodog.engine", "-c", "Editor", "--no-restore", *extra]),
        ], job_limit)

    if not args.no_restore_tests:
        run_tier([("restore 2dog.tests.slnf", ["restore", "2dog.tests.slnf", *extra])], job_limit)

    return 0


if __name__ == "__main__":
    sys.exit(main())
