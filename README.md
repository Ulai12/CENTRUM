# CENTRUM

Centrum is a Windows utility for centering application windows. It is built with C# and WinUI 3.

## Features

- Center the last compatible application window on its current display.
- Start the Centrum window centered.
- Closing the window hides Centrum in the notification area; use its tray menu to reopen or quit.
- Optional automatic centering, initially paused.
- Mica, Mica Alt, or Acrylic system backdrop for the CENTRUM window; other applications control the materials of their own windows.
- Configurable global shortcuts. Preferences are stored under `%LOCALAPPDATA%\Centrum`.
- The app checks public GitHub Releases for updates. Releases include a Windows installer and update packages.

## Build locally

Install the .NET 11 SDK, Visual Studio 2022/2026 with the Windows App SDK / WinUI workload, and the Windows 10/11 SDK. Then run:

```powershell
dotnet build Centrum.csproj -p:Platform=x64
```

## Publish a release

Run the GitHub Actions workflow and enter the public version in the format `0.001`, then `0.002`, and so on. The workflow maps those labels to increasing SemVer package versions (`1.0.1`, `1.0.2`, etc.) so existing installs can update safely. It publishes both a one-click setup and a Windows Installer (`.msi`) wizard with a selectable install scope and location, branded pages, and desktop/Start menu shortcuts.

The first release and all later releases should be public so Centrum can check for updates without embedding a GitHub token in the app.
