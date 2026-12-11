---
title: Pinning
description: "Choose which version of the 2dog tool to run and keep your project's package versions fixed."
tagline: "Learn how to pin the 2dog tool and keep your package versions steady."
---

# Pinning a tool version

`2dog` pins your project's package versions in `Directory.Build.props`. Independently, you can choose which version of the `2dog` CLI to run with `dnx`.

## Run a specific tool version

Append `@<version>` after `2dog` (if not cached locally, `dnx` downloads it):

```bash
dnx 2dog@:2dog-version: doctor
dnx 2dog@:2dog-version: update --dry-run
```

Remove `--dry-run` to apply the update. To downgrade a project, pin an older tool release (older releases that predate downgrade support may refuse when they detect newer packages). See [`2dog update`](/cli/update) for details.

## Godot prereleases

`dnx 2dog` runs the latest stable release. Prereleases for Godot betas and release candidates carry Godot's suffix (for example, `4.8.0.156-beta2`) and can be pinned with `@`. Their `doctor` and `update` stay on that Godot line – offering later prereleases and its final release, never previews for the next Godot version.

## Print the version

Use the `version` subcommand under `dnx`:

```bash
dnx 2dog@:2dog-version: version
```

`dnx` consumes `--version <version>` itself to choose which tool package version to run; use `2dog version` to print version details (when installed globally, `2dog --version` is equivalent). See [`2dog version`](/cli/version) for the output format.

## Keep the project's package versions

Projects store shared package versions in `Directory.Build.props` and reference `$(TwoDogVersion)` (and sibling properties) in host `.csproj` files:

```xml
<Project>
  <PropertyGroup Label="2dog">
    <TwoDogVersion>:2dog-version:</TwoDogVersion>
  </PropertyGroup>
</Project>
```

Keep the other version properties in your file; you can edit them manually. `2dog update` rewrites these values to the running tool's versions, and `2dog add` also raises an existing version block to match (never lowers it). `Directory.Build.props` does not control which tool version `dnx` runs – use `@<version>` for that.
