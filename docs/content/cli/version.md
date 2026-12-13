---
title: 2dog version
description: "Reference for 2dog version: print the tool version and every package a setup references, checked against nuget.org."
tagline: "Learn how to check your 2dog versions against the latest on nuget.org."
---

# `2dog version`

Run `dnx 2dog version` to see the tool version and the package versions
it uses for setup. The tool checks nuget.org for updates and waits up to
2.5 seconds for a response.

With a global install, `2dog --version` also works. Under `dnx`,
`--version` selects [which tool to run](/cli/pinning#print-the-version).

```bash
2dog version
```

Also accepts the [global and output options](/dnx-2dog#global-options).

## Output

```text
2dog :2dog-version:  https://2dog.dev

tool + packages  :2dog-version: ✅  2dog, 2dog.engine, 2dog.avalonia, 2dog.blazor, 2dog.qt, 2dog.maui, 2dog.ios, 2dog.xunit, 2dog.nunit, 2dog.gdunit, 2dog.repl
native binaries  :natives-version: ✅  2dog.win-x64, 2dog.linux-x64, 2dog.osx-arm64, 2dog.browser-wasm, 2dog.android, 2dog.android-arm64, 2dog.android-x64, 2dog.ios-arm64, 2dog.iossimulator-arm64, 2dog.tools
GodotSharp       :2dog-version: ✅  2dog.godotsharp, 2dog.godotsharp.editor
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
