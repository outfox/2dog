---
title: GdUnit
description: "Run GDScript GdUnit suites through a .NET test host with embedded Godot."
tagline: "Learn how to run your GdUnit suites with dotnet test."
keywords: "GdUnit4, GDScript unit testing, Godot unit testing"
---

# GdUnit

Run GDScript suites from your .NET solution without changing your game's
import cache. GdUnit runs in a private copy of the project and supports
both pure GDScript games and scenes with C# components.

![Illus. Moritz Voss: a white anthro dog in a hacker hoodie and their robot dog sniffing the ground](../img/2dog-investigation.png)

The host includes GdUnit. If your project already contains
`addons/gdUnit4`, the host will reject the duplicate. For a project
without that add-on, run these commands next to `project.godot`.

```bash
dnx 2dog add --gdunit
dotnet test --project MyGame.gdunit
```

The generated suite in `MyGame.gdunit/tests/example_test.gd` checks that
`21 * 2` equals `42`. Put your own suites in the same folder or
[change the test roots](/configuration/gdunit).

If your root `global.json` doesn't select
[Microsoft.Testing.Platform](/testing/#test-runners), run `dotnet test`
inside `MyGame.gdunit/`.

See [GdUnit's documentation](https://godot-gdunit-labs.github.io/gdUnit4/latest/)
for writing suites and [Testing with GdUnit](/testing/gdunit) to run a
single test.
