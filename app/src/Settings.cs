using System;
using System.IO;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace La360sLcd
{
    public class AppSettings
    {
        public int Rotation { get; set; }          // 0, 90, 180, 270
        public int Brightness { get; set; }        // 0..100
        public int IntervalMs { get; set; }        // refresh period
        public bool Fahrenheit { get; set; }
        public bool ShowCpuTemp { get; set; }
        public bool ShowCpuLoad { get; set; }
        public bool ShowCpuFan { get; set; }
        public bool ShowCpuPower { get; set; }
        public bool ShowGpu { get; set; }
        public bool ShowRam { get; set; }
        public bool ShowClock { get; set; }
        public string BackgroundPath { get; set; } // PNG/JPG/BMP/GIF; empty = plain colour
        public int BackgroundDim { get; set; }     // 0..100 darkening over the background
        public string AccentColor { get; set; }    // #RRGGBB
        public int FontScale { get; set; }         // percent
        public bool CloseToTray { get; set; }
        public bool StartMinimized { get; set; }
        public string SamplerPath { get; set; }

        public AppSettings()
        {
            Rotation = 90; Brightness = 80; IntervalMs = 1000; Fahrenheit = false;
            ShowCpuTemp = true; ShowCpuLoad = true; ShowCpuFan = true; ShowCpuPower = true; ShowGpu = true; ShowRam = true; ShowClock = true;
            BackgroundPath = ""; BackgroundDim = 50; AccentColor = "#50DCFF"; FontScale = 100;
            CloseToTray = true; StartMinimized = false; SamplerPath = SensorSource.DefaultSamplerPath;
        }

        public static string AppDir { get { return Path.GetDirectoryName(Application.ExecutablePath); } }
        public static string FilePath { get { return Path.Combine(AppDir, "settings.json"); } }

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    AppSettings s = new JavaScriptSerializer().Deserialize<AppSettings>(File.ReadAllText(FilePath));
                    if (s != null) return s.Normalized();
                }
            }
            catch (Exception) { }
            AppSettings d = new AppSettings();
            try
            {   // first run after the script version: inherit its rotate.txt
                string rt = Path.Combine(AppDir, "rotate.txt");
                int v;
                if (File.Exists(rt) && int.TryParse(File.ReadAllText(rt).Trim(), out v)) d.Rotation = v;
            }
            catch (Exception) { }
            return d.Normalized();
        }

        public AppSettings Normalized()
        {
            if (Rotation != 0 && Rotation != 90 && Rotation != 180 && Rotation != 270) Rotation = 0;
            Brightness = Math.Max(0, Math.Min(100, Brightness));
            IntervalMs = Math.Max(500, Math.Min(10000, IntervalMs));
            BackgroundDim = Math.Max(0, Math.Min(100, BackgroundDim));
            FontScale = Math.Max(60, Math.Min(160, FontScale));
            if (BackgroundPath == null) BackgroundPath = "";
            if (string.IsNullOrEmpty(AccentColor)) AccentColor = "#50DCFF";
            if (string.IsNullOrEmpty(SamplerPath)) SamplerPath = SensorSource.DefaultSamplerPath;
            return this;
        }

        public void Save()
        {
            try { File.WriteAllText(FilePath, new JavaScriptSerializer().Serialize(this)); }
            catch (Exception) { }
        }

        public AppSettings Clone()
        {
            JavaScriptSerializer js = new JavaScriptSerializer();
            return js.Deserialize<AppSettings>(js.Serialize(this)).Normalized();
        }
    }
}
