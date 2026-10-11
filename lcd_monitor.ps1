# LA360-S pump-head LCD driver (TURZX WCH-family 2.4" 240x320 module, USB VID_43A8 PID_0E5E)
# Renders live CPU/GPU stats and pushes them to the screen about once per second.
# Sensor data comes from Thermaltake's bundled HWiNFO sampler (SystemInfos.exe), which this
# script starts if it is not running (it needs admin rights, so run this script elevated).
param(
    [int]$Rotate = 0,          # 0, 90, 180 or 270 degrees (host-side rotation of the rendered image)
    [int]$Brightness = 80,     # 0-100
    [int]$IntervalMs = 1000,
    [int]$MaxIterations = 0    # 0 = run forever; >0 = stop after N frames (for testing)
)
$ErrorActionPreference = 'Continue'
$BaseDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$LogFile = Join-Path $BaseDir 'lcd_monitor.log'
function Log([string]$m) {
    try {
        if ((Test-Path $LogFile) -and ((Get-Item $LogFile).Length -gt 1MB)) { Clear-Content $LogFile }
        "$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') $m" | Add-Content -Path $LogFile -Encoding UTF8
    } catch {}
}

Add-Type -AssemblyName System.Drawing
Add-Type @"
using System; using System.Text; using System.Threading; using System.Runtime.InteropServices; using Microsoft.Win32.SafeHandles; using System.Security.Cryptography;
public class LcdWch {
 [DllImport("kernel32.dll", SetLastError=true, CharSet=CharSet.Unicode)] static extern SafeFileHandle CreateFile(string n, uint access, uint share, IntPtr sa, uint disp, uint flags, IntPtr t);
 [DllImport("winusb.dll", SetLastError=true)] static extern bool WinUsb_Initialize(SafeFileHandle h, out IntPtr ih);
 [DllImport("winusb.dll", SetLastError=true)] static extern bool WinUsb_Free(IntPtr ih);
 [DllImport("winusb.dll", SetLastError=true)] static extern bool WinUsb_WritePipe(IntPtr ih, byte pipe, byte[] buf, uint len, out uint xfer, IntPtr ov);
 [DllImport("winusb.dll", SetLastError=true)] static extern bool WinUsb_ReadPipe(IntPtr ih, byte pipe, byte[] buf, uint len, out uint xfer, IntPtr ov);
 [DllImport("winusb.dll", SetLastError=true)] static extern bool WinUsb_SetPipePolicy(IntPtr ih, byte pipe, uint policy, uint len, ref uint val);
 [DllImport("winusb.dll", SetLastError=true)] static extern bool WinUsb_ResetPipe(IntPtr ih, byte pipe);
 SafeFileHandle h; IntPtr ih; public string LastError = "";
 static readonly byte[] KEY = {65,95,217,250,19,66,88,183};
 static byte[] Des(byte[] d8, bool enc) { using (var des = new DESCryptoServiceProvider()) { des.Mode = CipherMode.ECB; des.Padding = PaddingMode.None; des.Key = KEY; var t = enc ? des.CreateEncryptor() : des.CreateDecryptor(); return t.TransformFinalBlock(d8, 0, 8); } }
 void SetTimeout(byte pipe, uint ms) { WinUsb_SetPipePolicy(ih, pipe, 0x03, 4, ref ms); }
 public bool IsOpen { get { return ih != IntPtr.Zero; } }
 public bool Open(string path) {
  Close();
  h = CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
  if (h.IsInvalid) { LastError = "CreateFile err " + Marshal.GetLastWin32Error(); h = null; return false; }
  IntPtr tmp; if (!WinUsb_Initialize(h, out tmp)) { LastError = "WinUsb_Initialize err " + Marshal.GetLastWin32Error(); h.Close(); h = null; return false; }
  ih = tmp; uint one = 1; WinUsb_SetPipePolicy(ih, 0x82, 0x02, 1, ref one); WinUsb_SetPipePolicy(ih, 0x02, 0x02, 1, ref one); WinUsb_SetPipePolicy(ih, 0x82, 0x05, 1, ref one); SetTimeout(0x02, 3000); SetTimeout(0x82, 500); return true; }
 public void Close() { if (ih != IntPtr.Zero) { WinUsb_Free(ih); ih = IntPtr.Zero; } if (h != null) { h.Close(); h = null; } }
 bool Write(byte[] data, int off, int len) { byte[] tmp = data; if (off != 0 || len != data.Length) { tmp = new byte[len]; Array.Copy(data, off, tmp, 0, len); } uint w; if (!WinUsb_WritePipe(ih, 0x02, tmp, (uint)len, out w, IntPtr.Zero)) { LastError = "write err " + Marshal.GetLastWin32Error(); WinUsb_ResetPipe(ih, 0x02); return false; } return w == len; }
 public byte[] ReadStatus(uint timeoutMs) { SetTimeout(0x82, timeoutMs); var buf = new byte[512]; uint r; if (!WinUsb_ReadPipe(ih, 0x82, buf, 512, out r, IntPtr.Zero)) { int e = Marshal.GetLastWin32Error(); if (e != 121) WinUsb_ResetPipe(ih, 0x82); return null; } var o = new byte[r]; Array.Copy(buf, o, r); if (r >= 10) { var c = new byte[8]; Array.Copy(o, 2, c, 0, 8); var d = Des(c, false); Array.Copy(d, 0, o, 2, 8); } return o; }
 public byte[] Cmd(byte cmd, byte arg) { var p = new byte[32]; p[0] = 0xAA; p[1] = 0x55; var d = new byte[8]; d[0] = cmd; d[1] = arg; Array.Copy(Des(d, true), 0, p, 2, 8); p[10] = 1; p[31] = 0xBB; if (!Write(p, 0, 32)) return null; Thread.Sleep(1); return ReadStatus(500); }
 public bool SendImage(byte[] bgr) {
  for (int i = 0; i < 50; i++) { var s = ReadStatus(100); if (s == null || s.Length < 3 || s[2] != 0x60) break; Thread.Sleep(1); }
  int n = (bgr.Length + 479) / 480; var buf = new byte[n * 512];
  for (int i = 0; i < n; i++) { int o = i * 512; buf[o] = 0xAA; buf[o+1] = 0x55; buf[o+10] = 2; buf[o+11] = (byte)((i + 1) >> 8); buf[o+12] = (byte)((i + 1) & 0xFF); buf[o+31] = 0xBB; int len = Math.Min(480, bgr.Length - i * 480); Array.Copy(bgr, i * 480, buf, o + 32, len); }
  if (Cmd(88, 0) == null) return false; Thread.Sleep(300);
  int off = 0; while (off < buf.Length) { int sz = Math.Min(4096, buf.Length - off); if (!Write(buf, off, sz)) return false; off += sz; }
  return true; } }
"@

# --- device path: find the screen by its USB IDs (serial number may differ between units)
function Get-DevicePath {
    $base = 'HKLM:\SYSTEM\CurrentControlSet\Enum\USB\VID_43A8&PID_0E5E'
    $inst = Get-ChildItem $base -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $inst) { return $null }
    $serial = $inst.PSChildName.ToLower()
    $guid = (Get-ItemProperty "$($inst.PSPath)\Device Parameters" -Name DeviceInterfaceGUIDs -ErrorAction SilentlyContinue).DeviceInterfaceGUIDs
    if ($guid -is [array]) { $guid = $guid[0] }
    if (-not $guid) { $guid = '{12345678-1234-1344-1234-123456789abc}' }
    return "\\?\USB#VID_43A8&PID_0E5E#$serial#$($guid.ToLower())"
}

# --- sensor sampler (Thermaltake-bundled HWiNFO SDK sampler, writes JSON to %TEMP%\TT_SEGMENT_LCD_SERIES.bin)
$SamplerExe = 'C:\Program Files\TT SEGMENT LCD SERIES\resources\main\SDK\VC#\SystemInfos\vs2008\bin\Release\SystemInfos.exe'
$SensorFile = Join-Path $env:TEMP 'TT_SEGMENT_LCD_SERIES.bin'
function Ensure-Sampler {
    if (Get-Process -Name SystemInfos -ErrorAction SilentlyContinue) { return }
    if (-not (Test-Path $SamplerExe)) { Log "sampler not found: $SamplerExe"; return }
    try { Start-Process -FilePath $SamplerExe -WorkingDirectory (Split-Path $SamplerExe) -WindowStyle Hidden; Log 'started SystemInfos.exe' } catch { Log "cannot start sampler: $($_.Exception.Message)" }
}
function Pick($list, [string]$pattern) {
    if (-not $list) { return $null }
    $i = $list | Where-Object { $_.sensorname -match $pattern } | Select-Object -First 1
    if ($i) { return [double]$i.value } else { return $null }
}
# The sampler writes through a memory-mapped file, so the file timestamp never changes;
# freshness is judged by whether the JSON content changed within the last 20 seconds.
$script:LastJson = ''; $script:LastChange = [DateTime]::MinValue
function Read-Sensors {
    $r = @{ fresh = $false }
    try {
        if (-not (Test-Path $SensorFile)) { return $r }
        $fs = [System.IO.File]::Open($SensorFile, 'Open', 'Read', 'ReadWrite')
        try { $br = New-Object System.IO.BinaryReader($fs); $len = $br.ReadInt32(); if ($len -le 0 -or $len -gt 65532) { return $r }; $json = [System.Text.Encoding]::UTF8.GetString($br.ReadBytes($len)) } finally { $fs.Close() }
        if ($json -ne $script:LastJson) { $script:LastJson = $json; $script:LastChange = Get-Date }
        $age = (Get-Date) - $script:LastChange
        $o = $json | ConvertFrom-Json
        $r.cpuTemp  = Pick $o.cpuLayout.temperature_list 'Tctl/Tdie'
        if ($null -eq $r.cpuTemp) { $r.cpuTemp = Pick $o.cpuLayout.temperature_list '.' }
        $r.cpuUsage = Pick $o.cpuLayout.utilization_list 'Total CPU Usage'
        $r.cpuFan   = Pick $o.cpuLayout.fanSpeed_list '.'
        $r.cpuPower = Pick $o.cpuLayout.powerDraw_list 'Package Power'
        $r.gpuTemp  = Pick $o.graphics.temperature_list 'NVIDIA.*GPU Temperature'
        if ($null -eq $r.gpuTemp) { $r.gpuTemp = Pick $o.graphics.temperature_list 'GPU Temperature' }
        $r.gpuLoad  = Pick $o.graphics.utilization_list 'NVIDIA.*GPU Core Load'
        $r.ramUsed  = Pick $o.memLayout.utilization_list '.'
        $r.fresh = ($age.TotalSeconds -lt 20) -and ($script:LastChange -ne [DateTime]::MinValue)
    } catch { Log "sensor read error: $($_.Exception.Message)" }
    return $r
}

# --- rendering (240x320 portrait, designed for the round pump-head window)
$FontBig   = New-Object System.Drawing.Font 'Segoe UI', 52, ([System.Drawing.FontStyle]::Bold)
$FontMid   = New-Object System.Drawing.Font 'Segoe UI', 17, ([System.Drawing.FontStyle]::Bold)
$FontSmall = New-Object System.Drawing.Font 'Segoe UI', 12
$FontTiny  = New-Object System.Drawing.Font 'Segoe UI', 10
$Center = New-Object System.Drawing.StringFormat; $Center.Alignment = 'Center'
$Deg = [string][char]176   # degree sign built from its code so the file's text encoding cannot mangle it
function Fmt($v, [string]$unit, [int]$digits = 0) { if ($null -eq $v) { return '--' } else { return ('{0:F' + $digits + '}{1}') -f $v, $unit } }
function TempColor($t) { if ($null -eq $t) { return [System.Drawing.Color]::Gray }; if ($t -ge 85) { return [System.Drawing.Color]::FromArgb(255,70,70) }; if ($t -ge 70) { return [System.Drawing.Color]::Orange }; return [System.Drawing.Color]::FromArgb(80,220,255) }
$FontBigL = New-Object System.Drawing.Font 'Segoe UI', 42, ([System.Drawing.FontStyle]::Bold)
function Render($s) {
    # The panel scans as 240x320 portrait. For sideways mounting (rotate 90/270) the picture is
    # composed in landscape (320x240) so text reads upright, then rotated into the panel's frame.
    $landscape = ($Rotate -eq 90 -or $Rotate -eq 270)
    $W = if ($landscape) { 320 } else { 240 }; $H = if ($landscape) { 240 } else { 320 }
    $bmp = New-Object System.Drawing.Bitmap $W, $H, ([System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAliasGridFit'
    $g.Clear([System.Drawing.Color]::Black)
    $white = [System.Drawing.Brushes]::White; $gray = [System.Drawing.Brushes]::Silver
    $tb = New-Object System.Drawing.SolidBrush (TempColor $s.cpuTemp)
    $gb = New-Object System.Drawing.SolidBrush (TempColor $s.gpuTemp)
    $bar = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(80,220,255))
    $u = $s.cpuUsage; if ($null -eq $u) { $u = 0 }; $u = [Math]::Min(100, [Math]::Max(0, $u))
    if ($landscape) {
        # left half: CPU hero; right half: the rest
        $g.DrawString('CPU', $FontSmall, $gray, 85, 26, $Center)
        $g.DrawString((Fmt $s.cpuTemp $Deg), $FontBigL, $tb, 85, 44, $Center)
        $g.DrawString(("LOAD " + (Fmt $s.cpuUsage '%')), $FontMid, $white, 85, 128, $Center)
        $g.FillRectangle([System.Drawing.Brushes]::DimGray, 20, 162, 130, 10)
        $g.FillRectangle($bar, 20, 162, [int](130 * $u / 100), 10)
        $g.DrawString(("PWR " + (Fmt $s.cpuPower ' W')), $FontSmall, $gray, 85, 182, $Center)
        $g.DrawString(("FAN " + (Fmt $s.cpuFan ' RPM')), $FontMid, $white, 240, 40, $Center)
        $g.DrawString('GPU', $FontSmall, $gray, 240, 82, $Center)
        $g.DrawString(((Fmt $s.gpuTemp $Deg) + "  " + (Fmt $s.gpuLoad '%')), $FontMid, $gb, 240, 100, $Center)
        $g.DrawString(("RAM " + (Fmt $s.ramUsed '%')), $FontMid, $white, 240, 140, $Center)
        $g.DrawString((Get-Date -Format 'HH:mm'), $FontSmall, $gray, 240, 182, $Center)
        if (-not $s.fresh) { $g.DrawString('no sensor data', $FontTiny, [System.Drawing.Brushes]::OrangeRed, 160, 2, $Center) }
    } else {
        $g.DrawString('CPU', $FontSmall, $gray, 120, 22, $Center)
        $g.DrawString((Fmt $s.cpuTemp $Deg), $FontBig, $tb, 120, 38, $Center)
        $g.DrawString(("LOAD " + (Fmt $s.cpuUsage '%')), $FontMid, $white, 120, 120, $Center)
        $g.FillRectangle([System.Drawing.Brushes]::DimGray, 40, 152, 160, 10)
        $g.FillRectangle($bar, 40, 152, [int](160 * $u / 100), 10)
        $g.DrawString(("FAN " + (Fmt $s.cpuFan ' RPM')), $FontMid, $white, 120, 172, $Center)
        $g.DrawString(("PWR " + (Fmt $s.cpuPower ' W')), $FontSmall, $gray, 120, 203, $Center)
        $g.DrawString(("GPU " + (Fmt $s.gpuTemp $Deg) + "  " + (Fmt $s.gpuLoad '%')), $FontMid, $gb, 120, 228, $Center)
        $g.DrawString(("RAM " + (Fmt $s.ramUsed '%')), $FontSmall, $gray, 120, 260, $Center)
        $g.DrawString((Get-Date -Format 'HH:mm'), $FontTiny, $gray, 120, 290, $Center)
        if (-not $s.fresh) { $g.DrawString('no sensor data', $FontTiny, [System.Drawing.Brushes]::OrangeRed, 120, 2, $Center) }
    }
    $g.Dispose(); $tb.Dispose(); $gb.Dispose(); $bar.Dispose()
    switch ($Rotate) { 90 { $bmp.RotateFlip('Rotate90FlipNone') } 180 { $bmp.RotateFlip('Rotate180FlipNone') } 270 { $bmp.RotateFlip('Rotate270FlipNone') } }
    if ($bmp.Width -ne 240 -or $bmp.Height -ne 320) { $b2 = New-Object System.Drawing.Bitmap 240, 320, ([System.Drawing.Imaging.PixelFormat]::Format24bppRgb); $g2 = [System.Drawing.Graphics]::FromImage($b2); $g2.DrawImage($bmp, 0, 0, 240, 320); $g2.Dispose(); $bmp.Dispose(); $bmp = $b2 }
    $rect = New-Object System.Drawing.Rectangle 0, 0, 240, 320
    $bd = $bmp.LockBits($rect, [System.Drawing.Imaging.ImageLockMode]::ReadOnly, [System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
    $raw = New-Object byte[] ($bd.Stride * 320)
    [System.Runtime.InteropServices.Marshal]::Copy($bd.Scan0, $raw, 0, $raw.Length)
    $bmp.UnlockBits($bd); $bmp.Dispose()
    return $raw
}

# --- main loop
Log "lcd_monitor starting (rotate=$Rotate brightness=$Brightness interval=$IntervalMs)"
$dev = New-Object LcdWch
$iter = 0; $lastSamplerCheck = [DateTime]::MinValue; $failures = 0
while ($true) {
    try {
        if (((Get-Date) - $lastSamplerCheck).TotalSeconds -gt 30) { Ensure-Sampler; $lastSamplerCheck = Get-Date }
        if (-not $dev.IsOpen) {
            $path = Get-DevicePath
            if ($path -and $dev.Open($path)) {
                Log "screen opened: $path"
                $null = $dev.Cmd(112, 0)
                $null = $dev.Cmd(84, [byte][Math]::Min(100, [Math]::Max(0, $Brightness)))
            } else { if ($failures % 12 -eq 0) { Log "screen not available ($($dev.LastError)); retrying" }; $failures++; Start-Sleep -Seconds 5; continue }
        }
        # live orientation override: a file named rotate.txt next to this script containing 0, 90, 180 or 270
        $cfg = Join-Path $BaseDir 'rotate.txt'
        if (Test-Path $cfg) { $v = (Get-Content $cfg -Raw -ErrorAction SilentlyContinue); if ($v) { $v = $v.Trim(); if ($v -match '^(0|90|180|270)$' -and [int]$v -ne $Rotate) { $Rotate = [int]$v; Log "rotation set to $Rotate (rotate.txt)" } } }
        $s = Read-Sensors
        $raw = Render $s
        if ($dev.SendImage($raw)) { $failures = 0 } else { Log "send failed: $($dev.LastError)"; $failures++; $dev.Close(); Start-Sleep -Seconds 2 }
        $iter++
        if ($MaxIterations -gt 0 -and $iter -ge $MaxIterations) { Log "stopping after $iter frames"; break }
        Start-Sleep -Milliseconds $IntervalMs
    } catch { Log "loop error: $($_.Exception.Message)"; Start-Sleep -Seconds 2 }
}
$dev.Close()
