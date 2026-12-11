---
title: GdUnit
description: "Run GDScript GdUnit suites through a .NET test host with embedded Godot."
tagline: "Learn how to run your GdUnit suites with dotnet test."
keywords: "GdUnit4, GDScript unit testing, Godot unit testing"
---

# GdUnit

The GdUnit host is a .NET test executable that runs GDScript suites in a private
copy of your game with embedded Godot and Microsoft.Testing.Platform (MTP). It
supports pure GDScript projects and scenes with C# components.

![Illus. Moritz Voss: a white anthro dog in a hacker hoodie and their robot dog sniffing the ground](../img/2dog-investigation.png)

Run these commands from your Godot project directory:

```bash
dnx 2dog add --gdunit
dotnet test --project MyGame.gdunit
```

If your root `global.json` does not select MTP, run `dotnet test` from
`MyGame.gdunit/` instead.

Write suites using
[GdUnit's official documentation](https://godot-gdunit-labs.github.io/gdUnit4/latest/),
and see [Testing with GdUnit](/testing/gdunit) for 2dog execution details. See
[GdUnit Configuration](/configuration/gdunit).
