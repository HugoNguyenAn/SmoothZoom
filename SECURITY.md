# Security Policy

## Privacy & Offline Guarantee

SmoothZoom is **100% offline** by design:

- No internet requests, no cloud services, no auto-updater phone-home.
- No telemetry, no analytics, no tracking, no accounts, no ads.
- IPC between `SmoothZoom.exe` (Control Center / Tray) and the zoom engine (`smooth_zoom.py`) runs strictly on `127.0.0.1` loopback.
- All user settings live locally in `config.ini` and `apps.txt` inside the app folder.

## Supported Versions

| Version | Supported |
| --- | --- |
| `v2.1.x` | Yes |
| `< v2.1.0` | Upgrade to the latest release |

## Reporting a Vulnerability

If you discover a security or privilege-escalation issue (for example related to Windows Administrator startup or local IPC), please **do not** disclose exploitable details publicly before a fix is ready.

- Open a private report via GitHub Security Advisories: [Security Advisories](https://github.com/HugoNguyenAn/SmoothZoom/security/advisories/new)
- Or open a general issue without sensitive details if it is a normal bug: [Issues](https://github.com/HugoNguyenAn/SmoothZoom/issues/new)

Include your Windows version, SmoothZoom version, and steps to reproduce.
