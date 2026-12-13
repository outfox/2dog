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

Run these commands from your Godot project directory (or
`dnx 2dog new MyGame --nunit` for a new project):

```bash
dnx 2dog add --nunit
dotnet test --project MyGame.nunit
```

Start with `MyGame.nunit/BasicTests.cs`, then follow
[Testing with NUnit](/testing/nunit) to write tests. See
[NUnit Configuration](/configuration/nunit).
