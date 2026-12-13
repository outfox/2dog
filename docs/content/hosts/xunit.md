---
title: xUnit
description: "Add an xUnit test project alongside your Godot game."
tagline: "Learn how to test your Godot game with xUnit."
keywords: "Godot xUnit, Godot C# unit testing"
---

# xUnit

Use xUnit to run C# tests against Godot. A collection shares one engine
across test classes. The generated tests run without a window. Choose a
rendering fixture for tests that need a display, including on macOS.

![Illus. Moritz Voss: a white anthro dog in a hacker hoodie and their robot dog sniffing the ground](../img/2dog-investigation.png)

From the folder containing `project.godot`, add the host once and run
the generated tests.

```bash
dnx 2dog add --xunit
dotnet test --project MyGame.xunit
```

Open `MyGame.xunit/BasicTests.cs` and find `MainScene_CanBeInstantiated`.
It loads the main scene and checks that its root joins the scene tree.
If the test is skipped, check whether you set a main scene in Godot.

If you already have a `.tests` folder or chose another host name, use that
name in the command. See [Testing with xUnit](/testing/xunit) to add a test
and [xUnit Configuration](/configuration/xunit) for coverage settings.
