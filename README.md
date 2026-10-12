# LA360S-LCD

Live CPU/GPU stats on the 2.4" pump-head screen of a Thermaltake **LA360-S ARGB Sync** AIO
(CL-W462-PL12SW-A) whose screen module is a **TURZX "WCH-family" 240x320 panel**
(USB `VID_43A8&PID_0E5E`, reported as `TURZX-24inch-r`).

Thermaltake's "TT SEGMENT LCD" software only talks to a different screen module (HID,
vendor `0x5131`), and TURZX's own app ships no 240x320 theme, so this unit stayed on the boot
logo forever. This project drives the panel directly over WinUSB and pushes a rendered image
about once per second.

![screen](https://img.shields.io/badge/screen-240x320-blue) ![platform](https://img.shields.io/badge/Windows-10%2F11-lightgrey)

## The app: `LA360S-LCD.exe`

A small Windows application (tray icon + settings window) with a live preview of the screen and:

- rotation (0/90/180/270), brightness, refresh interval
- which stats to show: CPU temperature (colour-coded), CPU load bar, CPU fan RPM, CPU power,
  GPU temperature/load, RAM, clock; °C or °F; text size; accent colour
- a background picture (PNG/JPG/BMP) or an **animated GIF** behind the stats, with a darkening
  slider; the refresh interval goes down to ~30 ms, so GIFs play at their natural speed
- "Start with Windows" (registers a logon task running as administrator), start minimized,
  close-to-tray; pause/resume from the tray menu

Settings are saved to `settings.json` next to the exe and applied immediately.

### Requirements

- Windows 10/11 (uses the .NET Framework 4.8 that is part of Windows — nothing to install).
- The screen's USB lead on a motherboard USB 2.0 header. Windows binds it to WinUSB
  automatically; no driver install.
- **Sensor source:** Thermaltake's *TT SEGMENT LCD Software* must be installed
  (thermaltake.com/pages/downloads). The app does not use that program itself; it only launches
  the HWiNFO-SDK sampler bundled inside it
  (`...\resources\main\SDK\VC#\SystemInfos\vs2008\bin\Release\SystemInfos.exe`), which publishes
  sensor JSON to `%TEMP%\TT_SEGMENT_LCD_SERIES.bin` every second. That sampler needs administrator
  rights, which is why the app runs elevated.

### Install

1. Build (see below) or copy `LA360S-LCD.exe` somewhere permanent (e.g. `Documents\LA360S-LCD`).
2. Run it, accept the elevation prompt, tick **Start with Windows**. Done.

### Build from source

No SDK needed — `app\build.ps1` uses the C# compiler that ships with Windows:

```powershell
powershell -ExecutionPolicy Bypass -File .\app\build.ps1
```

Sources are in `app\src` (C# 5, WinForms): `LcdDevice.cs` (USB protocol), `Sensors.cs`,
`Renderer.cs`, `Engine.cs`, `MainForm.cs`, `StartupTask.cs`, `Settings.cs`, `Program.cs`.

## The script version (`lcd_monitor.ps1`)

The original PowerShell implementation is kept for reference and for headless use; `install_task.ps1`
registers it as a logon task. Rotation for the script comes from `rotate.txt`. Use either the app
or the script, not both — only one program can hold the screen open.

## How it talks to the screen (for the curious)

Recovered by decompiling TURZX's official app (dnSpy) and verified on the hardware.

- One vendor-class USB interface, bulk OUT `0x02`, bulk IN `0x82`, 512-byte packets.
- **Command packet (32 bytes):** `AA 55` + DES-ECB(no padding, key `41 5F D9 FA 13 42 58 B7`)
  of `[cmd, arg, 0,0,0,0,0,0]` at bytes 2..9, byte 10 = `01`, byte 31 = `BB`.
  Reply is 32 bytes `CC 55 …` with bytes 2..9 DES-encrypted the same way (`0x60` at byte 2 = busy).
- Commands seen: `64` model query (reply byte 2 = `'A'`, byte 5 = model code), `112` start,
  `88` reset image memory (send before every image, then wait 300 ms), `84` brightness,
  `86` rotation, `56` stop video.
- **Image:** raw 24-bit BGR (GDI+ `Format24bppRgb`, 240x320, stride 720) cut into 480-byte
  slices; each slice goes in a 512-byte frame `AA 55 00 … [10]=02 [11..12]=frame index
  (1-based, big-endian) … [31]=BB` with the pixels at offset 32. 480 frames per image.
  A full image transfers in about 25 ms and the panel answers with a status packet
  (`CC 55 62 …`), so 20–30 updates per second are possible. Command `88` (reset image memory,
  then wait 300 ms) is only needed as error recovery after a failed transfer — sending it before
  every image, as an early version of this project did, costs 0.3 s per frame for nothing.
- **Warm-reboot trap:** the USB header's 5 V never drops across a restart, so the panel's
  firmware survives it. If the PC restarts while the panel is mid-stream, the firmware wedges:
  it still replies to commands and acks every image with `CC 55 62`, but keeps showing its boot
  logo, and only cutting power at the PSU recovers it. The app therefore quiesces the panel
  (stop video `56`, reset image memory `88`, settle 300 ms) when Windows signals a
  shutdown/restart, and runs the same sequence whenever it opens the panel.

The sibling Ingenic-based TURZX panels (`1cbe:xxxx`) use a different protocol that is
documented by the [turing-smart-screen-python](https://github.com/mathoudebine/turing-smart-screen-python)
and [turing-monitor](https://github.com/jijiechen/turing-monitor) projects; this module does
not answer that protocol.

## Disclaimer

Unofficial, not affiliated with Thermaltake or TURZX. It only sends display data to the
screen; it does not flash firmware. Use at your own risk.
