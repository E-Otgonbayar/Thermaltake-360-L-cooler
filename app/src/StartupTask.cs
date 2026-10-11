using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

namespace La360sLcd
{
    /// <summary>"Start with Windows": a logon scheduled task running this exe with highest privileges.</summary>
    static class StartupTask
    {
        public const string TaskName = "LA360S LCD Monitor";

        public static bool IsEnabled()
        {
            string xml = Run("schtasks.exe", "/Query /TN \"" + TaskName + "\" /XML");
            return xml != null && xml.IndexOf(Application.ExecutablePath, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static void SetEnabled(bool on)
        {
            if (!on)
            {
                Run("schtasks.exe", "/Delete /TN \"" + TaskName + "\" /F");
                if (IsEnabled()) throw new Exception("could not remove the scheduled task");
                return;
            }
            string exe = Application.ExecutablePath;
            string existing = Run("schtasks.exe", "/Query /TN \"" + TaskName + "\" /XML");
            if (existing != null && existing.IndexOf("<Actions") >= 0 && existing.IndexOf(exe, StringComparison.OrdinalIgnoreCase) < 0)
                Run("schtasks.exe", "/End /TN \"" + TaskName + "\"");   // an older task (the script version) is running: stop it
            string ps = string.Join("\r\n", new string[] {
                "$user = \"$env:USERDOMAIN\\$env:USERNAME\"",
                "$action = New-ScheduledTaskAction -Execute '" + exe.Replace("'", "''") + "' -Argument '--minimized' -WorkingDirectory '" + Path.GetDirectoryName(exe).Replace("'", "''") + "'",
                "$trigger = New-ScheduledTaskTrigger -AtLogOn -User $user",
                "$settings = New-ScheduledTaskSettingsSet -ExecutionTimeLimit ([TimeSpan]::Zero) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -RestartCount 99 -RestartInterval (New-TimeSpan -Minutes 1) -MultipleInstances IgnoreNew -StartWhenAvailable",
                "$principal = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Highest",
                "Register-ScheduledTask -TaskName '" + TaskName + "' -Action $action -Trigger $trigger -Settings $settings -Principal $principal -Force | Out-Null"
            });
            string file = Path.Combine(Path.GetTempPath(), "la360s_register_task.ps1");
            File.WriteAllText(file, ps);
            string output = Run("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + file + "\"");
            if (!IsEnabled()) throw new Exception("task registration failed" + (string.IsNullOrEmpty(output) ? "" : ": " + output.Trim()));
        }

        static string Run(string exe, string args)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(exe, args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    string o = p.StandardOutput.ReadToEnd();
                    string e = p.StandardError.ReadToEnd();
                    p.WaitForExit(60000);
                    return o + e;
                }
            }
            catch (Exception) { return null; }
        }
    }
}
