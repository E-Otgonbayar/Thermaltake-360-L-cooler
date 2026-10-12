using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;

namespace La360sLcd
{
    public class EngineStatus
    {
        public bool ScreenConnected;
        public bool SensorsFresh;
        public bool SamplerRunning;
        public string Message = "";
        public double LastFrameMs;
    }

    /// <summary>Background worker: keeps the screen open, reads sensors, renders and pushes frames.</summary>
    public class Engine
    {
        public event Action<Bitmap> FrameRendered;      // raised on the engine thread with a bitmap the receiver owns
        public event Action<EngineStatus> StatusChanged; // raised on the engine thread

        readonly object sync = new object();
        AppSettings settings;
        bool settingsChanged = true;
        readonly LcdDevice device = new LcdDevice();
        readonly SensorSource sensors = new SensorSource();
        readonly Background background = new Background();
        Thread thread;
        volatile bool running;
        volatile bool paused;

        public bool Paused { get { return paused; } set { paused = value; } }

        public void Start(AppSettings s)
        {
            lock (sync) { settings = s.Clone(); settingsChanged = true; }
            running = true;
            thread = new Thread(Loop);
            thread.IsBackground = true;
            thread.Name = "lcd-engine";
            thread.Start();
        }

        public void UpdateSettings(AppSettings s)
        {
            lock (sync) { settings = s.Clone(); settingsChanged = true; }
        }

        public void Stop()
        {
            running = false;
            if (thread != null) thread.Join(4000);
            device.ResetPanel();   // leave the panel idle so a warm reboot cannot wedge it
            device.Close();
            background.Dispose();
        }

        void Loop()
        {
            DateTime lastOpenTry = DateTime.MinValue;
            DateTime lastSensorRead = DateTime.MinValue;
            SensorData data = new SensorData();
            int appliedBrightness = -1;
            while (running)
            {
                EngineStatus st = new EngineStatus();
                try
                {
                    AppSettings s;
                    bool changed;
                    lock (sync) { s = settings; changed = settingsChanged; settingsChanged = false; }

                    sensors.SamplerPath = s.SamplerPath;
                    sensors.EnsureSampler();
                    st.SamplerRunning = sensors.SamplerRunning;

                    if (paused)
                    {
                        st.ScreenConnected = device.IsOpen;
                        st.Message = "paused";
                        Report(st);
                        Thread.Sleep(500);
                        continue;
                    }

                    if (!device.IsOpen && (DateTime.Now - lastOpenTry).TotalSeconds >= 3)
                    {
                        lastOpenTry = DateTime.Now;
                        string path = LcdDevice.FindDevicePath();
                        if (path == null) device.LastError = "screen not found (is its USB lead on a motherboard USB 2.0 header?)";
                        else if (device.Open(path))
                        {
                            device.ResetPanel();
                            device.Start();
                            device.SetBrightness(s.Brightness);
                            appliedBrightness = s.Brightness;
                        }
                    }
                    st.ScreenConnected = device.IsOpen;
                    if (changed && device.IsOpen && appliedBrightness != s.Brightness)
                    {
                        device.SetBrightness(s.Brightness);
                        appliedBrightness = s.Brightness;
                    }

                    bool landscape = s.Rotation == 90 || s.Rotation == 270;
                    background.Load(s.BackgroundPath, landscape ? 320 : 240, landscape ? 240 : 320);

                    // sensors change once a second; animated backgrounds may redraw much faster than that
                    if ((DateTime.Now - lastSensorRead).TotalMilliseconds >= 1000)
                    {
                        data = sensors.Read();
                        lastSensorRead = DateTime.Now;
                    }
                    st.SensorsFresh = data.Fresh;

                    Bitmap frame = Renderer.Compose(s, data, background);
                    Action<Bitmap> fh = FrameRendered;
                    if (fh != null) { try { fh((Bitmap)frame.Clone()); } catch (Exception) { } }

                    if (device.IsOpen)
                    {
                        byte[] bytes = Renderer.ToPanelBytes(frame, s.Rotation);
                        Stopwatch sw = Stopwatch.StartNew();
                        if (device.SendImage(bytes)) st.LastFrameMs = sw.ElapsedMilliseconds;
                        else { st.Message = device.LastError; device.Close(); st.ScreenConnected = false; }
                    }
                    else st.Message = device.LastError;
                    frame.Dispose();

                    if (!string.IsNullOrEmpty(background.Error)) st.Message = background.Error;
                    else if (!data.Fresh && !string.IsNullOrEmpty(sensors.LastError)) st.Message = sensors.LastError;
                    Report(st);

                    int wait = Math.Max(5, s.IntervalMs - (int)st.LastFrameMs);
                    Thread.Sleep(wait);
                }
                catch (Exception ex)
                {
                    st.Message = ex.Message;
                    Report(st);
                    Thread.Sleep(1000);
                }
            }
        }

        void Report(EngineStatus st)
        {
            Action<EngineStatus> h = StatusChanged;
            if (h != null) { try { h(st); } catch (Exception) { } }
        }
    }
}
