using System;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("LA360S LCD")]
[assembly: AssemblyProduct("LA360S LCD")]
[assembly: AssemblyDescription("Live stats on the Thermaltake LA360-S pump-head screen")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace La360sLcd
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            bool created;
            using (Mutex mutex = new Mutex(true, "Local\\LA360S_LCD_App", out created))
            {
                if (!created)
                {
                    MessageBox.Show("LA360S LCD is already running - look for its icon in the system tray.", "LA360S LCD", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                bool minimized = Array.Exists(args, delegate(string a) { return a.Equals("--minimized", StringComparison.OrdinalIgnoreCase); });
                Application.Run(new MainForm(minimized));
                GC.KeepAlive(mutex);
            }
        }
    }
}
