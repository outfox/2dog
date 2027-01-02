# Workflows and CI scripts

These rules add to the root `AGENTS.md` for `.github/workflows/` and `.github/scripts/`.

## Workflows

- `natives.yml` builds the natives of main's line as soon as main changes their inputs, so release tags reuse them.
  Other lines are optional: only a manual dispatch builds theirs, from `poe release --ci --line` trees
  (`build-natives.yml` `ref`), pushed with the workflow token (which starts no CI) and deleted afterwards; otherwise
  that line's tag run builds them. Its `paths` mirror `BUILD_INPUTS` in `scripts/native_inputs.py`, minus
  `Directory.Build.props` (release commits).
  Tag runs never see each other's `actions/cache` entries: Linux native builds keep their SCons caches on per-job
  sticky disks (Blacksmith has none on Windows or macOS), and Windows/macOS tag runs restore the caches natives.yml
  saves on main (main's line only: another line's tag run builds cold there).
- `ci.yml` reuses `godot-<input-fingerprint>` and `godot-<input-fingerprint>-double` native releases or builds missing natives through
  `build-natives.yml`, then packs and tests both precisions on three OSes in Debug/Release/Editor and runs smoke jobs. `v*` tags
  also deploy to NuGet. CI runs on pull requests, `v*` tags, `ci/**` branch pushes and manual dispatch.
  PRs must originate in `outfox/2dog`; the base repository check alone also matches fork PRs.
  PRs that only touch root Markdown or `AGENTS.md` files skip it. Docs changes run the CLI documentation contracts.
  `scripts/native_inputs.py` owns the committed native build/package inputs. Release counters and labels are excluded.
  Only Poe's native entry point and global settings affect the native build identity; full pack recipes affect package stamps.
  Native releases are immutable: force builds may validate them, never replace published assets. Publish through a draft
  and keep old identities available to release tags and imported packages. Staging verifies the manifest's ZIP checksums.
  `release.nu` compares package fingerprints before reusing NativesRevision; payload packages carry that stamp too.
  Non-release CI packages use `ci.<run-id>` suffixes, stable across retries. `pull-packages` records their actual ref and suffix for
  local restore; never infer whether a run built a tag from its head_branch name alone.
  Pack exports per-precision attempts for Android sticky input checks. A repack invalidates its old snapshot; a consumer
  retry keeps the successful pack's attempt. Artifact producers overwrite their run-scoped uploads on retries.
- Each OS/configuration pair is its own test job in a fresh workspace, so no configuration relies on files
  another one built. Do not merge configurations back into one job: together they exceed the job timeout.
- The test matrix is priced by runner: macOS minutes cost 5x Windows and 10x Linux. The matrix covers all
  three OSes, all three configurations (Debug/Release/Editor), and both precisions orthogonally without
  repeating every combination: Linux runs Debug single (+ Avalonia once), Release double, Editor single;
  Windows runs Debug single (+ 95% REPL coverage) and Editor double (plus Windows Rendering Release single);
  macOS runs Debug single and Release double (+ windowed fixture).
  CLI tests marked `Precision=Independent` run once per OS in Debug single; unmarked precision/native tests
  stay in both precisions. Windows Debug single excludes `FullyQualifiedName~Repl` from its ordinary pass
  and runs that exact selection under the 95% coverage gate. Keep native-state collections serialized.
- `test-contracts` runs independently after pack, covering all three OSes and both precisions (`linux-x64`
  and `osx-arm64` single, `win-x64` double + GDExtension shutdown). Keep `Test Contracts` in both reuse family
  lists and the release gate.
  Preserve the harness's cancellation, cleanup and source-isolation assertions and subprocess deadlines.
- Desktop publish and editor lifecycle checks use the normal renderer settings. `webgpu-desktop` alone
  runs the native WebGPU pixels, restart and shader-contract checks, once per supported OS in single precision.
  Its one double cell (Linux, not on 4.7) runs only the far-origin pixels and the restart, for Forward+ and Mobile.
  Its Linux host also verifies the engine's ignored-X11-event fallback, which prevents libX11 cookie cleanup crashes.
  Keep it in the revision-bump family list and the release gate.
- The native build runs the real C++ shader compiler regressions once, against the single-precision,
  non-threaded Web debug archive. Source-level WebGPU checks run where the submodule source is checked out.
  Precision-independent package and browser-script checks run once rather than in every precision/AOT cell.
- `web-smoke` runs Web, WebXR, threaded Web and Blazor orthogonally across precision and framework (`net10.0`
  single, `net11.0` double on 4.8+ / `net10.0` on 4.7) with `-p:Official=true` against the packed NuGet packages;
  release tags add two representative AOT cells (`webmt` single and `blazor` double). Its single `checks` cell
  runs MSBuild contracts and browser diagnostics. Portable showcase cells select
  Compatibility before publishing. The WebGPU image tests use the shipped single-precision packages,
  including the threaded payload on supported lines (published in parallel). Keep single-precision Blazor WebGPU
  restart coverage independent; the non-AOT double Blazor cell also runs it, off the 4.7 line.
  Pin Chrome through `actions/setup-chrome` and use its `CHROME` environment variable in every browser probe.
  The image's Chrome 151 intermittently crashes threaded Wasm; Chrome 157 passed 64 identical Blacksmith probes.
  WebGPU canvases in Linux Chrome need `--use-gl=angle --use-angle=swiftshader` next to SwiftShader Vulkan, or the
  swap chain cannot be allocated and the device is destroyed. Read a piped smoke's status from `PIPESTATUS`, not `$?`.
  `check-natives` warms the versioned Linux browser disk; consumers mount it read-only. macOS uses its tool cache.
- `webgpu-browser-build` publishes the single-precision image-test bundle after pack, plus a double cell (not on
  4.7) whose single-threaded net10 bundle runs only the far-origin image test; `webgpu-browser`
  consumes both without waiting for Web Smoke. The browser job gates the release and requires the bundle job to
  succeed.
- Android Smoke uses one APK per precision/variant matrix cell. `android-prepare` warms the SDK and a clean
  emulator snapshot in parallel with packing; consumers mount SDK/snapshot disks with `commit: false` and
  use `-no-snapshot-save`. Keep both jobs in the `Android Smoke` family; the matrix gates the release.
  Stop the ADB server in an always-run step before sticky disk teardown; its executable keeps the SDK disk busy.
  Pack fills a scoped Android input disk and uploads the same content as a fallback.
  Always commit the producer disk: Sticky Disk's on-change mode checks usage, so same-size replacements can be lost.
  Consumers must verify its run/attempt/commit/precision before use; reset mismatched inputs before downloading
  the matching artifact.
  Its native hashes come from the original build outputs; check packaged libraries against those hashes
  before using them as the APK inspection reference, so a packaging mistake cannot validate itself.
  Never persist bin/obj or test-modified emulator state. Clear mutable 2dog/fork SDK packages from the
  NuGet disk before restore, preserving third-party dependencies. Concurrent cache commits may lose cache
  additions, so a miss must remain a correct cold build.
- NuGet publishing uses four concurrent pushes; any failure blocks the release. Packing remains ordered
  within each precision because the managed packages consume the freshly packed platform/binding packages.
  `test-build-configuration` runs source/fixture checks independently of pack; `test-binding-packages` validates
  both precisions after pack, alongside consumers. Both gate the release even on revision-only tags and belong
  in both reuse family lists. Binding checks download the matching fork SDK only, rather than all of godot-bin.
  Upload NuGet artifacts with compression disabled because their payloads are already compressed.
- Consumers that need both managed GodotSharp/SDK outputs and NuGet packages use `actions/download-ci-inputs`
  to download them concurrently and move them into `godot/` and `packages/`, merging directories created by
  source checks. Require both artifacts before staging either.
  `godot-bin-*` carries only managed GodotSharp assemblies, the fork SDK feed, and source generators (native
  desktop libraries come from `runtime-packages-*`). Web jobs opt into `web: true`, which adds the browser
  packages and the tiny JS library folder for helper tests; MAUI jobs use `mobile: true` for the full feed.
  Require all selected artifacts before moving any files. Preserve the complete desktop dependency closure even
  on jobs for a single OS.
  The `maui-pack` job installs its pinned SDK into a private root through `actions/setup-maui-dotnet`, packs
  `2dog.ios` and `2dog.maui`, uploads `nuget-packages-maui`, and builds the Windows and Android MAUI showcases
  in one job so the ~2.5 min workload install runs once. Do not cache that root: it is 5.5 GB, and caches
  saved by pull request or tag runs are not shared with other refs.
- iOS device/Simulator arm64 archives build in both precisions through `build-natives.yml`; release completeness
  and staging must require all four archives. Pack uploads scoped iOS inputs on non-PR runs (iOS smoke skips PRs).
  The Windows `maui-pack` job packs the precision-neutral iOS host and all MAUI TFMs and builds the Windows and
  Android MAUI showcases. Keep `MAUI Pack and Builds` in the release gate. Its .NET SDK/workload pins must match
  the Xcode selected by `ios-smoke.yml`. Two `iOS Smoke` Debug cells cover pixels and MAUI; keep that family in
  reuse and release gates. They skip pull requests (too slow) and run on tags, `ci/**` pushes and manual
  dispatches. The independent `iOS Release Smoke` job covers double Release/Mono AOT (`--no-llvm`) on tags.
  It starts after staging, downloads and verifies the staged package bytes, and runs alongside test-feed upload.
  Production promotion requires the latest attempt of this job and of `Release Gate` in the staged run to pass. A retry is valid only because
  it tests the immutable staged packages and matching fork SDK, rather than newly repacked artifacts. Device signing
  stays with the app developer; CI publishes native packages and downloadable Simulator apps.
  Simulator first boot and app testing have separate time budgets; keep installation bounded and always
  shut down the created device, including after boot/test failure, without letting that cleanup fail the job.
  Preserve both boot and app logs.
- `main` can build every Godot line from one tree. The tree is one line (4.8 today): the `godot` gitlink, the
  `.gitmodules` branch, the version fields, the `Godot.NET.Sdk` pins and the `project.godot` feature tags.
  `godot-lines.json` lists the other lines' fork branch and commit (4.7). They are optional: built and released only
  on request. `nu scripts/release.nu --line 4.7` builds that line from the same commit: with `--sync` it turns the
  working tree into it, with `--ci` it pushes that tree as the branch `ci/4.7/<commit>` (CI runs on it; delete the
  branch afterwards). `--lines 4.7` releases it; a release without `--lines` tags only the tree's line. A line's
  release commit is tagged but stays off `main`, and its `NativesRevision` is read from its latest release tag.
- Code that needs a newer Godot's API goes behind `#if GODOT4_8_OR_GREATER` (set from `GodotVersion` in
  `Directory.Build.props`); everything else should compile against every line. No run on `main` checks the other
  lines, so run `poe release --ci --line 4.7` before releasing 4.7.
- `.gitmodules` names the fork branch of the line in the tree (`2dog-4.8`) and `godot-lines.json` those of the other
  lines; CI fails when the godot pin is not on it, so push the fork branch before the 2dog commit that bumps a pin.
- `scripts/release.nu` is the normal release path from `main`: it computes
  `GodotVersion`, the committed `Godot.NET.Sdk` pins and feature tags (from `godot/version.py`), `TwoDogRevision` (next after every
  `v*` tag), `NativesRevision` (kept while the native inputs match that release's tag) and `TwoDogPrerelease` (Godot's
  numbered status such as `beta2`, else the branch label `dev`, `beta` or `rc`: the labels the tool treats as official), tags
  the pinned godot commit in the fork (`2dog-v<version>`), signs the commit and atomically pushes branch + tag. Only the tag
  push triggers release CI. `release.yml` runs the same script from GitHub (inputs: dry run, line) with the built-in token, so it cannot push
  the release commit to a protected `main`: there, release locally. It dispatches
  `ci.yml` on the tag, because tags pushed with `GITHUB_TOKEN` start no workflows.
  After a godot submodule bump that changes `version.py` (beta2 -> beta3), run `release.nu --sync` and commit its
  changes with the bump: packages bake the committed versions in. CI's first job runs the same sync and fails fast
  when it changes anything.
  When the tag's parent passed CI and the tag only bumps the revision and label, the tag run skips the test,
  desktop and Android jobs. The tag run's `deploy` job only stages, as soon as `pack` and `maui-pack` finish so
  manual testing can start from the test feed: a GitHub prerelease with every package (notes start at the line's
  previous tag), then a `publish.yml` dispatch to int.nugettest.org. The no-op `release-gate` job carries the test
  verdicts that used to gate staging (keep its `needs`/`if` in step with the jobs that gate the release). Promotion
  (`poe promote <tag>...`, `publish.yml` with `feed=nuget`) requires the staged run to have completed successfully
  and its `Release Gate` and `iOS Release Smoke` jobs to have passed: a skipped job does not fail a run.
  `publish.yml` (also the nuget.org promotion) must stay a dispatched
  top-level workflow: both feeds' Trusted Publishing policies name it. `android.yml` runs Android build and
  package tests on every pull request, unfiltered, so it can be a required check (a path-filtered workflow that is
  skipped never reports); `docs.yml` builds the documentation site.
- `.github/scripts/find-tested-run.sh` matches a release tag's parent with a successful run on the same content (the tree
  without root Markdown and `AGENTS.md` files; `docs/` counts, because tool tests read it). Keep the tag step's
  family list in step with the job names, and never ignore files a test reads. Manual dispatches always run in full.
- Keep the `github.repository == 'outfox/2dog'` gate on jobs that build, test or release.
- The .NET 10 SDK that jobs install next to global.json's SDK is pinned (`dotnet-version: 10.0.405`): offline test
  feeds need the exact net10.0 packs that SDK asks for (`TargetingPackVersion` for net10.0 in its
  `Microsoft.NETCoreSdk.BundledVersions.props`, 10.0.16 for 11.0.101). Bump both together. `build-natives.yml` keeps
  `10.0.x`: it restores online, and editing it rebuilds every native.
- Poe owns the ordered pack recipes and source/browser checks; CI calls those same tasks. Use `UV_LOCKED=1` in CI.
  global.json pins the SDK. Its top-level workloadVersion is read by `poe install-workloads` and the private MAUI setup;
  do not move it under sdk: that makes ordinary desktop builds demand installed workload manifests.
- Downstream jobs must tolerate skipped `build-natives` with explicit
  `!cancelled() && needs.<job>.result == 'success'` gates; implicit `success()` skips them transitively.
- New Linux jobs run on `blacksmith-4vcpu-ubuntu-2404`. Do not change an existing job's runner size; the
  maintainer sizes runners from usage stats. Matrix jobs keep `${{ matrix.runner }}`.
- Blacksmith runs the jobs that set the workflow's duration: pack, the Debug test jobs, web and Android
  smoke. Jobs that finish well before them (Release/Editor tests, macOS Release excepted, desktop and tool
  smoke) run on GitHub-hosted runners, which are free for this public repository but take about twice as long.

## Scripts

- After changing `scripts/release.nu`, run `uv run python -m unittest discover -s tests/releasing -v`
  with Nushell installed; the Test Build Configuration job runs it too.
- `test-with-watchdog.sh <Config> [idle-seconds] [budget-seconds]` runs `dotnet test` under a hang watchdog
  that dumps the test processes. It sets `TWODOG_GODOT_LOG_DIR` to `twodog.tests/TestResults/godot-<Config>`,
  so failed runs upload Godot's native logs with the test results. `TWODOG_TEST_FILTER` adds a `--filter`.
- After changing the web or Blazor smoke scripts, run `node --test .github/scripts/*.test.mjs`.
- Test helper variables: `TWODOG_CDP_DEBUG=1` logs CDP traffic in the browser smoke waiter;
  `TWODOG_TEST_VULKAN_LOADER` (set by `setup-windows-software-rendering.ps1`) copies a Vulkan loader beside
  the Windows NUnit rendering host; `TWODOG_TEST_RESTORE_PACKAGES` overrides the Android package tests'
  restore cache; `TWODOG_WEB_TARGETS` overrides the targets file the side-module export tests read.

## Checking runs

- A green run can hide skipped jobs: confirm that the test jobs ran, e.g. with `gh run view <run-id>`.
- Read every page of jobs when reusing a run; native build matrices can fill the first 100 results.
