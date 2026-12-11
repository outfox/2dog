---
title: xUnit
description: "Add an xUnit test project alongside your Godot game."
tagline: "Learn how to test your Godot game with xUnit."
keywords: "Godot xUnit, Godot C# unit testing"
---

# xUnit

The xUnit host is a .NET test project that runs your game in a real Godot
engine. It defaults to a headless fixture; rendering fixtures are also
available.

::: info It's what we use!
**⤜outfox⤏** tests primarily on xUnit in production. *It slaps*!
:::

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
