# LA360S-LCD

Live CPU/GPU stats on the 2.4" pump-head screen of a Thermaltake **LA360-S ARGB Sync** AIO
(CL-W462-PL12SW-A) whose screen module is a **TURZX "WCH-family" 240x320 panel**
(USB `VID_43A8&PID_0E5E`, reported as `TURZX-24inch-r`).

Thermaltake's "TT SEGMENT LCD" software only talks to a different screen module (HID,
vendor `0x5131`), and TURZX's own app ships no 240x320 theme, so this unit stayed on the boot
logo forever. This script drives the panel directly over WinUSB and pushes a rendered image
about once per second.

![layout](https://img.shields.io/badge/screen-240x320-blue) ![platform](https://img.shields.io/badge/Windows-10%2F11-lightgrey)

## What it shows

CPU temperature (Tctl/Tdie, colour-coded), CPU load with a bar, CPU fan RPM (the header the
AIO is plugged into), CPU package power, GPU temperature and load, RAM usage, and the clock.
Portrait and landscape layouts are included; rotation is a live setting.

## Requirements

- Windows 10/11, Windows PowerShell 5.1 (built in).
- The screen's USB lead on a motherboard USB 2.0 header. Windows binds it to WinUSB
  automatically; no driver install.
- **Sensor source:** Thermaltake's *TT SEGMENT LCD Software* must be installed
  (download from thermaltake.com/pages/downloads). The script does not use that app; it only
  launches the HWiNFO-SDK sampler bundled inside it
  (`...\resources\main\SDK\VC#\SystemInfos\vs2008\bin\Release\SystemInfos.exe`), which
  publishes sensor JSON to `%TEMP%\TT_SEGMENT_LCD_SERIES.bin` every second. That sampler
  needs administrator rights, which is why the scheduled task runs elevated.

## Install

1. Copy this folder somewhere permanent (for example `Documents\LA360S-LCD`).
2. Right-click `install_task.ps1` → *Run with PowerShell* (it asks for elevation) — or from an
   elevated PowerShell: `powershell -ExecutionPolicy Bypass -File .\install_task.ps1`.
   This registers the scheduled task **"LA360S LCD Monitor"** (at logon, highest privileges,
   auto-restart) and starts it.
3. The screen should switch from the Thermaltake logo to live stats within a few seconds.

To remove: `Unregister-ScheduledTask -TaskName 'LA360S LCD Monitor' -Confirm:$false`.

## Configuration

| Setting | Where | Notes |
|---|---|---|
| Rotation | `rotate.txt` next to the script: `0`, `90`, `180` or `270` | Re-read every second; 90/270 use the landscape layout. |
| Brightness | `-Brightness 0..100` argument of the task action (default 80) | Edit in Task Scheduler or re-run the installer after changing `install_task.ps1`. |
| Refresh | `-IntervalMs` (default 1000) | One frame takes ~0.5 s to transfer. |
| Log | `lcd_monitor.log` next to the script | Trimmed automatically at 1 MB. |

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
  (1-based, big-endian) … [31]=BB` with the pixels at offset 32. 480 frames per image,
  written in 4096-byte chunks.

The sibling Ingenic-based TURZX panels (`1cbe:xxxx`) use a different protocol that is
documented by the [turing-smart-screen-python](https://github.com/mathoudebine/turing-smart-screen-python)
and [turing-monitor](https://github.com/jijiechen/turing-monitor) projects; this module does
not answer that protocol.

## Disclaimer

Unofficial, not affiliated with Thermaltake or TURZX. It only sends display data to the
screen; it does not flash firmware. Use at your own risk.
