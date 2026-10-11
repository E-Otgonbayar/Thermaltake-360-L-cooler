# Builds LA360S-LCD.exe with the C# compiler that ships with Windows (.NET Framework 4.8). No SDK needed.
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$src = Join-Path $here 'src'
$out = Join-Path (Split-Path -Parent $here) 'LA360S-LCD.exe'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "C# compiler not found at $csc" }

# application icon (generated once): a dark disc with a cyan ring and a temperature readout
Add-Type -AssemblyName System.Drawing
$ico = Join-Path $here 'app.ico'
if (-not (Test-Path $ico)) {
    $bmp = New-Object System.Drawing.Bitmap 48, 48
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAliasGridFit'
    $g.Clear([System.Drawing.Color]::Transparent)
    $g.FillEllipse([System.Drawing.Brushes]::Black, 1, 1, 46, 46)
    $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(80, 220, 255)), 4
    $g.DrawEllipse($pen, 5, 5, 38, 38)
    $font = New-Object System.Drawing.Font 'Segoe UI', 14, ([System.Drawing.FontStyle]::Bold)
    $sf = New-Object System.Drawing.StringFormat; $sf.Alignment = 'Center'; $sf.LineAlignment = 'Center'
    $g.DrawString('67', $font, [System.Drawing.Brushes]::White, (New-Object System.Drawing.RectangleF 0, 1, 48, 48), $sf)
    $g.Dispose()
    $icon = [System.Drawing.Icon]::FromHandle($bmp.GetHicon())
    $fs = [System.IO.File]::Create($ico); $icon.Save($fs); $fs.Close()
}

$files = Get-ChildItem $src -Filter *.cs | ForEach-Object { $_.FullName }
$refs = @('System.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll', 'System.Web.Extensions.dll') | ForEach-Object { "/r:$_" }
$args = @('/nologo', '/target:winexe', '/optimize+', "/out:$out", "/win32icon:$ico", "/win32manifest:$(Join-Path $here 'app.manifest')") + $refs + $files
& $csc @args
if ($LASTEXITCODE -ne 0) { throw "build failed (exit $LASTEXITCODE)" }
Write-Host "Built $out"
