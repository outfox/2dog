---
title: Pinning
description: "Run a specific 2dog CLI release and control which package versions your game uses."
tagline: "Set a specific tool version or update your game."
---

# Pinning a tool version

To run a particular CLI release, add `@<version>` to the tool name.
Your game's package versions live separately in `Directory.Build.props`.
Running a version check won't change those files.

## Run a specific tool version

Check your project with the selected release and preview an update.
`dnx` downloads the tool if it's missing from the local cache.

```bash
dnx 2dog@:2dog-version: doctor
dnx 2dog@:2dog-version: update --dry-run
```

Remove `--dry-run` to apply the [update](/cli/update). To downgrade,
select an older release. Tools released before downgrade support may
refuse to change projects that use newer packages.

## Godot prereleases

By default, `dnx 2dog` runs the latest stable release. For a Godot beta
or release candidate, include the full suffix when pinning the tool.

On a prerelease, `doctor` and `update` offer later builds for the same
Godot version, including its final release. They skip previews for the
next Godot version.

## Print the version

To confirm which release `dnx` selected, run the `version` command.

```bash
dnx 2dog@:2dog-version: version
```

With `dnx`, the `--version` option selects the tool package.
Use [`2dog version`](/cli/version) to display version details.
A global install also accepts `2dog --version`.

## Keep the project's package versions

Look for the `2dog` property group in `Directory.Build.props`. Host
projects use `$(TwoDogVersion)` for managed packages. This excerpt shows
just that property.

```xml
<Project>
  <PropertyGroup Label="2dog">
    <TwoDogVersion>:2dog-version:</TwoDogVersion>
  </PropertyGroup>
</Project>
```

Keep the other version properties in the file when editing it by hand.

`2dog update` writes the running tool's versions to this file.
`2dog add` can raise an existing version block but won't lower it.
To use the same tool on another machine, include `@<version>` in the
command there too.
