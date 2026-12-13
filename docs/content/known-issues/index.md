---
title: Known Issues
description: "Current 2dog limitations and their workarounds: one Godot instance per load context, xUnit discovery crashes with Godot types, GD.Print visibility in tests, and spaced project names breaking publish."
tagline: "Found a problem? See the known issues and how to work around them."
---

# Known Issues

Find the symptom that matches your project. For a failed build or restore,
start with [Troubleshooting](/troubleshooting).

| Symptom | What to try |
| --- | --- |
| The published game can't find a NuGet assembly | [Check for spaces in the project name](./spaced-project-names) |
| Starting a second engine throws an exception | [Finish shutting down the first engine](./single-instance) |
| xUnit crashes before running any tests | [Move Godot objects out of test data](./xunit-discovery) |
| `dotnet test` hides `GD.Print` messages | [Run the test host directly](./gd-print-output) |

[Report a different issue on GitHub](https://github.com/outfox/2dog/issues).
