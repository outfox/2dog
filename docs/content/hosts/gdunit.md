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

Run these commands from your Godot project directory:

```bash
dnx 2dog add --gdunit
dotnet test --project MyGame.gdunit
```

If your root `global.json` doesn't select [Microsoft.Testing.Platform](/testing/#test-runners), run `dotnet test` from
`MyGame.gdunit/` instead.

Write suites using
[GdUnit's official documentation](https://godot-gdunit-labs.github.io/gdUnit4/latest/),
and see [Testing with GdUnit](/testing/gdunit) for 2dog execution details. See
[GdUnit Configuration](/configuration/gdunit).
