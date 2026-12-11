---
title: Integrating Custom Godot Forks
description: "Merge your Godot fork into 2dog, build matching engine and C# packages, and configure NuGet to use them locally."
tagline: "Bring your Godot fork to 2dog and make sure your game runs it."
keywords: "Godot fork, custom Godot engine, libgodot, local NuGet packages"
---

# Integrating Custom Godot Forks

If your game uses a custom Godot fork, you can still use 2dog – you just need to fork 2dog, too.

2dog hosts load the engine from native NuGet packages, so installing your fork's editor or export templates does not change the runtime engine. Instead, merge your fork into 2dog's `godot/` submodule, build the native libraries and C# bindings, and point your game's NuGet configuration at the local feeds.

## Prerequisites & Checkout

Install [uv](https://docs.astral.sh/uv/getting-started/installation/), [Nushell](https://www.nushell.sh/), Git LFS, the .NET SDK pinned in [`global.json`](https://github.com/outfox/2dog/tree/HEAD/global.json), and your platform's [Godot build prerequisites](https://docs.godotengine.org/en/stable/engine_details/development/compiling/index.html). Desktop builds target Windows x64, Linux x64, and macOS ARM64.

On Windows, enable Developer Mode and `git config --global core.symlinks true` before cloning. Then clone with submodules (see the [2dog README](https://github.com/outfox/2dog#readme) for full source-build details):

```bash
git clone --recursive https://github.com/outfox/2dog
cd 2dog
git lfs pull
```

## Merge Your Engine Changes

Start from the `godot/` submodule commit pinned by 2dog – it carries the `libgodot` patches that let .NET host the engine. Branch from it and merge your fork rather than replacing the submodule:

```bash
git -C godot switch -c my-2dog-fork
git -C godot remote add my-fork https://github.com/YOUR-ACCOUNT/godot.git
git -C godot fetch my-fork
git -C godot merge my-fork/my-fork-branch
```

Keep `GodotVersion` in the outer [`Directory.Build.props`](https://github.com/outfox/2dog/tree/HEAD/Directory.Build.props) aligned with `godot/version.py` (run `uv run --locked poe sync-versions` if needed). When sharing the fork, push the merged engine branch to your Godot fork and update `.gitmodules` and the submodule pointer in your 2dog fork.

## Version & Build Packages

By default, a local 2dog checkout builds at `TwoDogLocalRevision` (`950`, never published). To give fork packages distinct, named versions instead, set `TwoDogBuildSuffix` in the outer `Directory.Build.props` (or pass `-p:TwoDogBuildSuffix=myfork.1`):

```xml
<TwoDogBuildSuffix>myfork.1</TwoDogBuildSuffix>
```

Setting `TwoDogBuildSuffix` opts out of revision `950` and appends the suffix to both `TwoDogVersion` and `NativesVersion` (leaving `GodotVersion` at the engine SDK version). Alternatively, keep local revisions and bump `TwoDogLocalRevision` (for example, `-p:TwoDogLocalRevision=951`) between rebuilds.

Run a full build from `2dog/`:

```bash
uv run --locked poe build-all
```

This builds the editor, Mono glue, C# assemblies, `libgodot` (`editor`/`debug`/`release`) for the host OS, and packs the NuGet feeds:

| Directory | Contents |
| --- | --- |
| `2dog/packages/` | `2dog`, `2dog.engine`, bindings, integrations, and native packages |
| `2dog/godot/bin/GodotSharp/Tools/nupkgs/` | `Godot.NET.Sdk`, `Godot.SourceGenerators`, and GodotSharp packages |

::: warning Unbuilt platforms get empty stubs
`build-all` builds native libraries only for the current OS and packs empty stubs for other desktop platforms so local restore succeeds. Build matching natives on every OS you intend to ship.
:::

## Configure Local Feeds in Your Game

Use [package source mapping](https://learn.microsoft.com/en-us/nuget/consume-packages/package-source-mapping) and a dedicated `globalPackagesFolder` in your **game's root** `nuget.config` so NuGet cannot fall back to nuget.org or reuse cached public packages:

```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <config>
    <add key="globalPackagesFolder" value=".packages-local-fork/" />
  </config>
  <packageSources>
    <clear />
    <add key="2dog Packages (local)" value="/absolute/path/to/2dog/packages/" />
    <add key="Godot Packages (local)" value="/absolute/path/to/2dog/godot/bin/GodotSharp/Tools/nupkgs/" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" protocolVersion="3" />
  </packageSources>
  <packageSourceMapping>
    <clear />
    <packageSource key="2dog Packages (local)">
      <package pattern="2dog" />
      <package pattern="2dog.*" />
    </packageSource>
    <packageSource key="Godot Packages (local)">
      <package pattern="Godot.*" />
      <package pattern="GodotSharp*" />
    </packageSource>
    <packageSource key="nuget.org">
      <package pattern="*" />
    </packageSource>
  </packageSourceMapping>
</configuration>
```

Add `.packages-local-fork/` to `.gitignore`, and check for `NUGET_PACKAGES` or `RestorePackagesPath` overrides if NuGet still reads another cache.

## Add Hosts & Pin Exact Versions

To scaffold hosts carrying your checkout's package versions, run the CLI from your 2dog checkout inside the **game's root** (rather than `dnx 2dog`, which runs a published tool; see [version pinning](/cli/pinning)):

```bash
dotnet run --project /absolute/path/to/2dog/twodog -- add --generic
```

Use `--gdunit`, `--xunit`, or other [host flags](/dnx-2dog#host-flags) as needed. For existing hosts, update the **game's** `Directory.Build.props` to match the versions emitted into `2dog/packages/` (for example):

```xml
<PropertyGroup Label="2dog">
  <TwoDogVersion>:2dog-version:-myfork.1</TwoDogVersion>
  <TwoDogNativesVersion>:natives-version:-myfork.1</TwoDogNativesVersion>
  <TwoDogGodotVersion>:godot-version:</TwoDogGodotVersion>
</PropertyGroup>
```

Pin every `2dog.*` `PackageReference` across the game, hosts, and Godot libraries with exact `[$(TwoDogVersion)]` brackets (and `[$(TwoDogNativesVersion)]` for explicit native references), and keep `Sdk="Godot.NET.Sdk/:godot-version:"` in `MyGame.csproj` aligned with the local Godot feed.

## Verify & Iterate

From the game's root:

```bash
dotnet restore --force-evaluate
dotnet list MyGame.2dog package --include-transitive
dotnet run --project MyGame.2dog --no-restore -- --verbose
```

Confirm `.nupkg.metadata` under `.packages-local-fork/<id>/<version>/` points to your local feed, and match the startup banner's Godot commit hash against `git -C /absolute/path/to/2dog/godot rev-parse --short HEAD`.

For incremental C++ changes that do not alter exposed APIs or bindings, rebuild from `2dog/` with:

```bash
uv run --locked poe build-local
```

Run `uv run --locked poe build-all` whenever exposed classes, methods, or C# bindings change, or `uv run --locked poe build` to repack existing native outputs. Bump `TwoDogBuildSuffix` or `TwoDogLocalRevision` before rebuilding; if you reuse a version, delete the affected package directories from both `2dog/.packages/` and `.packages-local-fork/` before restoring (`--force-evaluate` does not evict extracted packages).

## Troubleshooting Fork Builds

- **Missing custom GDScript or GDExtension APIs:** verify the resolved packages and startup commit hash. Errors like `Attempt to get non-existent interface function` mean the extension loaded, but the running engine lacks that API – check the merge and rebuild extensions for the same fork and precision.
- **Missing native method binds (including editor methods):** ensure natives and managed bindings came from the same `build-all`. Editor APIs also require the [Editor variant](/build-variants#editor-variants) (`dotnet run --project MyGame.2dog -c Editor -- --editor`).
- **Stale behavior after restore:** check effective `nuget.config` paths and evict extracted cache entries before restoring; `--no-restore` will not fix wrong packages.
- **GDExtension fails to load:** check `.gdextension` paths, target architecture, and bundled native dependencies. If an error already reached the extension's initialization function, the binary loaded fine – debug the API mismatch instead of loader/framework paths.
