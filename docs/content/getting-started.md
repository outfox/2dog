---
title: Getting Started
description: "Publish a Godot C# or GDScript game for the web and play it in a local browser."
tagline: "Take your Godot game for a walk in the browser."
keywords: "embed Godot in .NET, Godot C# web export"
---

# Getting Started

To play your Godot game in a browser, add a [Web host](/hosts/web)
and publish it with the .NET SDK. The host is the .NET app that runs
your game. Your C# scripts run in the browser alongside Godot.

![Lucky walks Dogbot on a leash.](img/2dog-walkies-big.png)
*Lucky and Dogbot by [Diego Rago](https://diegorago.com).*

## Play your game in a browser {#from-stock-godot-to-the-browser}

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download) and open
a terminal in the folder containing `project.godot`. You can start with
a C# or GDScript project, or [create a new game](#squirrel).

::: tip Publish your first web build
1. **ADD**

   Add the Web host once. If 2dog offers to install the `wasm-tools`
   workload, accept it. You'll need it to publish.

   ```bash
   dnx 2dog add --web
   ```

2. **PUBLISH**

   Use the host folder name that 2dog prints in place of `MyGame.web`.

   ```bash
   dotnet publish MyGame.web
   ```

3. **DONE**

   Your game and `index.html` are in `dist/MyGame.web/`. Start a local
   server from the same terminal.

   ```bash
   dnx dotnet-serve -- -d dist/MyGame.web
   ```
:::

Open the URL that `dotnet-serve` prints. You should see your main scene.
Leave the server running while you edit. After changing a scene or
script, publish again from a second terminal and refresh the page.
Press **Ctrl+C** in the server terminal when you're done.

To [put your game online](/hosts/web#publish-it), upload the contents of
`dist/MyGame.web/` to a static web host.

## Keep working in Godot {#developing}

Open `project.godot` in the official
[Godot :godot-version: .NET editor](https://godotengine.org/download).
You can still use **Export** in the **Project** menu for standard Godot
builds. To see [C# tooltips in the Inspector](/configuration/new-tricks/inspector-docs),
open the project with 2dog's [Editor host](/hosts/editor).

### Open the solution in your IDE {#editing-importing}

Open the `.slnx` file next to `project.godot`. If 2dog converted an existing
`.sln`, it saved a `.sln.old` backup first. Each [host](/hosts/) appears
as a separate project in the solution. When you build a host, MSBuild
[imports changed resources](/import-tool) automatically.

## Start a new desktop game with tests {#squirrel}

From the parent folder, create a game with a desktop host and an xUnit
test project. The desktop packages support Windows x64, Linux x64 and
macOS on Apple silicon.

```bash
dnx 2dog new MyGame --generic --xunit
cd MyGame
dotnet run --project MyGame.2dog
```

Look for "Hello from 2dog!" in the game window. You can change that
text in `main.tscn`. Close the window, then run the
[xUnit tests](/testing/xunit).

```bash
dotnet test
```

The generated `MainScene_CanBeInstantiated` test loads `main.tscn` and
checks that the scene joins the tree.

To play this game in a browser too, stay in `MyGame` and
[add the Web host](#from-stock-godot-to-the-browser).

## Fix a build or update packages {#updating-fixing}

If setup or publishing fails, run [`dnx 2dog doctor`](/cli/doctor) in
the game folder. For a failed web build, check that the Web host has
[the workload it needs](/troubleshooting#dotnet-restore-failed).

Your project keeps its current package versions between builds. Run
[`dnx 2dog update`](/cli/update) when you're ready to change them.
