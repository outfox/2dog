---
title: xUnit Test Discovery Crash
description: "Godot values in xUnit MemberData can crash the test host during discovery - the affected Godot types and the workarounds."
tagline: "Test host crashing during discovery? Learn how to fix it."
---

# xUnit Test Discovery Crash with Godot Types

Returning Godot values from xUnit `[MemberData]` can crash the test host during discovery ([issue #16](https://github.com/outfox/2dog/issues/16)):

```csharp
public static IEnumerable<object[]> Paths = [[new NodePath("/root")]];

[Theory]
[MemberData(nameof(Paths))]
public void CanLogNodePath(NodePath path) => GD.Print(path);
```

xUnit enumerates member data before fixtures run, so `libgodot` has not started yet and constructors that call native code fail.

## Workarounds

### 1. Pass Primitive Values (Recommended)

Pass primitive C# values in `[MemberData]` and construct the Godot type inside the test body after the fixture has started. This preserves one test explorer entry per data row:

```csharp
public static IEnumerable<object[]> Paths = [["/root"], ["/root/Main"]];

[Theory]
[MemberData(nameof(Paths))]
public void CanLogNodePath(string value)
{
    var path = new NodePath(value);
    GD.Print(path);
}
```

### 2. Disable Discovery Enumeration

If you must yield Godot values directly, defer enumeration until execution time:

```csharp
[Theory]
[MemberData(nameof(Paths), DisableDiscoveryEnumeration = true)]
public void CanLogNodePath(NodePath path) => GD.Print(path);
```

The test explorer then shows a single theory entry instead of individual rows.

## Affected Types

Any GodotSharp type whose constructor calls native code – including `NodePath`, `StringName`, `Rid`, `GodotObject` subclasses, and some math types. Primitive C# types (strings, numbers, booleans, and their arrays) are safe during discovery.
