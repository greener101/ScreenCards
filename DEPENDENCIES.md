# Dependencies and licensing

ScreenCards source code is released under the [MIT License](LICENSE). The license permits personal and commercial use, modification, redistribution and sale, provided its copyright and permission notice are retained.

## Runtime and framework

ScreenCards targets .NET 9 for Windows and uses only framework components shipped with .NET and Windows:

- Windows Presentation Foundation (WPF)
- Windows Forms (`NotifyIcon`, monitor and folder APIs)
- System.Drawing
- System.Text.Json
- System.Net.Http
- Windows system APIs (`user32.dll`, `shcore.dll`, the current-user Run registry key)

There are no third-party NuGet packages in the project.

Self-contained Windows releases bundle portions of the .NET runtime. Those binaries are distributed under the Microsoft .NET Library License, not the ScreenCards MIT License. The required texts are included in:

- [`licenses/dotnet/DOTNET-LICENSE.txt`](licenses/dotnet/DOTNET-LICENSE.txt)
- [`licenses/dotnet/THIRD-PARTY-NOTICES.txt`](licenses/dotnet/THIRD-PARTY-NOTICES.txt)

The application references the Windows-provided Segoe MDL2 Assets font by name but does not redistribute the font file.

## Online service

The updater accesses the public GitHub REST API without embedding a token. Use of that API is subject to the GitHub Terms of Service and rate limits. ScreenCards does not bundle GitHub software.

## Visual assets

`Assets/ScreenCards.png`, `Assets/ScreenCards.ico`, and `Assets/DM-AI.png` were generated with ChatGPT from prompts supplied by DM & AI. Under the applicable OpenAI terms, the user owns the output to the extent permitted by law. AI output may not be unique. DM & AI makes these project assets available under the ScreenCards MIT License.

## Audit scope

This inventory reflects the repository at version 0.1.0 Beta, build B.14. Re-run the audit whenever a package, SDK, font, media asset or copied source file is added.
