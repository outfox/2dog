---
title: 2dog version
description: "Reference for 2dog version: print the tool version and every package a setup references, checked against nuget.org."
tagline: "Learn how to check your 2dog versions against the latest on nuget.org."
---

# `2dog version`

Prints the tool version and every package a setup references, checked against nuget.org (2.5 s timeout). Equivalent to `2dog --version` when installed globally; under `dnx`, use `dnx 2dog version` because `dnx` consumes `--version` itself (see [Pinning](/cli/pinning#print-the-version)).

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

Checks compare against stable releases unless the running tool targets a Godot prerelease (such as `4.8.0.156-beta2`), in which case any newer build for that Godot version counts.

## Examples

```bash
dnx 2dog version
dnx 2dog version --json
```
