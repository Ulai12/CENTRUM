# Centrum

![Centrum temporary icon](Assets/centrum-mark.svg)

Centrum is a private Windows 11 window-centering utility built with C# and WinUI 3. The Rust engine proposal was dropped; the window-management engine is C# with direct Win32 interop.

## Current beta scope

- Center the last active compatible application window on its current display.
- Optional automatic centering for newly shown application windows.
- Configurable global shortcuts (defaults: Ctrl+Shift+F9 and Ctrl+Shift+F10).
- Ignore common Windows shell surfaces, notifications, quick settings, widgets, child windows, and tool windows.
- Automatic centering starts paused.

## Build

Install the .NET 8 SDK, Visual Studio 2022 with the Windows App SDK / WinUI workload, and the Windows 10/11 SDK. Then run `dotnet build Centrum.csproj -p:Platform=x64`.

This repository is private and intentionally has no license file.

