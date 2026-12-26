# ScreenCards

ScreenCards is a lightweight open-source Windows screenshot utility. Capture a rectangular area, keep the result in a temporary floating card, and drag the saved image directly into another application.

## Features

- configurable global capture hotkey;
- multi-monitor area selection with a high-contrast cursor;
- PNG, JPEG and BMP output with configurable JPEG quality;
- automatic clipboard copy and configurable save folder;
- floating cards with drag-as-file, pin/unpin, close and optional auto-hide;
- one system-tray icon and no taskbar clutter;
- optional launch with Windows;
- Stable/Beta updates from GitHub Releases with SHA-256 verification.

## Requirements

- Windows 10 or Windows 11;
- .NET 9 SDK only when building from source. Published self-contained releases do not require a separate .NET installation.

## Build

```powershell
dotnet build .\ScreenCards.csproj -c Release
```

Run the framework-dependent development build:

```powershell
.\bin\Release\net9.0-windows\ScreenCards.exe
```

Create the self-contained release:

```powershell
dotnet publish .\ScreenCards.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:PublishTrimmed=false -o .\publish
```

## Publishing a GitHub release

1. Update `AppVersion.cs` and the version properties in `ScreenCards.csproj`.
2. Build and test the self-contained release.
3. Create a tag such as `v1.0.0-beta.15` for Beta or `v1.0.0` for Stable.
4. Create a GitHub Release for that tag. Use the title format `ScreenCards <tag> - build.<number>`, for example `ScreenCards v1.0.0 - build.20`. Mark Beta builds as a prerelease.
5. Upload every file prepared in the release `upload` folder.
6. Keep the generated versioned filenames unchanged so the built-in updater can identify the executable.

In the release description, use a `## Highlights` heading with a short bulleted list. Start each bullet with a bold feature or change name so it stands out in the rendered notes.

To prepare the upload folder automatically after publishing:

```powershell
.\tools\PrepareRelease.ps1 -Version "1.0.0-beta.15" -PublishDirectory ".\publish"
```

The generated files appear in the release version's `upload` folder. The standard package includes a directly runnable Windows executable (`ScreenCards_<version>.exe`) and a portable ZIP, plus `LICENSE.txt`, `THIRD-PARTY-NOTICES.txt`, `version.json`, and `SHA256SUMS.txt`. Upload everything in that folder as GitHub Release assets. Release notes are stored one level above it.

The in-app updater installs the executable matching the release tag, for example `ScreenCards_1.0.0-beta.15.exe`. It verifies the asset size and the `sha256:` digest returned by GitHub before replacing the current executable.

## Repository

[github.com/greener101/ScreenCards](https://github.com/greener101/ScreenCards)

## Licensing

ScreenCards source code and original project assets are licensed under the [MIT License](LICENSE), allowing personal and commercial use, modification and redistribution.

Self-contained Windows builds include Microsoft .NET components under separate terms. See [Dependencies and licensing](DEPENDENCIES.md) and [Binary distribution notice](BINARY-DISTRIBUTION-NOTICE.md).

Copyright © 2026 DM & AI — [upgreener@gmail.com](mailto:upgreener@gmail.com)
