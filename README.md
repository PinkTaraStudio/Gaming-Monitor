# Gaming Monitor

**Your PC at a glance, right on the Windows taskbar.** Temperatures, memory, and how much battery your wireless controller, mouse and headset have left. With a shutdown timer and a Game Mode that frees memory before you play.

🇪🇸 [Leer en español](README.es.md)

### [⬇ Download the latest version](../../releases/latest)

![Gaming Monitor](docs/screenshots/overview.en.png)

## What it does

- **On your taskbar.** CPU and GPU temperature and usage, RAM, VRAM, USB devices, displays and Bluetooth. Hover to see a card with the details. You choose what shows and in which order.
- **Batteries.** Wireless controllers, mice, keyboards and headsets, with history and estimated time left. A battery only takes up space while that device is connected.
- **Floating widgets.** The same readings anywhere on the screen, joined or separate.
- **Shutdown timer.** Shut down, restart, sleep or hibernate with a countdown or by day of the week. It warns you one minute before and never force-closes anything.
- **Game Mode.** Shows which open programs are using memory and closes only the ones you pick, asking them politely.
- **Your colours.** Pastel multicolour, glass, dark or light. Every indicator can have its own colour.
- **Alerts.** Low battery, high temperature, memory almost full.

| | |
|---|---|
| ![Taskbar and widgets](docs/screenshots/taskbar.en.png) | ![Appearance](docs/screenshots/appearance.en.png) |
| ![Devices](docs/screenshots/devices.en.png) | ![Shutdown timer and Game Mode](docs/screenshots/windows.en.png) |

*The readings in these pictures are examples.*

## Which batteries it can read

| Device | How |
|---|---|
| Xbox controllers and compatible ones | Exact over Bluetooth; four levels with the USB adapter, because that is all Windows gives |
| DualSense, DualSense Edge, DualShock 4 | By cable. Over Bluetooth, only while a game or Steam is using the controller in full mode |
| Logitech mice, keyboards and headsets | With their USB receiver or cable (HID++ 2.0 models) |
| Razer mice and keyboards | With their USB receiver or cable |
| Other mice, keyboards and headsets | Over Bluetooth LE, if the device reports its battery |

Reading Logitech and Razer mice is new in this version and has not been tried on every model. If yours doesn't show up, please open an *Issue* with its exact name.

## Install

1. Download the ZIP from **Releases**.
2. Extract the whole folder wherever you like. Don't open the app from inside the ZIP.
3. Open `GamingMonitor.exe`.

You need Windows 10 (2004 or later) or Windows 11, 64-bit, and the [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0). If it's missing, Windows tells you and gives you the link.

The app isn't digitally signed, so Windows SmartScreen may show a warning the first time.

**Language:** English and Spanish. Change it in *Alerts and settings → Language*.

### If the CPU temperature shows “N/A”

That sensor needs the free [PawnIO](https://github.com/namazso/PawnIO.Setup/releases) driver and administrator permission. Click the CPU temperature and the app walks you through it. Everything else works without either.

## Privacy

No accounts, ads or tracking. Your readings and settings stay on your PC, in `%LocalAppData%\PinkTaraStudio\GamingMonitorPublic`. The only thing it asks the internet for is whether Windows has updates, through Windows itself.

## Uninstall

Turn off *Start with Windows* in the settings, choose *Exit* from the tray icon and delete the folder.

## Build it yourself

With the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0):

```
dotnet publish src/GamingMonitor.App -c Release -o out
```

The code comments are in Spanish. The Spanish text is the original, and `Services/L.English.cs` holds the English one.

## Credits and license

Made by **PinkTara Studio**. The code was written with AI assistants, including Claude (Anthropic).

Licensed under the [GPL-3.0](LICENSE). It uses other people's work, listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). Windows, Xbox, PlayStation, Logitech and Razer belong to their owners; this project isn't affiliated with them.
