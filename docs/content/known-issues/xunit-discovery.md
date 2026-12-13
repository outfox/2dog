---
title: xUnit Test Discovery Crash
description: "Godot values in xUnit MemberData can crash the test host during discovery - the affected Godot types and the workarounds."
tagline: "Test host crashing during discovery? Learn how to fix it."
---

# xUnit Test Discovery Crash with Godot Types

If xUnit crashes while listing tests, check your `[MemberData]` sources.
Pass plain C# values such as strings or numbers and create Godot objects
inside the test, after the fixture starts the engine.

## Pass a path as a string {#workarounds}

In a [test class with a Godot fixture](/testing/xunit#your-first-test),
pass a string for each path. Test Explorer can list each row separately
because it doesn't need to construct a `NodePath` to read the data.

```csharp
public static IEnumerable<object[]> Paths = [["/root"], ["/root/Main"]];

[Theory]
[MemberData(nameof(Paths))]
public void CanLogNodePath(string value)
{
    using var path = new NodePath(value);
    GD.Print(path);
}
```

## Defer enumeration until the test runs {#_2-disable-discovery-enumeration}

xUnit normally reads the rows before it starts fixtures. Constructing a
`NodePath` at that point can call native code before Godot is ready and
[crash discovery](https://github.com/outfox/2dog/issues/16).

If your data source has to return Godot objects, create them lazily and
defer enumeration until execution.

```csharp
public static IEnumerable<object[]> Paths()
{
    yield return [new NodePath("/root")];
}

[Theory]
[MemberData(nameof(Paths), DisableDiscoveryEnumeration = true)]
public void CanLogNodePath(NodePath path) => GD.Print(path);
```

The test explorer then shows a single theory entry instead of individual rows.

## Affected Types

Avoid constructors that call native code during discovery. Examples
include `NodePath`, `StringName` and subclasses of `GodotObject`.
Check any `Rid` or math type you construct for native calls too.

Strings, numbers, booleans and arrays of those values are safe to pass.
