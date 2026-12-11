# SC Flow

Control your Sony headphones from a Windows PC, without reaching for your phone.

SC Flow talks to the headphones directly over Bluetooth and gives you noise control, the equalizer, device settings, profiles, automation and more. It runs in the notification area and stays out of the way.

![SC Flow connected to a pair of WH-1000XM4C headphones](docs/screenshots/noise-control.png)

> SC Flow is an unofficial project. It is not made, endorsed or supported by Sony.

## Contents

- [Features](#features)
- [Screenshots](#screenshots)
- [Requirements](#requirements)
- [Install](#install)
- [Getting started](#getting-started)
- [Device compatibility](#device-compatibility)
- [Keyboard shortcuts](#keyboard-shortcuts)
- [Command line](#command-line)
- [Windows widgets](#windows-widgets)
- [Firmware](#firmware)
- [Privacy and stored data](#privacy-and-stored-data)
- [Troubleshooting](#troubleshooting)
- [Build from source](#build-from-source)
- [Project layout](#project-layout)
- [License](#license)

## Features

What you see depends on your headphones. SC Flow asks them what they support and shows only that.

- **Noise control:** noise cancelling, wind noise reduction, ambient sound with level and voice focus, and a mode to set on connect.
- **Equalizer:** presets, manual bands, Clear Bass, saved curves, and import from AutoEQ or Equalizer APO.
- **Sound and settings:** DSEE, connection quality, Speak-to-Chat, Adaptive Sound Control, NC Optimizer, button functions and other options.
- **Devices:** see what is paired with the headphones, then connect, disconnect or unpair it.
- **Playback:** play, pause, skip and volume.
- **Profiles:** save a full setup and switch to it from the window, tray, mini panel or keyboard.
- **Automation:** switch profiles by the app in use, a running app, microphone use, time of day, Wi-Fi network, or when the headphones connect.
- **Activity:** listening time, battery estimate, sound exposure and a few badges.
- **Desktop extras:** mini panel, tray menu, on-screen messages, low battery alerts, Windows 11 widgets and break reminders.
- **Firmware:** check for updates, compare a firmware file with Sony's catalog, back up and install.
- **Light and dark:** follows your Windows theme.

## Screenshots

Taken with a connected WH-1000XM4C. Serial numbers, Bluetooth addresses and device names are hidden.

| Equalizer | Sound & settings |
| --- | --- |
| ![Equalizer tab](docs/screenshots/equalizer.png) | ![Sound and settings tab](docs/screenshots/sound-settings.png) |
| **Automation** | **Profiles & options** |
| ![Automation tab](docs/screenshots/automation.png) | ![Profiles and options tab](docs/screenshots/profiles.png) |
| **Activity** | **Firmware** |
| ![Activity tab](docs/screenshots/activity.png) | ![Firmware tab](docs/screenshots/firmware.png) |
| **Devices** | **Mini panel** |
| ![Devices tab](docs/screenshots/devices.png) | ![Mini panel](docs/screenshots/mini-panel.png) |

## Requirements

- Windows 10 version 2004 (build 19041) or later, 64-bit. Widgets need Windows 11.
- [.NET 11 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/11.0)
- A Bluetooth adapter, with the headphones paired in Windows

## Install

1. Install the .NET 11 Desktop Runtime.
2. Download the latest `SCFlow-v*-win-x64.zip` from the Releases page.
3. Extract the whole zip to a folder you want to keep, such as `C:\Apps\SCFlow`.
4. Run `SCFlow.exe`.

There is no installer. The files are not code-signed, so Windows SmartScreen may warn you the first time.

**To update:** exit SC Flow from its tray icon and replace the files. Your settings are stored elsewhere and are kept.

**To uninstall:** turn off **Start with Windows**, remove the widgets if you added them, exit SC Flow, then delete its folder and `%APPDATA%\SCFlow`.

## Getting started

1. Pair the headphones in Windows Bluetooth settings.
2. Close Sony's app on your phone. Only one app can control the headphones at a time.
3. Open SC Flow, pick your headphones and press **Connect**.

After that, SC Flow connects by itself when they turn on. Closing the window keeps it running in the notification area. To quit, right-click the tray icon and choose **Exit**.

## Device compatibility

SC Flow supports both generations of Sony's headphone control protocol and detects which one your device uses.

**Only the WH-1000XM4C has been tested on real hardware so far.** The other models below are listed in Sony's own app catalog. They are expected to connect if they offer the same control service, but they are untested and some features may be missing or behave differently.

| Status | Meaning |
| --- | --- |
| ✅ Tested | Used with SC Flow on real hardware |
| 🔷 Expected | In Sony's catalog, not yet tested with SC Flow |
| ⚠️ Experimental | Not headphones; not yet tested, and SC Flow is not designed around them |

### Over-ear and on-ear headphones

| Model | Status |
| --- | --- |
| 1000X THE COLLEXION | 🔷 Expected |
| WH-1000XM6 | 🔷 Expected |
| WH-1000XM5 | 🔷 Expected |
| WH-1000XM4C | ✅ Tested |
| WH-1000XM4 | 🔷 Expected |
| WH-1000XM3 | 🔷 Expected |
| WH-1000XM2 | 🔷 Expected |
| ULT WEAR | 🔷 Expected |
| INZONE H9 II | 🔷 Expected |
| WH-CH730N series | 🔷 Expected |
| WH-CH720N | 🔷 Expected |
| WH-CH700N | 🔷 Expected |
| WH-CH530 series | 🔷 Expected |
| WH-CH520 | 🔷 Expected |
| WH-H910N | 🔷 Expected |
| WH-H900N | 🔷 Expected |
| WH-H810 | 🔷 Expected |
| WH-H800 | 🔷 Expected |
| WH-XB910N | 🔷 Expected |
| WH-XB900N | 🔷 Expected |
| WH-XB700 | 🔷 Expected |
| MDR-XB950N1 | 🔷 Expected |
| MDR-XB950B1 | 🔷 Expected |

### Earbuds

| Model | Status |
| --- | --- |
| WF-1000XM6 | 🔷 Expected |
| WF-1000XM5 | 🔷 Expected |
| WF-1000XM4 | 🔷 Expected |
| WF-1000XM3 | 🔷 Expected |
| WF-1000X | 🔷 Expected |
| LinkBuds | 🔷 Expected |
| LinkBuds S | 🔷 Expected |
| LinkBuds Fit | 🔷 Expected |
| LinkBuds Open | 🔷 Expected |
| LinkBuds Clip | 🔷 Expected |
| LinkBuds UC | 🔷 Expected |
| INZONE Buds | 🔷 Expected |
| WF-C710N | 🔷 Expected |
| WF-C700N | 🔷 Expected |
| WF-C510 | 🔷 Expected |
| WF-C500 | 🔷 Expected |
| WF-H800 | 🔷 Expected |
| WF-SP900 | 🔷 Expected |
| WF-SP800N | 🔷 Expected |
| WF-SP700N | 🔷 Expected |

### Neckband and in-ear wireless

| Model | Status |
| --- | --- |
| WI-1000XM2 | 🔷 Expected |
| WI-1000X | 🔷 Expected |
| WI-C600N | 🔷 Expected |
| WI-C100 | 🔷 Expected |
| WI-H700 | 🔷 Expected |
| WI-SP600N | 🔷 Expected |

### Speakers and home audio

| Model | Status |
| --- | --- |
| LinkBuds Speaker | ⚠️ Experimental |
| ULT FIELD 1 | ⚠️ Experimental |
| ULT FIELD 3 | ⚠️ Experimental |
| ULT FIELD 5 | ⚠️ Experimental |
| ULT FIELD 7 | ⚠️ Experimental |
| ULT TOWER 5 | ⚠️ Experimental |
| ULT TOWER 7 | ⚠️ Experimental |
| ULT TOWER 9 | ⚠️ Experimental |
| ULT TOWER 9AC | ⚠️ Experimental |
| ULT TOWER 10 | ⚠️ Experimental |
| ULT TOWER MAX | ⚠️ Experimental |
| SRS-NS7 | ⚠️ Experimental |
| SRS-NS7R | ⚠️ Experimental |
| BRAVIA Theatre U | ⚠️ Experimental |

Known limit: on the WH-1000XM4 and WH-1000XM4C, Quick Access gestures can't trigger actions on the PC.

Tried a model that isn't marked as tested? Please open an issue with the model, its firmware version and what did or didn't work.

## Keyboard shortcuts

These work in any app and can be changed under **Profiles & options**.

| Keys | Action |
| --- | --- |
| `Ctrl+Alt+N` | Cycle noise control |
| `Ctrl+Alt+M` | Show or hide the mini panel |
| `Ctrl+Alt+1` to `Ctrl+Alt+9` | Apply profile 1 to 9 |

You can also set keys for a specific noise mode, volume, play/pause, showing SC Flow and starting a break.

## Command line

Use these from scripts or a Stream Deck. SC Flow must already be running.

```text
SCFlow.exe status [--json]
SCFlow.exe nc on|ambient|wind|off|cycle
SCFlow.exe ambient <level>
SCFlow.exe profile <name or number>
SCFlow.exe eq <preset or saved curve name>
SCFlow.exe volume <number>|up|down
SCFlow.exe play|pause|next|previous
SCFlow.exe connect|disconnect|poweroff
SCFlow.exe break
SCFlow.exe firmware
SCFlow.exe show|mini
SCFlow.exe help
```

## Windows widgets

On Windows 11 you can pin one widget per headset, with battery, noise control, volume and playback.

The widget package isn't signed, so Windows Developer Mode must be on. Then open **Profiles & options** and choose **Add widgets**. Keep the `Widgets` folder next to `SCFlow.exe`.

## Firmware

> **Warning:** Installing firmware can leave headphones unusable if it is interrupted or the file is wrong. Firmware installation in SC Flow has been tested against simulated headsets only and is not confirmed on real hardware. If in doubt, use Sony's own app.

SC Flow never installs firmware by itself. If you go ahead, charge the headphones, keep them close to the PC and don't turn them off.

Firmware backups can contain Bluetooth pairing keys. Don't share them.

## Privacy and stored data

SC Flow has no account, ads or analytics. It contacts Sony's servers for two things:

- **Product pictures and colors**, looked up for your model and then kept on your PC
- **Firmware information**, when you ask for it or turn on the daily check

Everything else stays in `%APPDATA%\SCFlow`:

| Item | Contents |
| --- | --- |
| `settings.json` | Options, profiles, rules, shortcuts and known headphones |
| `history.json` | Listening activity |
| `models\` | Downloaded pictures and model list |
| `logs\` | Diagnostic logs, removed after 7 days |

Logs and the Diagnostics tab can include Bluetooth addresses, device names and track titles. Check them before posting them in an issue.

## Troubleshooting

**The headphones aren't listed.** Pair them in Windows Bluetooth settings first, then refresh the list.

**It won't connect.** Close Sony's app on your phone and any other connected device, then turn the headphones off and on.

**The app doesn't start.** Make sure you have the .NET 11 **Desktop** Runtime for x64, and that you extracted the whole zip.

**A setting is missing or greyed out.** The headphones don't support it, or another setting is blocking it.

**A shortcut does nothing.** Another program may already use it. **Profiles & options** shows any that aren't available.

**Music sounds like a phone call.** An app is using the headphones' microphone, so Windows switched to call audio. Choose another microphone in that app.

## Build from source

You need Windows and the [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0).

```powershell
.\Build-Windows.bat
```

The result is `Dist\SCFlow.exe`. Exit SC Flow first if it is running from that folder.

To run the tests:

```powershell
dotnet test Shared\tests\SCFlow.Protocol.Tests
dotnet test WindowsBuild\tests\SCFlow.Widgets.Tests
```

You can also open `WindowsBuild\SCFlow.slnx` in Visual Studio.

## Project layout

| Path | Contents |
| --- | --- |
| `Shared\src\SCFlow.Protocol` | Headphone protocol, device features and firmware code, with no Windows dependency |
| `Shared\tests` | Protocol tests |
| `Shared\tools` | Script that generates the protocol enums |
| `WindowsBuild\src\SCFlow.App` | Windows desktop app (WPF) |
| `WindowsBuild\src\SCFlow.Widgets` | Windows 11 widget provider |
| `WindowsBuild\tests` | Widget tests |

## License

SC Flow is released under the [GNU General Public License v3.0](LICENSE).
