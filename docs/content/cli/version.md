---
title: 2dog version
description: "Check the CLI's package versions against releases on nuget.org."
tagline: "See which engine and bindings the 2dog tool uses."
---

# `2dog version`

Run `dnx 2dog version` to see the tool version and the package versions
it uses for setup. The tool checks nuget.org for updates and waits up to
2.5 seconds for a response.

To see which versions your game uses, check the
[shared package properties](/configuration#packages-and-versions) in
`Directory.Build.props`. They can differ from the tool's versions.

With a global install, `2dog --version` also works. Under `dnx`,
`--version` selects [which tool to run](/cli/pinning#print-the-version).

For machine-readable output, use [`--json`](/dnx-2dog#output).

## Output

```text
2dog :2dog-version:  https://2dog.dev

tool + packages  :2dog-version:  ✅
    2dog, 2dog.engine, 2dog.gdscript, 2dog.avalonia, 2dog.blazor, 2dog.qt,
    2dog.maui, 2dog.ios, 2dog.xunit, 2dog.nunit, 2dog.gdunit, 2dog.repl
native binaries  :natives-version:  ✅
    2dog.win-x64, 2dog.linux-x64, 2dog.osx-arm64, 2dog.browser-wasm,
    2dog.android, 2dog.android-arm64, 2dog.android-x64, 2dog.ios-arm64,
    2dog.iossimulator-arm64, 2dog.tools
GodotSharp       :2dog-version:  ✅
    2dog.godotsharp, 2dog.godotsharp.editor
```

| Mark | Meaning |
|------|---------|
| ✅ (`ok` when redirected) | Latest release |
| 🔄 (`new`) | Newer release available |
| none | nuget.org unreachable |

The tool compares stable releases by default. If you're running a
Godot prerelease, it checks for newer builds of that Godot version,
including other prereleases.

## Examples

```bash
dnx 2dog version
dnx 2dog version --json
```
