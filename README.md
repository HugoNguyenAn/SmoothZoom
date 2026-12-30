# SmoothZoom

**Buttery-smooth screen magnification for Windows 10/11 — zoom with a two-finger touchpad pinch or `Alt + mouse wheel`, with a modern Fluent Control Center and per-app control.**

[![Release](https://img.shields.io/github/v/release/HugoNguyenAn/SmoothZoom?style=flat-square&color=0078D4)](https://github.com/HugoNguyenAn/SmoothZoom/releases/latest)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg?style=flat-square)](LICENSE)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011%20(x64)-0078D4?style=flat-square)](#requirements)
[![Free Forever](https://img.shields.io/badge/Free%20Forever-Open%20Source-brightgreen?style=flat-square)](#free-forever)
[![Offline Only](https://img.shields.io/badge/100%25%20Offline-Zero%20Telemetry-5C2D91?style=flat-square)](#privacy--security)

[English](README.md) · [Tiếng Việt](README.vi.md) · [Download Latest Release](https://github.com/HugoNguyenAn/SmoothZoom/releases/latest) · [Report an Issue](https://github.com/HugoNguyenAn/SmoothZoom/issues/new)

---

## Free Forever

SmoothZoom is built as a clean, everyday utility for Windows users — **free forever and 100% open source**:

- **Free forever** — no trials, no subscriptions, no paywalls, no "Pro" locks, no ads.
- **Open source (MIT License)** — read, audit, fork, modify, or build it yourself anytime.
- **100% Offline** — zero network requests, zero telemetry, zero analytics, zero accounts.
- **Lightweight native UI** — Windows 11 Fluent WPF Control Center + resilient system tray launcher paired with a pure-stdlib Python magnification engine (zero third-party pip packages required).

---

## Features

- **Two-Finger Touchpad Pinch & Mouse Wheel Zoom**: Pinch directly on your Precision Touchpad to zoom smoothly around the cursor — or hold `Alt` and scroll the mouse wheel in any app.
- **Per-App Pinch Control (`apps.txt`)**: Choose exactly which applications respond to two-finger pinch without needing `Alt`. Search open apps, pick directly from running windows, or click any window on screen with the built-in window picker crosshair.
- **Flexible Zoom Modes**:
  - **Straight Zoom Mode**: Clean linear zoom trajectory centered directly on your cursor position (no drifting or zigzag).
  - **Global Zoom Mode**: Enable zoom across all of Windows & the Desktop, not just listed apps.
  - **Keep Taskbar Unzoomed (`exclude_taskbar_mode`)**: Experimental standalone `WC_MAGNIFIER` module (`taskbar_exclude_zoom.py`) that keeps the Windows taskbar at normal 100% size while zooming the workspace.
- **Tunable Smooth Motion**:
  - **One-Euro Filter & DWM VSync**: Butter-smooth interpolation up to 120 FPS with configurable sensitivity, zoom smoothing, pan smoothing, and micro-jitter deadzone.
  - **Edge Pan & Cursor Pan**: Stay static by default when zoomed in and glide effortlessly when approaching screen edges — with independent X/Y speeds and customizable Left, Right, and Top/Bottom edge margins.
- **Modern Windows 11 Control Center**:
  - Clean, Per-Monitor V2 DPI-aware WPF interface with **Light / Dark mode** toggle and live zoom percentage badge.
  - Four organized sections: **Overview**, **Speed & Edges**, **App List**, and **Advanced & System**.
  - Changes save to `config.ini` / `apps.txt` and apply instantly without restarting.
- **Resilient System Tray Companion**:
  - Live zoom percentage readout, one-click Enable/Disable, mode toggles, Reset to 100%, Restart Engine, and Exit.
  - Built-in icon recovery so the tray icon doesn't vanish when `explorer.exe` restarts.
  - Optional **Start with Windows (Admin)** via Task Scheduler so SmoothZoom works reliably even over elevated windows and stays running on battery.

---

## Quick Start (For Users)

1. Go to [**Releases**](https://github.com/HugoNguyenAn/SmoothZoom/releases/latest) and download **`SmoothZoom-v2.1.0-Windows-x64.zip`**.
2. *(Optional)* Verify integrity against `SHA256SUMS.txt`:
   ```powershell
   Get-FileHash .\SmoothZoom-v2.1.0-Windows-x64.zip -Algorithm SHA256
   ```
3. **Extract the entire ZIP** into a folder (for example `C:\Tools\SmoothZoom\`). Do not run directly inside the ZIP archive.
4. Run **`SmoothZoom.exe`** (or `Start-SmoothZoom.bat`).
5. Find the **SmoothZoom** icon in your Windows system tray (double-click to open **Control Center**).
6. Open **App List** to add the apps where you want two-finger pinch without `Alt`, then try pinching on your touchpad!

### Gestures & Hotkeys

| Action | Result |
| --- | --- |
| **Two-finger pinch** on touchpad | Smoothly zoom in or out in selected apps (or everywhere in Global mode) |
| **`Alt` + Mouse Wheel** | Zoom in or out around the mouse cursor |
| **`Esc`** | Reset zoom back to 100% *(when enabled)* |
| **`Alt + 0`** | Reset zoom back to 100% *(when enabled)* |
| **`Ctrl + Alt + Z`** | Open **Speed & Edges** panel |
| **Double-click tray icon** | Open Control Center (does not accidentally turn off SmoothZoom) |
| **Right-click tray icon** | Quick menu: status, toggles, mode switches, reset, restart engine, exit |

---

## Control Center Overview

| Section | What You Can Configure |
| --- | --- |
| **Overview** | Master On/Off toggle, live zoom %, Straight Zoom / Global Zoom / Keep Taskbar Unzoomed / Cursor Pan modes, shortcut toggles, and Start with Windows (Admin). |
| **Speed & Edges** | Max zoom, pinch sensitivity, zoom & pan smoothing, pan speed, edge pan X/Y speeds, and Left / Right / Top-Bottom edge margins. |
| **App List** | Searchable list of open apps, manual `.exe` entry, and an interactive **on-screen window picker** (`Esc` or right-click to cancel). Auto-saves to `apps.txt`. |
| **Advanced & System** | Quick actions (reset zoom, open config files, restart engine) plus fine-grained render FPS, One-Euro filter cutoffs, snap-off threshold, and touchpad pinch purity/threshold tuning. |

---

## Configuration Files

SmoothZoom stores everything in two plain-text files right next to `SmoothZoom.exe`:

- **`config.ini`** — All zoom, touchpad, edge-pan, hotkey, and UI settings.
- **`apps.txt`** — One executable name per line (case-insensitive), e.g.:
  ```text
  antigravity.exe
  cursor.exe
  vscodium.exe
  ```

### Updating to a New Version

1. Right-click the SmoothZoom tray icon and choose **Exit**.
2. Extract the new release ZIP into a folder.
3. To keep your preferences, copy `config.ini` and `apps.txt` from your previous folder into the new one.

---

## Requirements

- **OS**: Windows 10 (64-bit) or Windows 11 (64-bit)
- **Hardware**: Windows Precision Touchpad (for two-finger pinch) or any mouse (for `Alt` + wheel)
- **Running from source**:
  - **Python 3.10+** (standard library only — **zero pip installs required**)
  - **.NET Framework 4.x** (built into Windows 10/11) to compile the WPF Control Center (`ui\build.ps1`)
  - *(Optional)* **.NET 8 SDK** if building the alternative standalone C# WinForms engine (`SmoothZoom.csproj`)

---

## Project Structure

```text
SmoothZoom/
├── ui/
│   ├── Program.cs              # Single-instance launcher & lifecycle manager
│   ├── MainWindow.cs           # Windows 11 Fluent WPF Control Center
│   ├── TrayApp.cs              # Resilient system tray icon & context menu
│   ├── EngineClient.cs         # Localhost IPC client (127.0.0.1)
│   ├── SmoothZoomConfig.cs     # config.ini / apps.txt loader & saver
│   ├── ModernTheme.cs          # Light / Dark Fluent palette & styles
│   ├── SmoothZoom.ico/.png     # App & tray icons (active / paused)
│   ├── app.manifest            # Per-Monitor V2 DPI awareness
│   └── build.ps1               # Zero-SDK build script using built-in csc.exe
├── smooth_zoom.py              # Core magnification, One-Euro filter & touchpad engine
├── taskbar_exclude_zoom.py     # Standalone WC_MAGNIFIER module (keep taskbar unzoomed)
├── fluid_per_app.py            # Per-app gesture & window helper
├── Start-SmoothZoom.bat        # Convenience launcher
├── config.ini                  # Default settings template
├── apps.txt                    # Default per-app pinch list
├── SmoothZoom.csproj           # Optional .NET 8 C# WinForms engine project
├── Program.cs / ZoomEngine.cs / TouchpadReader.cs / NativeMethods.cs
├── LICENSE                     # MIT License
└── SECURITY.md                 # Privacy & vulnerability reporting policy
```

---

## Building from Source

Clone the repository and build the native Control Center (`SmoothZoom.exe`) using the `csc.exe` compiler already included in Windows — no Visual Studio required:

```powershell
git clone https://github.com/HugoNguyenAn/SmoothZoom.git
cd SmoothZoom
.\ui\build.ps1
.\SmoothZoom.exe
```

Optional: build the alternative `.NET 8` C# engine:

```powershell
dotnet build SmoothZoom.csproj
```

Verify Python engine syntax:

```powershell
python -m py_compile smooth_zoom.py fluid_per_app.py taskbar_exclude_zoom.py
```

---

## Privacy & Security

- **100% offline**: Zero outgoing network connections, zero telemetry, zero crash-report uploads.
- **Local-only IPC**: The Control Center communicates with the zoom engine exclusively over `127.0.0.1` loopback.
- **Local plain-text config**: All settings stay on your machine inside `config.ini` and `apps.txt`.
- **Transparent source code**: Every line of code is open for inspection under the MIT License. See [SECURITY.md](SECURITY.md) for reporting security issues.

---

## Troubleshooting & FAQ

- **Pinch doesn't work in a specific app?**
  Open **Control Center → App List**, make sure the app's `.exe` is checked (or use the window picker crosshair), or enable **Global Zoom Mode**. Note that some apps running as Administrator require SmoothZoom to also run as Admin (enable *Start with Windows (Admin)* or launch elevated).
- **Taskbar exclusion mode (`exclude_taskbar_mode`) feels jittery?**
  That module (`taskbar_exclude_zoom.py`) is an isolated, experimental `WC_MAGNIFIER` mode — it does not affect the default fullscreen magnifier. Turn it off anytime in **Overview** or the tray menu if you prefer the rock-solid default mode.
- **How do I uninstall?**
  Exit SmoothZoom from the tray, disable *Start with Windows* if enabled (or delete the `SmoothZoom_AdminStartup` entry in Task Scheduler), and delete the folder. No registry bloat or leftover drivers.
- **Found a bug or have a feature request?**
  [Open an issue](https://github.com/HugoNguyenAn/SmoothZoom/issues/new) with your Windows version, touchpad model, affected app, and steps to reproduce.

---

## Roadmap

Planned improvements for upcoming releases:
- Reduce jitter in the isolated `exclude_taskbar_mode` (`taskbar_exclude_zoom.py`).
- Remember the last On/Off state, theme, language, active tab, and window position across restarts.
- Built-in instant **VI / EN** language switcher in the Control Center header and tray menu.

---

## License

**SmoothZoom is free forever and open source under the [MIT License](LICENSE).**

Copyright © 2026 [HugoNguyenAn](https://github.com/HugoNguyenAn) — All official releases are published at [GitHub Releases](https://github.com/HugoNguyenAn/SmoothZoom/releases).
