# EspansoCmdPal

A PowerToys Command Palette extension for searching Espanso snippets, reloading/restarting Espanso, inspecting YAML load diagnostics, and launching Espanso's built-in search popup.

## Features

- Dynamic path discovery: Resolves Espanso match directories across CLI (espanso path), environment variables, and standard/portable locations without hardcoding drive letters or Scoop paths.
- Resilient YAML loading: Skips _* package metadata files (such as _manifest.yml and _pkgsource.yml), handles empty/comment-only files, and isolates per-file parse errors so valid snippets still load.
- Top actions: Quick access to Open built-in Espanso search (espanso cmd search), Reload matches, and Restart Espanso.
- Diagnostics: Surfaces skipped or malformed YAML files in a details panel instead of blanking out the extension.

## Prerequisites

- Windows 11 with PowerToys Command Palette enabled
- Espanso ([https://espanso.org/](https://espanso.org/)) v2.x installed (tested on v2.4.1; standard, portable, or Scoop installs)
- .NET SDK / Windows App SDK tooling (for building from source)

## Installation

### Option 1: WinGet (Pending Review)

Once the microsoft/winget-pkgs pull request is merged:

```powershell
winget install --id Invinsible-Coder.EspansoCmdPal
```

### Option 2: Sideload from GitHub Releases (Current v0.1.0)

v0.1.0 is currently test/self-signed, so installing on another machine may require trusting the signing certificate first:

1. Download EspansoCmdPal_0.1.0.0_x64.msix (and the signing certificate, if provided) from the v0.1.0 release ([https://github.com/Invinsible-Coder/Espansoext/releases/tag/v0.1.0](https://github.com/Invinsible-Coder/Espansoext/releases/tag/v0.1.0)).
2. If Windows blocks installation due to an untrusted certificate, inspect the .msix signature properties and install the certificate into Local Machine -> Trusted Root Certification Authorities (or Trusted People for dev/test sideloading, depending on your machine policy).
3. Install the MSIX, then run Reload in PowerToys Command Palette.

## Building & Running Tests

```powershell
dotnet test EspansoCmdPal.sln
```

MSIX packaging and signing are configured via GitHub Actions (.github/workflows/build.yml). After installing or updating the MSIX, run Reload in Command Palette to pick up changes.

## Acknowledgments

- Thank you to the Espanso team for building such a great text-expansion tool.
- Thank you to the Microsoft PowerToys / Command Palette team and extension docs for the platform and packaging guides.
- Built with Antigravity for implementation, tests, and asset drafts; reviewed and maintained by me.

## License

This project was scaffolded from the Microsoft Command Palette extension template, licensed under the MIT License: Copyright (c) Microsoft Corporation ([https://github.com/microsoft/PowerToys](https://github.com/microsoft/PowerToys)).
