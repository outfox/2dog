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

Run these commands from your Godot project directory:

```bash
dnx 2dog add --xunit
dotnet test --project MyGame.xunit
```

Start with `MyGame.xunit/BasicTests.cs`, then follow
[Testing with xUnit](/testing/xunit) to write tests. Older `.tests` or
custom-named test hosts keep working with their existing paths. See
[xUnit Configuration](/configuration/xunit).
