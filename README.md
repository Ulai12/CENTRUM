# CENTRUM

<p align="center">
  <img src="Assets/Brand/centrum-wordmark.svg" alt="CENTRUM" width="320">
</p>

<p align="center">
  <strong>Take control of your desktop layout.</strong><br>
  A native Windows utility for precise window positioning, sizing, and repeatable workspace layouts.
</p>

<p align="center">
  <img alt="Platform" src="https://img.shields.io/badge/Platform-Windows%2010%2F11-0078D4?logo=windows">
  <img alt=".NET" src="https://img.shields.io/badge/.NET-11.0-512BD4?logo=dotnet">
  <img alt="UI" src="https://img.shields.io/badge/UI-WinUI%203-0078D4">
  <img alt="Architecture" src="https://img.shields.io/badge/Architecture-x64-6B7280">
  <img alt="License" src="https://img.shields.io/badge/License-Not%20specified-lightgrey">
</p>

**CENTRUM** is a Windows desktop application designed to make window management more deliberate and consistent. Center a compatible window, apply a preferred size, define application-specific behavior, and keep your workspace organized across displays.

> The project is under active development. Features and installer behavior may evolve between releases.

---

## ✨ What CENTRUM does

- **Precise positioning** — center compatible application windows on the selected display.
- **Custom sizing** — use tailored dimensions and reusable size profiles instead of relying only on default window sizes.
- **Application rules** — configure behavior for individual applications.
- **Automatic mode** — optionally apply positioning behavior automatically; it is initially paused so you stay in control.
- **Multi-monitor support** — choose how CENTRUM targets displays and manage windows across connected screens.
- **Motion options** — enable or disable window movement animations according to your preference.
- **Global shortcuts** — trigger supported actions with configurable keyboard shortcuts.
- **System-aware appearance** — choose Mica, Mica Alt, or Acrylic for the CENTRUM window.
- **Tray integration** — keep CENTRUM available from the Windows notification area when its main window is closed.
- **Update checks** — check public GitHub Releases for newer versions.

Availability of individual behaviors depends on the target application's window and the Windows environment. Some protected, system, modal, or otherwise incompatible windows cannot be controlled.

## 🪟 Designed for Windows

CENTRUM is built with **C#**, **.NET 11**, and **WinUI 3**. It uses native Windows APIs where needed to inspect and manage desktop windows.

The design direction is intentionally native: a clear Windows-style navigation model, restrained visual effects, keyboard accessibility, and motion that can respect reduced-animation preferences.

## 📦 Download and install

Get the latest stable release from the **[GitHub Releases page](https://github.com/Ulai12/CENTRUM/releases)**.

Depending on the release, downloads may include:

| Package | Intended use |
| --- | --- |
| **Setup executable** | Quick per-user installation. |
| **Windows Installer (.msi)** | Installer flow with available installation-scope options. |
| **Portable archive** | Run the packaged application without using the standard installer. |

Always download packages from the official CENTRUM GitHub Releases page. Close CENTRUM before replacing or uninstalling an installation.

### Updating

CENTRUM checks the public release feed for updates. When an update is available, the update center displays the installed and target versions and the download progress. Applying an update requires confirmation and a restart.

The in-app update experience is intended for supported installed packages. Development and portable runs may not support in-app installation.

## ⚙️ Preferences and backups

User preferences and application data are stored separately from the installed application files in the Windows user profile:

`%APPDATA%\\Centrum`

This separation is intended to preserve settings when the application is updated or uninstalled. When an older installation has preferences in the legacy `%LOCALAPPDATA%\\Centrum` location, CENTRUM attempts a non-destructive first-run migration.

Use the **Backup** action in the application to export the settings directory to a ZIP archive in your Documents folder. Keep the archive somewhere safe if you plan to move your configuration to another Windows installation.

Uninstalling the application does not automatically remove the separately stored preferences. You can remove the `%APPDATA%\\Centrum` folder manually after CENTRUM has been closed if you no longer need that data.

## 🧑‍💻 Build from source

### Requirements

- Windows 10 (version 2004 / build 19041) or Windows 11.
- .NET 11 SDK.
- Visual Studio 2022 or newer with the Windows App SDK / WinUI workload.
- Windows SDK compatible with the target framework.

### Build

Clone the repository and build the x64 configuration:

```powershell
git clone https://github.com/Ulai12/CENTRUM.git
cd CENTRUM
dotnet restore Centrum.csproj
dotnet build Centrum.csproj -c Debug -p:Platform=x64
```

Publish a self-contained x64 build:

```powershell
dotnet publish Centrum.csproj -c Release -p:Platform=x64 -r win-x64 --self-contained true -p:WindowsAppSDKSelfContained=true
```

The project targets **.NET 11**. It is not intended to be downgraded to .NET 8.

## 🚀 Release process

The repository includes a GitHub Actions workflow at `.github/workflows/release.yml`.

To publish a numbered public release, run the workflow manually and provide a version in the format `0.001`, `0.002`, …, `0.014`. The workflow maps that public version to the package version `1.0.N` and creates the corresponding tag `v1.0.N`.

For example:

| Public release | Package version | Git tag |
| --- | --- | --- |
| `0.011` | `1.0.11` | `v1.0.11` |
| `0.012` | `1.0.12` | `v1.0.12` |
| `0.013` | `1.0.13` | `v1.0.13` |
| `0.014` | `1.0.14` | `v1.0.14` |

The workflow builds the Windows application, packages the available installer formats, and publishes the generated assets to GitHub Releases. Do not reuse an existing release tag for a new version.

## 🧭 Project structure

| Path | Purpose |
| --- | --- |
| `App.xaml`, `App.xaml.cs` | Application startup and resources. |
| `MainWindow.xaml`, `MainWindow.xaml.cs` | Main WinUI 3 experience. |
| `WindowEngine.cs` | Window management, positioning, and preferences. |
| `MotionSystem.cs` | Window motion behavior. |
| `UpdateCenterDialog.xaml` | Update-center interface. |
| `Assets/` | Application identity, installer visuals, and brand resources. |
| `docs/` | Technical documentation. |
| `CENTRUM_MEMORY.md` | Project continuity notes for maintainers and future development. |
| `.github/workflows/` | Build validation and release automation. |

## 🛣️ Development principles

CENTRUM prioritizes:

1. **Reliability** — predictable window behavior and safe preference handling.
2. **Native integration** — Windows conventions and APIs over unnecessary abstractions.
3. **User control** — optional automation, clear states, and explicit confirmation for disruptive actions.
4. **Performance** — lightweight behavior and careful resource usage.
5. **Accessibility** — keyboard support, readable hierarchy, and respect for system motion settings.
6. **Maintainability** — focused changes, documented decisions, and build validation.

## 🤝 Contributing

Bug reports and focused improvement proposals are welcome through [GitHub Issues](https://github.com/Ulai12/CENTRUM/issues).

When reporting a problem, include:
- Windows version and system architecture.
- CENTRUM version.
- Steps to reproduce the behavior.
- Expected result and actual result.
- Relevant screenshots or logs, with personal information removed.

Please avoid including access tokens, private files, or other sensitive information in public issues.

## 📄 License

No license has currently been specified in this repository. Unless a license is added, the source code is published for viewing but is not automatically granted the standard permissions associated with open-source licenses.

---

<p align="center">
  <strong>CENTRUM</strong> · A more intentional Windows workspace.
</p>
