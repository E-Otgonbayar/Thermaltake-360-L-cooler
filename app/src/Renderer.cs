using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace La360sLcd
{
    /// <summary>Background picture: a still image, or an animated GIF whose frames are cycled by wall-clock time.</summary>
    public class Background : IDisposable
    {
        readonly List<Bitmap> frames = new List<Bitmap>();
        readonly List<int> delays = new List<int>();
        int width, height, totalMs;
        string path = "";
        readonly DateTime start = DateTime.Now;
        public string Error = "";

        public bool HasImage { get { return frames.Count > 0; } }

        public void Load(string file, int w, int h)
        {
            if (file == null) file = "";
            if (file == path && w == width && h == height) return;
            Clear();
            path = file; width = w; height = h; Error = "";
            if (file.Length == 0) return;
            if (!File.Exists(file)) { Error = "background file not found"; return; }
            try
            {
                using (Image img = Image.FromFile(file))
                {
                    int count = 1;
                    FrameDimension dim = null;
                    try
                    {
                        if (img.FrameDimensionsList.Length > 0) { dim = new FrameDimension(img.FrameDimensionsList[0]); count = img.GetFrameCount(dim); }
                    }
                    catch (Exception) { count = 1; }
                    int[] frameDelays = null;
                    try
                    {
                        PropertyItem pi = img.GetPropertyItem(0x5100);
                        frameDelays = new int[count];
                        for (int i = 0; i < count && i * 4 + 3 < pi.Value.Length; i++) frameDelays[i] = BitConverter.ToInt32(pi.Value, i * 4) * 10;
                    }
                    catch (Exception) { }
                    if (count > 300) count = 300;
                    for (int i = 0; i < count; i++)
                    {
                        if (count > 1) img.SelectActiveFrame(dim, i);
                        frames.Add(Cover(img, w, h));
                        int d = (frameDelays != null && i < frameDelays.Length && frameDelays[i] > 0) ? frameDelays[i] : 100;
                        delays.Add(Math.Max(d, 50));
                    }
                }
                totalMs = 0;
                foreach (int d in delays) totalMs += d;
            }
            catch (Exception ex)
            {
                Error = "background: " + ex.Message;
                foreach (Bitmap b in frames) b.Dispose();
                frames.Clear(); delays.Clear();
            }
        }

        static Bitmap Cover(Image img, int w, int h)
        {
            Bitmap b = new Bitmap(w, h, PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.Clear(Color.Black);
                double scale = Math.Max((double)w / img.Width, (double)h / img.Height);
                int dw = (int)Math.Round(img.Width * scale), dh = (int)Math.Round(img.Height * scale);
                g.DrawImage(img, (w - dw) / 2, (h - dh) / 2, dw, dh);
            }
            return b;
        }

        public Bitmap Current()
        {
            if (frames.Count == 0) return null;
            if (frames.Count == 1 || totalMs <= 0) return frames[0];
            int t = (int)((DateTime.Now - start).TotalMilliseconds % totalMs);
            int acc = 0;
            for (int i = 0; i < frames.Count; i++) { acc += delays[i]; if (t < acc) return frames[i]; }
            return frames[frames.Count - 1];
        }

        public void Clear()
        {
            foreach (Bitmap b in frames) b.Dispose();
            frames.Clear(); delays.Clear(); path = ""; totalMs = 0;
        }

        public void Dispose() { Clear(); }
    }

    public static class Renderer
    {
        class Line
        {
            public string Text; public Font Font; public Color Color; public float Height; public bool IsBar; public double BarValue;
        }

        public static Color ParseColor(string hex, Color fallback)
        {
            try
            {
                if (!string.IsNullOrEmpty(hex) && hex.StartsWith("#") && hex.Length == 7)
                    return Color.FromArgb(int.Parse(hex.Substring(1, 2), NumberStyles.HexNumber), int.Parse(hex.Substring(3, 2), NumberStyles.HexNumber), int.Parse(hex.Substring(5, 2), NumberStyles.HexNumber));
            }
            catch (Exception) { }
            return fallback;
        }

        public static string ToHex(Color c) { return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }

        static string Fmt(double? v, string unit, int digits)
        {
            if (!v.HasValue) return "--";
            return v.Value.ToString("F" + digits, CultureInfo.InvariantCulture) + unit;
        }

        static Color TempColor(double? celsius, Color accent)
        {
            if (!celsius.HasValue) return Color.Gray;
            if (celsius.Value >= 85) return Color.FromArgb(255, 70, 70);
            if (celsius.Value >= 70) return Color.Orange;
            return accent;
        }

        static double? ToUnit(double? celsius, bool fahrenheit)
        {
            if (!celsius.HasValue) return null;
            return fahrenheit ? celsius.Value * 9.0 / 5.0 + 32.0 : celsius.Value;
        }

        /// <summary>Composes the picture as the viewer sees it: 240x320 for portrait, 320x240 for sideways mounting.</summary>
        public static Bitmap Compose(AppSettings s, SensorData d, Background bg)
        {
            bool landscape = s.Rotation == 90 || s.Rotation == 270;
            int W = landscape ? 320 : 240, H = landscape ? 240 : 320;
            Bitmap bmp = new Bitmap(W, H, PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Black);
                Bitmap back = bg != null ? bg.Current() : null;
                if (back != null)
                {
                    g.DrawImage(back, 0, 0, W, H);
                    int alpha = (int)Math.Round(255 * s.BackgroundDim / 100.0);
                    if (alpha > 0) using (Brush dim = new SolidBrush(Color.FromArgb(alpha, 0, 0, 0))) g.FillRectangle(dim, 0, 0, W, H);
                }
                Color accent = ParseColor(s.AccentColor, Color.FromArgb(80, 220, 255));
                float fs = s.FontScale / 100f;
                string deg = "°";
                using (Font fontBig = new Font("Segoe UI", (landscape ? 42 : 52) * fs, FontStyle.Bold))
                using (Font fontMid = new Font("Segoe UI", 17 * fs, FontStyle.Bold))
                using (Font fontSmall = new Font("Segoe UI", 12 * fs))
                using (Font fontTiny = new Font("Segoe UI", 10 * fs))
                using (StringFormat center = new StringFormat())
                {
                    center.Alignment = StringAlignment.Center;
                    List<Line> hero = new List<Line>();
                    List<Line> rest = new List<Line>();
                    if (s.ShowCpuTemp)
                    {
                        hero.Add(new Line { Text = "CPU " + (s.Fahrenheit ? deg + "F" : deg + "C"), Font = fontSmall, Color = Color.Silver, Height = fontSmall.GetHeight(g) });
                        hero.Add(new Line { Text = Fmt(ToUnit(d.CpuTemp, s.Fahrenheit), deg, 0), Font = fontBig, Color = TempColor(d.CpuTemp, accent), Height = fontBig.GetHeight(g) * 0.95f });
                    }
                    if (s.ShowCpuLoad)
                    {
                        hero.Add(new Line { Text = "LOAD " + Fmt(d.CpuLoad, "%", 0), Font = fontMid, Color = Color.White, Height = fontMid.GetHeight(g) });
                        hero.Add(new Line { IsBar = true, BarValue = d.CpuLoad.HasValue ? Math.Max(0, Math.Min(100, d.CpuLoad.Value)) : 0, Color = accent, Height = 18 * fs });
                    }
                    if (s.ShowCpuFan) rest.Add(new Line { Text = "FAN " + Fmt(d.CpuFan, " RPM", 0), Font = fontMid, Color = Color.White, Height = fontMid.GetHeight(g) });
                    if (s.ShowCpuPower) rest.Add(new Line { Text = "PWR " + Fmt(d.CpuPower, " W", 0), Font = fontSmall, Color = Color.Silver, Height = fontSmall.GetHeight(g) });
                    if (s.ShowGpu) rest.Add(new Line { Text = "GPU " + Fmt(ToUnit(d.GpuTemp, s.Fahrenheit), deg, 0) + "  " + Fmt(d.GpuLoad, "%", 0), Font = fontMid, Color = TempColor(d.GpuTemp, accent), Height = fontMid.GetHeight(g) });
                    if (s.ShowRam) rest.Add(new Line { Text = "RAM " + Fmt(d.RamUsed, "%", 0), Font = fontSmall, Color = Color.Silver, Height = fontSmall.GetHeight(g) });
                    if (s.ShowClock) rest.Add(new Line { Text = DateTime.Now.ToString("HH:mm"), Font = fontTiny, Color = Color.Silver, Height = fontTiny.GetHeight(g) });

                    if (landscape)
                    {
                        if (hero.Count == 0 && rest.Count > 1) { int half = (rest.Count + 1) / 2; hero.AddRange(rest.GetRange(0, half)); rest.RemoveRange(0, half); }
                        DrawColumn(g, hero, W / 4f, W / 2f - 16, H, center);
                        DrawColumn(g, rest, 3 * W / 4f, W / 2f - 16, H, center);
                    }
                    else
                    {
                        List<Line> all = new List<Line>(hero);
                        all.AddRange(rest);
                        DrawColumn(g, all, W / 2f, W - 32, H, center);
                    }
                    if (!d.Fresh) g.DrawString("no sensor data", fontTiny, Brushes.OrangeRed, W / 2f, 2, center);
                }
            }
            return bmp;
        }

        static void DrawColumn(Graphics g, List<Line> lines, float cx, float barWidth, int H, StringFormat center)
        {
            float total = 0;
            foreach (Line l in lines) total += l.Height;
            float y = Math.Max(4, (H - total) / 2);
            foreach (Line l in lines)
            {
                if (l.IsBar)
                {
                    float bw = barWidth, bh = Math.Max(6, l.Height * 0.55f);
                    g.FillRectangle(Brushes.DimGray, cx - bw / 2, y + 3, bw, bh);
                    using (Brush b = new SolidBrush(l.Color)) g.FillRectangle(b, cx - bw / 2, y + 3, (float)(bw * l.BarValue / 100.0), bh);
                }
                else
                {
                    using (Brush b = new SolidBrush(l.Color)) g.DrawString(l.Text, l.Font, b, cx, y, center);
                }
                y += l.Height;
            }
        }

        /// <summary>Rotates the composed picture into the panel's native 240x320 frame and returns raw BGR bytes.</summary>
        public static byte[] ToPanelBytes(Bitmap canvas, int rotation)
        {
            Bitmap b = (Bitmap)canvas.Clone();
            try
            {
                switch (rotation)
                {
                    case 90: b.RotateFlip(RotateFlipType.Rotate90FlipNone); break;
                    case 180: b.RotateFlip(RotateFlipType.Rotate180FlipNone); break;
                    case 270: b.RotateFlip(RotateFlipType.Rotate270FlipNone); break;
                }
                if (b.Width != LcdDevice.Width || b.Height != LcdDevice.Height)
                {
                    Bitmap fit = new Bitmap(LcdDevice.Width, LcdDevice.Height, PixelFormat.Format24bppRgb);
                    using (Graphics g = Graphics.FromImage(fit)) g.DrawImage(b, 0, 0, LcdDevice.Width, LcdDevice.Height);
                    b.Dispose();
                    b = fit;
                }
                Rectangle rect = new Rectangle(0, 0, LcdDevice.Width, LcdDevice.Height);
                BitmapData bd = b.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
                try
                {
                    byte[] raw = new byte[bd.Stride * LcdDevice.Height];
                    Marshal.Copy(bd.Scan0, raw, 0, raw.Length);
                    return raw;
                }
                finally { b.UnlockBits(bd); }
            }
            finally { b.Dispose(); }
        }
    }
}
