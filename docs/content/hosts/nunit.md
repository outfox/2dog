---
title: NUnit
description: "Add an NUnit test project alongside your Godot game."
tagline: "Learn how to test your Godot game with NUnit."
keywords: "Godot NUnit, Godot C# unit testing"
---

# NUnit

Use NUnit to start a fresh Godot engine for each C# test fixture. Run
headless tests on Windows, Linux or macOS. For tests that open a window,
use Windows or Linux, or [xUnit](/hosts/xunit) on macOS.

![Illus. Moritz Voss: a white anthro dog in a hacker hoodie and their robot dog sniffing the ground](../img/2dog-investigation.png)

From the folder containing `project.godot`, add the host once and run
the generated tests.

```bash
dnx 2dog add --nunit
dotnet test --project MyGame.nunit
```

Open `MyGame.nunit/BasicTests.cs` and find `MainScene_CanBeInstantiated`.
It loads the main scene and checks that its root joins the scene tree.
If the test is skipped, check whether you set a main scene in Godot.

To start a new game with NUnit, run `dnx 2dog new MyGame --nunit` in the
parent directory. See [Testing with NUnit](/testing/nunit) to add a test
and [NUnit Configuration](/configuration/nunit) for coverage settings.
