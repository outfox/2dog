---
title: Integrating Custom Godot Forks
description: "Merge your Godot fork into 2dog, build matching engine and C# packages, and configure NuGet to use them locally."
tagline: "Bring your Godot fork to 2dog and make sure your game runs it."
keywords: "Godot fork, custom Godot engine, libgodot, local NuGet packages"
---

# Integrating Custom Godot Forks

If your game uses a custom Godot fork, you can still use 2dog – you just need to fork 2dog, too.

The doggo will happily build your custom binaries!

## Prerequisites and checkout {#prerequisites-checkout}

Install your platform's [Godot build tools](https://docs.godotengine.org/en/stable/engine_details/development/compiling/index.html)
and the .NET SDK pinned in [`global.json`](https://github.com/outfox/2dog/tree/HEAD/global.json).
The build scripts use [uv](https://docs.astral.sh/uv/getting-started/installation/),
[Nushell](https://www.nushell.sh/) and Git LFS. Desktop builds target
Windows x64, Linux x64 and macOS ARM64.

On Windows, enable Developer Mode and also enable Git symlinks before cloning.
The command `git config --global core.symlinks true` changes that default
for your user account.

Clone 2dog with its submodules so you get the engine patches that allow
.NET to host Godot.

```bash
git clone --recursive https://github.com/outfox/2dog
cd 2dog
git lfs pull
```

## Merge your engine changes

Create a branch at the pinned `godot/` commit and merge your engine
changes into it. Replacing the whole submodule would lose the hosting
patches. Substitute your fork's URL and branch in the commands below.

```bash
git -C godot switch -c my-2dog-fork
git -C godot remote add my-fork https://github.com/YOUR-ACCOUNT/godot.git
git -C godot fetch my-fork
git -C godot merge my-fork/my-fork-branch
```

Compare `godot/version.py` with `GodotVersion` in the outer
[`Directory.Build.props`](https://github.com/outfox/2dog/tree/HEAD/Directory.Build.props).
If they differ, run `uv run --locked poe sync-versions`.

To share the result, push the merged branch to your engine fork. In
your 2dog fork, update `.gitmodules` and the submodule pointer.

## Give the packages a distinct version {#version-build-packages}

A local build uses the unpublished revision `950` by default. To recognize
your packages in a restore log, set `TwoDogBuildSuffix` in the outer
`Directory.Build.props`. Put it in the first property group, before MSBuild
calculates the package versions.

```xml
<TwoDogBuildSuffix>myfork.1</TwoDogBuildSuffix>
```

MSBuild calculates the managed and native revisions separately before
adding the suffix. The suffix leaves the Godot SDK version unchanged.
For a single MSBuild invocation, you can pass `-p:TwoDogBuildSuffix=myfork.1`.

If you prefer numbered builds, leave the suffix unset and increase
`TwoDogLocalRevision` each time, for example to `951`.

### Build the engine and bindings

Run this in the 2dog checkout. Build on each operating system you plan
to ship. Packages for other desktop systems are empty placeholders so
that a local restore can succeed.

```bash
uv run --locked poe build-all
```

The build produces the editor, Mono glue, C# assemblies and all three
`libgodot` variants for your platform. Check both local NuGet feeds
before switching back to your game.

| Directory | Contents |
| --- | --- |
| `2dog/packages/` | `2dog`, `2dog.engine`, bindings, integrations, and native packages |
| `2dog/godot/bin/GodotSharp/Tools/nupkgs/` | `Godot.NET.Sdk`, `Godot.SourceGenerators`, and GodotSharp packages |

## Configure local feeds in your game

In the game directory, create or update `nuget.config`. Replace the
example paths with your local feeds.

[Package source mapping](https://learn.microsoft.com/en-us/nuget/consume-packages/package-source-mapping)
selects the feeds for your fork. A separate `globalPackagesFolder` keeps
NuGet from reusing public packages already in its cache.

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

Add `.packages-local-fork/` to `.gitignore`. If NuGet still uses another
cache, check whether `NUGET_PACKAGES` or `RestorePackagesPath` overrides
the directory you set.

## Add hosts and pin exact versions {#add-hosts-pin-exact-versions}

For a new host, run the tool from your 2dog checkout with the game
directory as your working directory. This uses the versions you just
built. The ordinary `dnx 2dog` command runs a [published tool](/cli/pinning).

```bash
dotnet run --project /absolute/path/to/2dog/twodog -- add --generic
```

Choose other [host flags](/dnx-2dog#host-flags) as needed.

For existing hosts, get the versions from your 2dog checkout. Run this
in the checkout root with the same build properties you used to pack.

```bash
dotnet msbuild twodog/twodog.csproj -getProperty:TwoDogVersion,NativesVersion,GodotVersion
```

Copy the values into the game's `Directory.Build.props`. The property
names differ between the two projects.

| MSBuild output | Property in the game |
| --- | --- |
| `TwoDogVersion` | `TwoDogVersion` |
| `NativesVersion` | `TwoDogNativesVersion` |
| `GodotVersion` | `TwoDogGodotVersion` |

Use exact version ranges in the game, its hosts and any libraries that
reference Godot. Put `[$(TwoDogVersion)]` on each managed `2dog.*` package
and `[$(TwoDogNativesVersion)]` on explicit native references.

In `MyGame.csproj`, set the version after `Godot.NET.Sdk/` in the
`Sdk` attribute to the `GodotVersion` value.

## Check which build the game loads {#verify-iterate}

From the game directory, restore the packages, check their versions
and launch the generic host.

```bash
dotnet restore --force-evaluate
dotnet list MyGame.2dog package --include-transitive
dotnet run --project MyGame.2dog --no-restore -- --verbose
```

Check the source in `.packages-local-fork/<id>/<version>/.nupkg.metadata`.
It should point to the local feed. Compare the startup banner's Godot
commit with the output of this command.

```bash
git -C /absolute/path/to/2dog/godot rev-parse --short HEAD
```

### Rebuild after a change

Bump the suffix or local revision before rebuilding so NuGet sees the new
package. In the 2dog checkout, choose the build that fits your change.

| Change | Command |
| --- | --- |
| C++ implementation with no exposed API changes | `uv run --locked poe build-local` |
| Exposed classes, methods or C# bindings | `uv run --locked poe build-all` |
| Repackage existing native outputs | `uv run --locked poe build` |

## Troubleshooting fork builds

### The game still uses an older engine

Check the feed paths and package metadata first. If you reused a version,
remove the affected package directories from both `2dog/.packages/` and
the game's `.packages-local-fork/`, then restore. `--force-evaluate`
doesn't remove extracted packages. `--no-restore` skips resolution.

### A custom method is missing

Compare the startup hash with your fork's commit. For missing native
method bindings, rebuild the native and managed packages together with
`build-all`. Editor methods also need the [editor variant](/build-variants#editor-variants).

```bash
dotnet run --project MyGame.2dog -c Editor -- --editor
```

### A GDExtension fails to load

Check library paths in `.gdextension`, the target architecture and the
native dependencies that shipped with the extension.

If the log says `Attempt to get non-existent interface function`, Godot
already loaded the extension. Check that the merge includes the required
API and rebuild the extension for the same fork and precision.

See the [2dog README](https://github.com/outfox/2dog#readme) for additional
source build instructions.
