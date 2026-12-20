---
title: 2dog version
description: "Check which packages the 2dog CLI uses and whether NuGet has newer releases."
tagline: "Compare the tool's versions with the ones in your game."
---

# `2dog version`

Run `dnx 2dog version` to see which versions of the tool, native engine
and GodotSharp bindings 2dog uses to set up a project.

Your game may use different versions. Check the [package properties](/configuration#packages-and-versions)
in its `Directory.Build.props` before running [`2dog update`](/cli/update).

```bash
dnx 2dog version
dnx 2dog version --json
```

With a global install, you can also run `2dog --version`. Under `dnx`,
`--version` [selects the tool version](/cli/pinning#print-the-version).

## Read the update check

The tool waits up to 2.5 seconds for nuget.org. Use `--plain` or redirect
the output to see text labels in place of icons.

| Terminal icon | Text label | Meaning |
| --- | --- | --- |
| Check mark | `ok` | NuGet has no newer release. |
| Circular arrows | `new` | A newer release is available. |
| None | None | The tool couldn't compare versions. |

By default, 2dog checks stable releases. If you use a Godot prerelease,
it looks for newer builds of that Godot version, including prereleases.
Use [`--json`](/dnx-2dog#output) to read the result in a script.
