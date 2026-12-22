# EspansoCmdPal

A PowerToys Command Palette extension for searching Espanso snippets, reloading/restarting Espanso, inspecting YAML load diagnostics, and launching Espanso's built-in search popup.

## Features

- **Dynamic path discovery:** Resolves Espanso match directories across CLI (`espanso path`), environment variables, and standard/portable locations without hardcoding drive letters or Scoop paths.
- **Resilient YAML loading:** Skips `_*` package metadata files (such as `_manifest.yml` and `_pkgsource.yml`), handles empty/comment-only files, and isolates per-file parse errors so valid snippets still load.
- **Top actions:** Quick access to **Open built-in Espanso search** (`espanso cmd search`), **Reload matches**, and **Restart Espanso**.
- **Diagnostics:** Surfaces skipped or malformed YAML files in a details panel instead of blanking out the extension.

## Prerequisites

- Windows 11 with PowerToys Command Palette enabled
- [Espanso](https://espanso.org/) v2.x installed (tested on v2.4.1; standard, portable, or Scoop installs)
- .NET SDK / Windows App SDK tooling (for building from source)

## Acknowledgments

- Thank you to the [Espanso](https://espanso.org/) team for building such a great text-expansion tool.
- Thank you to the Microsoft PowerToys / Command Palette team and extension docs for the platform and packaging guides.
- Built with Antigravity for implementation, tests, and asset drafts; reviewed and maintained by me.

## Building & Running Tests

```powershell
dotnet test EspansoCmdPal.sln
```

MSIX packaging and signing are configured via GitHub Actions (`.github/workflows/build.yml`). After installing or updating the MSIX, run **Reload** in Command Palette to pick up changes.

## Publishing Notes

- **GitHub Releases:** Attach tested architecture packages/installers to a `vX.Y.Z` release.
- **WinGet:** Submit manifests to `microsoft/winget-pkgs` with the `windows-commandpalette-extension` tag for Command Palette browse discovery.
- **Gallery:** Submit metadata and icon assets to `microsoft/CmdPal-Extensions` once your install source is live.

## License

This project was scaffolded from the Microsoft Command Palette extension template,
licensed under the MIT License: Copyright (c) Microsoft Corporation
(https://github.com/microsoft/PowerToys).
