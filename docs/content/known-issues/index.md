---
title: Known Issues
description: "Current 2dog limitations and their workarounds: one Godot instance per load context, xUnit discovery crashes with Godot types, GD.Print visibility in tests, and spaced project names breaking publish."
tagline: "Found a problem? See the known issues and how to work around them."
---

# Known Issues

2dog is early-stage software. These pages track current limitations and their workarounds:

- **[Single Godot Instance](/known-issues/single-instance):** one instance per assembly load context at a time; sequential restart is supported and isolated concurrent hosting is experimental.
- **[xUnit Test Discovery](/known-issues/xunit-discovery):** Godot types in `[MemberData]` crash discovery because the engine has not started yet.
- **[GD.Print in Tests](/known-issues/gd-print-output):** `GD.Print` output is hidden by default under `dotnet test`.
- **[Spaced Project Names](/known-issues/spaced-project-names):** whitespace in the game's .NET name causes `dotnet publish` to silently drop its NuGet dependencies (upstream .NET SDK bug); `dnx 2dog add --rename` fixes it.

Found an unlisted issue? [Open an issue on GitHub](https://github.com/outfox/2dog/issues).
