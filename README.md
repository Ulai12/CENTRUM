<p align="center">
  <img src="Assets/Brand/centrum-wordmark.svg" alt="CENTRUM" width="320">
</p>

<p align="center">
  <strong>A more intentional Windows workspace.</strong><br>
  A native desktop utility for positioning, sizing, and organizing application windows.<br>
  <sub>A JULAI LABS product</sub>
</p>

<p align="center">
  <img alt="Platform" src="https://img.shields.io/badge/Platform-Windows%2010%2F11-0078D4?logo=windows">
  <img alt=".NET" src="https://img.shields.io/badge/.NET-11.0-512BD4?logo=dotnet">
  <img alt="UI" src="https://img.shields.io/badge/UI-WinUI%203-0078D4">
  <img alt="Architecture" src="https://img.shields.io/badge/Architecture-x64-6B7280">
</p>

CENTRUM helps keep a Windows desktop consistent. Center compatible windows, apply custom dimensions, define per-application rules, and manage windows across displays from one focused interface.

> **Development status:** CENTRUM is actively developed. Check the release notes and known limitations before installing a new version.

## Publisher identity

**JULAI LABS** is the official software publisher of CENTRUM.

- Publisher: **JULAI LABS**
- Product: **CENTRUM**
- Product attribution: **A JULAI LABS product**
- Copyright: **© 2026 JULAI LABS. All rights reserved.**
- Official source repository: [Ulai12/CENTRUM](https://github.com/Ulai12/CENTRUM)

The publisher name is embedded in the Windows application and component metadata. This metadata identifies the declared publisher but is **not** a cryptographic code signature. Authenticode signing will be enabled only after JULAI LABS obtains a suitable code-signing certificate and configures protected signing secrets and timestamping in the release pipeline. No private signing key or certificate is stored in this repository.

See [the publisher identity and signing policy](docs/PUBLISHER_IDENTITY.md).

## Features

- **Window positioning** — center the active or selected window on the intended display.
- **Custom dimensions** — apply width and height values and use built-in sizing presets.
- **Application rules** — configure automatic behavior for individual applications.
- **Automatic mode** — enable or pause supported positioning rules at any time.
- **Multi-monitor support** — choose the target display and move compatible windows between monitors.
- **Per-window actions** — manage detected windows individually, including minimize and restore actions where supported.
- **Motion preferences** — control CENTRUM's interface animations and window movement behavior.
- **Keyboard shortcuts** — invoke supported actions with configurable global shortcuts.
- **Appearance** — choose Dark, Light, or system theme and select Mica, Mica Alt, or Acrylic.
- **Notification-area integration** — keep CENTRUM available from the Windows system tray.
- **Update center** — check the official GitHub Releases feed for published updates.
- **CENTRUM Mods foundation** — browse extension metadata, inspect source provenance, licenses, execution models, permissions, and verification status in dedicated mod windows.
- **Settings backup** — export application preferences to a ZIP archive.

Window operations depend on the target application's permissions and implementation. Protected, elevated, modal, system, or otherwise incompatible windows may not support every action. Window movement animations use Windows-native behavior where the operating system owns the transition; CENTRUM does not promise a custom macOS-style Genie animation.

## Compatibility

| Requirement | Support |
| --- | --- |
| Operating system | Windows 10 version 2004 (build 19041) or later, and Windows 11 |
| Architecture | x64 |
| Framework | .NET 11 |
| UI framework | WinUI 3 / Windows App SDK |
| Display setup | Single and multiple monitors; behavior can vary with DPI scaling |

The published application is packaged as a self-contained Windows x64 application. The .NET 11 SDK and a compatible Windows App SDK / Windows SDK toolchain are needed only when building from source.

## Download and installation

Download published builds from the **[official GitHub Releases page](https://github.com/Ulai12/CENTRUM/releases)**.

Release assets may include:

| Package | Purpose |
| --- | --- |
| **Setup executable** | Streamlined installation using the Velopack setup flow. |
| **Portable archive (.zip)** | Run the packaged application without the standard installation flow; in-app updating is not guaranteed. |

Only use release assets published by the official repository. Close CENTRUM before manually replacing or uninstalling an installation. The exact assets available are listed on each release page.

**Packaging note:** MSI generation is temporarily disabled. Velopack documents that MSI uninstall runs through `msiexec` rather than the application's uninstall hook; no MSI will be distributed until a dedicated Windows Installer cleanup action can reliably remove the CENTRUM Mods service. Existing installations made with an older MSI package may need the [manual service recovery procedure](docs/MODS_RECOVERY.md) if their service remains registered.

### Updating

Installed builds can check the public GitHub Releases feed. When a supported update is found, the update center presents the available version and asks for confirmation before applying it and restarting the application.

Development builds and manually unpacked files are not guaranteed to support in-app updates. Do not rename release packages or reuse an existing version tag.

## Preferences, migration, and backups

CENTRUM stores user preferences separately from the application installation under:

`%APPDATA%\\Centrum`

When preferences exist in the legacy `%LOCALAPPDATA%\\Centrum` location, the application can migrate them on first launch if the new destination does not already exist. The migration is non-destructive: the original files are not deleted.

Use **Settings → Updates & About → Backup** to export the preferences directory to a ZIP archive in the Documents folder. Keep a copy before reinstalling Windows or moving to another device.

A standard application uninstall does not automatically delete the separate preferences folder. If you no longer need those settings, close CENTRUM and remove `%APPDATA%\\Centrum` manually.

## Build from source

### Prerequisites

- Windows 10 (build 19041) or Windows 11.
- .NET 11 SDK.
- Visual Studio 2022 or newer with the WinUI / Windows App SDK workload.
- A compatible Windows SDK.

### Clone and build

```powershell
git clone https://github.com/Ulai12/CENTRUM.git
cd CENTRUM
dotnet restore Centrum.csproj
dotnet build Centrum.csproj -c Debug -p:Platform=x64
```

### Publish a self-contained build

```powershell
dotnet publish Centrum.csproj -c Release -p:Platform=x64 -r win-x64 --self-contained true -p:WindowsAppSDKSelfContained=true
```

The project targets **.NET 11** and x64. .NET 8 is not a supported project target.

## Versioning and release process

CENTRUM uses public Semantic Versioning (`MAJOR.MINOR.PATCH`) and a monotonic package-version bridge for Velopack. The current project baseline is **`0.17.0`**, mapped to package version **`1.17.0`** and tag **`v1.17.0`**. The package major is offset by one so new package versions remain higher than legacy releases that used `1.0.N`.

| Public version | Velopack package version | Git tag |
| --- | --- | --- |
| Legacy `0.016` | `1.0.16` | `v1.0.16` |
| Legacy `0.017` | `1.0.17` | `v1.0.17` |
| **`0.17.0`** | **`1.17.0`** | **`v1.17.0`** |

For new releases, increment PATCH for compatible fixes, MINOR for compatible features, and MAJOR for breaking product changes. The release workflow currently publishes stable versions only; prerelease channels will be enabled only after the updater is explicitly configured and tested to consume them.

CI build identity is independent of the product version. Windows binaries carry informational metadata in the form `<package-version>+build.<run>.<attempt>.sha.<commit>`; this metadata does not alter Velopack package ordering. The build number, source commit, workflow run, and architecture are recorded separately from the stable release version.

The GitHub Actions release workflow builds the Windows x64 application, creates the Velopack Setup installer and portable archive, and attaches the generated assets to a GitHub Release. MSI packaging remains disabled until its service-cleanup path is implemented and tested. Dispatch the workflow with a public SemVer such as `0.17.0`, or push the corresponding package tag such as `v1.17.0`.

A successful validation build confirms compilation and the packaged PRI resource; it does **not** replace installation, upgrade, accessibility, or visual testing on a real Windows desktop. See [the versioning policy](docs/VERSIONING.md).

## Project structure

| Path | Responsibility |
| --- | --- |
| `App.xaml`, `App.xaml.cs` | Application startup and shared resources. |
| `MainWindow.xaml`, `MainWindow.xaml.cs` | Main WinUI 3 interface and navigation. |
| `WindowEngine.cs` | Window discovery, positioning, and preferences. |
| `MotionSystem.cs` | Interface motion behavior. |
| `Mods/` | Extension manifests, catalogue metadata, and service IPC client. |
| `ModDetailsWindow.cs` | Independent technical and provenance window for a mod. |
| `ModService/` | Windows service host for extension supervision and local IPC. |
| `ModAgent/` | Interactive-session agent, built separately from the service. |
| `docs/MODS_ARCHITECTURE.md` | CENTRUM Mods lifecycle, security, provenance, and roadmap. |
| `UpdateCenterDialog.xaml` | Update-center interface. |
| `Assets/` | Application icon, installer artwork, and brand resources. |
| `CENTRUM_MEMORY.md` | Technical decisions, project constraints, and handover notes. |
| `.github/workflows/` | Build validation and release automation. |

## CENTRUM Mods

CENTRUM Mods is being developed as a separate extension platform. Its foundation includes a Windows service host, a per-user session agent, a local named-pipe protocol, a catalogue manifest, and independent mod detail windows. The first catalogue entry is DragDropNormalizer; its upstream binary is not bundled, and its source, GPL-3.0 license, one-shot startup behavior, and verification limits are documented. The Setup uninstall hook removes the verified service and its ProgramData payload. Transactional service updates now stage and verify files before switching, with rollback on failure. Service-installation failures are logged to `%ProgramData%\\CENTRUM\\Logs\\ModService-install.log`; see [service installation diagnostics](docs/SERVICE_INSTALLATION_DIAGNOSTICS.md). MSI distribution remains disabled until equivalent cleanup is available for Windows Installer. See [docs/MODS_ARCHITECTURE.md](docs/MODS_ARCHITECTURE.md) and the [legacy MSI recovery guide](docs/MODS_RECOVERY.md).

## Development principles

1. **Reliability** — predictable window behavior and safe preference handling.
2. **Native integration** — Windows APIs and familiar Windows interaction patterns.
3. **User control** — optional automation and explicit confirmation for disruptive actions.
4. **Accessibility** — readable layouts, keyboard support, high-contrast compatibility, and reduced-motion respect.
5. **Performance** — avoid blocking the UI thread and unnecessary background work.
6. **Maintainability** — focused changes, documented decisions, and repeatable validation.

## Reporting an issue

Open a [GitHub Issue](https://github.com/Ulai12/CENTRUM/issues) and include:

- CENTRUM version and Windows build.
- Display resolution and scaling percentage, when relevant.
- A short sequence of steps to reproduce the issue.
- Expected behavior and actual behavior.
- A screenshot or relevant log excerpt, with personal information removed.

Never publish passwords, access tokens, private files, or other sensitive information in an issue.

## License

No open-source license has been specified in this repository. Until a license is added, viewing the source does not grant the usual rights to reuse, modify, or redistribute it.

---

<p align="center">
  <strong>CENTRUM</strong> · A JULAI LABS product · Take control of your desktop layout.
</p>
