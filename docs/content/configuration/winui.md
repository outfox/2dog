---
title: WinUI 3 Configuration
description: "Publish a WinUI 3 host with its own Windows App SDK runtime."
tagline: "Build a self-contained Windows app with Native AOT."
---

# WinUI 3 Configuration

Build and publish the [WinUI 3 host](/hosts/winui) on Windows. The
generated app runs unpackaged on Windows x64 and includes the
[Windows App SDK runtime](https://learn.microsoft.com/windows/apps/package-and-deploy/self-contained-deploy/deploy-self-contained-apps).

If the app starts but the controls have no templates, open
`MyGame.winui/MyGame.winui.csproj` and check these settings.

| Property | Generated value | Purpose |
| --- | --- | --- |
| `EnableMsixTooling` | `true` | Publish the `.pri` index that locates control templates |
| `WindowsPackageType` | `None` | Run without installing an MSIX package |
| `WindowsAppSDKSelfContained` | `true` | Include the Windows App SDK runtime |

## Publish with Native AOT

`MyGame.winui.csproj` references `2dog.engine` and `Microsoft.WindowsAppSDK`.
If you choose [single-file publishing](/configuration#limits), Windows
App SDK extracts all files on first launch. This command enables Native AOT.

```bash
dotnet publish MyGame.winui -c Release -p:PublishAot=true
```

See [desktop publishing](/configuration#desktop-publishing) for other
packaging options. [Global settings](/configuration#properties) control
the game directory, resource import, analyzers and engine variant.
