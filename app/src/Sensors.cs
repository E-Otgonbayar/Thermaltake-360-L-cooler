using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace La360sLcd
{
    public class SensorData
    {
        public double? CpuTemp, CpuLoad, CpuFan, CpuPower, GpuTemp, GpuLoad, RamUsed;
        public bool Fresh;
    }

    /// <summary>
    /// Reads the sensor JSON that Thermaltake's bundled HWiNFO-SDK sampler (SystemInfos.exe) publishes
    /// through a memory-mapped file every second, and keeps that sampler running.
    /// </summary>
    public class SensorSource
    {
        public static readonly string DefaultSamplerPath =
            @"C:\Program Files\TT SEGMENT LCD SERIES\resources\main\SDK\VC#\SystemInfos\vs2008\bin\Release\SystemInfos.exe";

        public string SamplerPath = DefaultSamplerPath;
        public string LastError = "";

        readonly string sensorFile = Path.Combine(Path.GetTempPath(), "TT_SEGMENT_LCD_SERIES.bin");
        readonly JavaScriptSerializer serializer = new JavaScriptSerializer();
        string lastJson = "";
        DateTime lastChange = DateTime.MinValue;
        DateTime lastSamplerCheck = DateTime.MinValue;

        public SensorSource() { serializer.MaxJsonLength = int.MaxValue; }

        public bool SamplerRunning { get { return Process.GetProcessesByName("SystemInfos").Length > 0; } }

        public void EnsureSampler()
        {
            if ((DateTime.Now - lastSamplerCheck).TotalSeconds < 30) return;
            lastSamplerCheck = DateTime.Now;
            if (SamplerRunning) return;
            if (!File.Exists(SamplerPath)) { LastError = "sensor sampler not found: " + SamplerPath; return; }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(SamplerPath);
                psi.WorkingDirectory = Path.GetDirectoryName(SamplerPath);
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex) { LastError = "cannot start sensor sampler: " + ex.Message; }
        }

        public SensorData Read()
        {
            SensorData r = new SensorData();
            try
            {
                if (!File.Exists(sensorFile)) return r;
                string json;
                using (FileStream fs = new FileStream(sensorFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (BinaryReader br = new BinaryReader(fs))
                {
                    int len = br.ReadInt32();
                    if (len <= 0 || len > 65532) return r;
                    json = Encoding.UTF8.GetString(br.ReadBytes(len));
                }
                // the file timestamp never changes (memory-mapped writes), so freshness = content changed recently
                if (json != lastJson) { lastJson = json; lastChange = DateTime.Now; }
                Dictionary<string, object> root = serializer.DeserializeObject(json) as Dictionary<string, object>;
                if (root == null) return r;
                r.CpuTemp = Pick(root, "cpuLayout", "temperature_list", "Tctl/Tdie") ?? Pick(root, "cpuLayout", "temperature_list", ".");
                r.CpuLoad = Pick(root, "cpuLayout", "utilization_list", "Total CPU Usage");
                r.CpuFan = Pick(root, "cpuLayout", "fanSpeed_list", ".");
                r.CpuPower = Pick(root, "cpuLayout", "powerDraw_list", "Package Power");
                r.GpuTemp = Pick(root, "graphics", "temperature_list", "NVIDIA.*GPU Temperature") ?? Pick(root, "graphics", "temperature_list", "GPU Temperature");
                r.GpuLoad = Pick(root, "graphics", "utilization_list", "NVIDIA.*GPU Core Load") ?? Pick(root, "graphics", "utilization_list", "GPU Core Load|GPU Utilization");
                r.RamUsed = Pick(root, "memLayout", "utilization_list", ".");
                r.Fresh = lastChange != DateTime.MinValue && (DateTime.Now - lastChange).TotalSeconds < 20;
            }
            catch (Exception ex) { LastError = "sensor read: " + ex.Message; }
            return r;
        }

        static double? Pick(Dictionary<string, object> root, string section, string list, string pattern)
        {
            object s;
            if (!root.TryGetValue(section, out s)) return null;
            Dictionary<string, object> sec = s as Dictionary<string, object>;
            if (sec == null) return null;
            object l;
            if (!sec.TryGetValue(list, out l)) return null;
            IEnumerable items = l as IEnumerable;
            if (items == null || l is string) return null;
            Regex re = new Regex(pattern, RegexOptions.IgnoreCase);
            foreach (object it in items)
            {
                Dictionary<string, object> d = it as Dictionary<string, object>;
                if (d == null) continue;
                object name, val;
                if (!d.TryGetValue("sensorname", out name) || !d.TryGetValue("value", out val)) continue;
                if (name == null || val == null || !re.IsMatch(name.ToString())) continue;
                try { return Convert.ToDouble(val, CultureInfo.InvariantCulture); }
                catch (Exception) { return null; }
            }
            return null;
        }
    }
}
