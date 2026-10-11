# Registers (or re-registers) the "LA360S LCD Monitor" scheduled task for lcd_monitor.ps1 in this
# folder and starts it. Needs administrator rights; it re-launches itself elevated if necessary.
param([int]$Brightness = 80)
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$script = Join-Path $here 'lcd_monitor.ps1'
if (-not (Test-Path $script)) { Write-Error "lcd_monitor.ps1 not found next to this installer"; exit 1 }

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    Start-Process powershell.exe -Verb RunAs -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$($MyInvocation.MyCommand.Path)`" -Brightness $Brightness"
    exit
}

$taskName = 'LA360S LCD Monitor'
$user = "$env:USERDOMAIN\$env:USERNAME"
$action = New-ScheduledTaskAction -Execute 'powershell.exe' -Argument ("-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$script`" -Brightness $Brightness")
$trigger = New-ScheduledTaskTrigger -AtLogOn -User $user
$settings = New-ScheduledTaskSettingsSet -ExecutionTimeLimit ([TimeSpan]::Zero) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -RestartCount 99 -RestartInterval (New-TimeSpan -Minutes 1) -MultipleInstances IgnoreNew -StartWhenAvailable
$principal = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Highest

Stop-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue
Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $trigger -Settings $settings -Principal $principal -Force | Out-Null
Start-ScheduledTask -TaskName $taskName
Write-Host "Task '$taskName' registered and started. Log: $(Join-Path $here 'lcd_monitor.log')"
Start-Sleep -Seconds 3
