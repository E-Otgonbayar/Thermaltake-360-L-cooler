using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace La360sLcd
{
    public class MainForm : Form
    {
        readonly Engine engine = new Engine();
        AppSettings settings;
        bool loading = true;
        bool exiting;
        bool allowVisible;

        NotifyIcon tray;
        ToolStripMenuItem miPause;
        PictureBox preview;
        ComboBox cbRotation;
        TrackBar tbBrightness, tbDim;
        Label lblBrightness, lblDim;
        NumericUpDown nudInterval, nudFont;
        CheckBox cbCpuTemp, cbCpuLoad, cbCpuFan, cbCpuPower, cbGpu, cbRam, cbClock, cbFahrenheit;
        Panel accentSwatch;
        TextBox txtBackground;
        CheckBox cbStartup, cbStartMinimized, cbCloseToTray;
        ToolStripStatusLabel lblScreen, lblSensors, lblFrame, lblMsg;
        static readonly int[] Rotations = { 0, 90, 180, 270 };

        public MainForm(bool startMinimized)
        {
            settings = AppSettings.Load();
            if (!File.Exists(AppSettings.FilePath)) settings.Save();
            allowVisible = !(startMinimized || settings.StartMinimized);
            Text = "LA360S LCD";
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }
            Font = new Font("Segoe UI", 9f);
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            ClientSize = new Size(920, 620);
            BuildUi();
            BuildTray();
            LoadSettingsIntoUi();
            loading = false;
            engine.FrameRendered += OnFrame;
            engine.StatusChanged += OnStatus;
            engine.Start(settings);
            // FormClosing never fires when the window was never shown (no handle), so a
            // restart would kill the process mid-stream and wedge the panel's firmware.
            SystemEvents.SessionEnding += OnSessionEnding;
        }

        void OnSessionEnding(object sender, SessionEndingEventArgs e)
        {
            exiting = true;
            engine.Stop();
        }

        protected override void SetVisibleCore(bool value)
        {
            base.SetVisibleCore(allowVisible && value);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!exiting && settings.CloseToTray && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }
            SystemEvents.SessionEnding -= OnSessionEnding;
            engine.Stop();
            if (tray != null) tray.Visible = false;
            base.OnFormClosing(e);
        }

        void HideToTray()
        {
            Hide();
            allowVisible = false;
            tray.ShowBalloonTip(2000, "LA360S LCD", "Still running in the background. Double-click the tray icon to open.", ToolTipIcon.Info);
        }

        void ShowFromTray()
        {
            allowVisible = true;
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
        }

        void ExitApp()
        {
            exiting = true;
            engine.Stop();
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            if (IsHandleCreated) Close(); else Application.Exit();
        }

        // ---------------- UI construction ----------------

        void BuildUi()
        {
            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.ColumnCount = 2;
            root.RowCount = 1;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 390));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.Padding = new Padding(8);

            Panel left = new Panel();
            left.Dock = DockStyle.Fill;
            Label lp = new Label();
            lp.Text = "Live preview (what the screen shows)";
            lp.AutoSize = true;
            lp.Location = new Point(6, 4);
            preview = new PictureBox();
            preview.BackColor = Color.Black;
            preview.SizeMode = PictureBoxSizeMode.Zoom;
            preview.Location = new Point(6, 28);
            preview.Size = new Size(366, 366);
            preview.BorderStyle = BorderStyle.FixedSingle;
            Label help = new Label();
            help.Text = "Changes are saved and applied immediately.\r\nA full frame reaches the screen in about 25 ms.";
            help.AutoSize = true;
            help.ForeColor = Color.DimGray;
            help.Location = new Point(6, 404);
            left.Controls.Add(lp);
            left.Controls.Add(preview);
            left.Controls.Add(help);
            root.Controls.Add(left, 0, 0);

            FlowLayoutPanel right = new FlowLayoutPanel();
            right.Dock = DockStyle.Fill;
            right.FlowDirection = FlowDirection.TopDown;
            right.WrapContents = false;
            right.AutoScroll = true;
            root.Controls.Add(right, 1, 0);

            // Screen
            cbRotation = new ComboBox();
            cbRotation.DropDownStyle = ComboBoxStyle.DropDownList;
            cbRotation.Items.AddRange(new object[] { "0° (portrait)", "90° (landscape)", "180° (portrait, flipped)", "270° (landscape, flipped)" });
            cbRotation.Width = 230;
            cbRotation.SelectedIndexChanged += Changed;
            tbBrightness = Slider(0, 100, 10);
            lblBrightness = new Label(); lblBrightness.AutoSize = true;
            nudInterval = new NumericUpDown();
            nudInterval.Minimum = 33; nudInterval.Maximum = 10000; nudInterval.Increment = 10; nudInterval.Width = 90;
            nudInterval.ValueChanged += Changed;
            Label lblIntervalHint = new Label(); lblIntervalHint.AutoSize = true; lblIntervalHint.ForeColor = Color.DimGray;
            lblIntervalHint.Text = "100 = 10 frames/s (smooth GIFs); 1000 = once a second";
            right.Controls.Add(Group("Screen", Rows(
                Row("Rotation", cbRotation),
                Row("Brightness", Pair(tbBrightness, lblBrightness)),
                Row("Refresh (ms)", Pair(nudInterval, lblIntervalHint)))));

            // Content
            FlowLayoutPanel stats = new FlowLayoutPanel();
            stats.AutoSize = true; stats.AutoSizeMode = AutoSizeMode.GrowAndShrink; stats.MaximumSize = new Size(360, 0);
            cbCpuTemp = Check("CPU temperature", stats);
            cbCpuLoad = Check("CPU load", stats);
            cbCpuFan = Check("CPU fan RPM", stats);
            cbCpuPower = Check("CPU power", stats);
            cbGpu = Check("GPU temp / load", stats);
            cbRam = Check("RAM usage", stats);
            cbClock = Check("Clock", stats);
            cbFahrenheit = new CheckBox(); cbFahrenheit.Text = "Fahrenheit"; cbFahrenheit.AutoSize = true; cbFahrenheit.CheckedChanged += Changed;
            nudFont = new NumericUpDown();
            nudFont.Minimum = 60; nudFont.Maximum = 160; nudFont.Increment = 5; nudFont.Width = 70;
            nudFont.ValueChanged += Changed;
            accentSwatch = new Panel();
            accentSwatch.Size = new Size(28, 22); accentSwatch.BorderStyle = BorderStyle.FixedSingle;
            Button btnAccent = new Button(); btnAccent.Text = "Choose…"; btnAccent.AutoSize = true;
            btnAccent.Click += PickAccent;
            right.Controls.Add(Group("Content", Rows(
                Row("Show", stats),
                Row("Units", cbFahrenheit),
                Row("Text size (%)", nudFont),
                Row("Accent colour", Pair(accentSwatch, btnAccent)))));

            // Background
            txtBackground = new TextBox(); txtBackground.ReadOnly = true; txtBackground.Width = 250;
            Button btnBrowse = new Button(); btnBrowse.Text = "Browse…"; btnBrowse.AutoSize = true; btnBrowse.Click += BrowseBackground;
            Button btnClear = new Button(); btnClear.Text = "None"; btnClear.AutoSize = true;
            btnClear.Click += delegate { txtBackground.Text = ""; Changed(null, EventArgs.Empty); };
            FlowLayoutPanel bgRow = new FlowLayoutPanel(); bgRow.AutoSize = true; bgRow.AutoSizeMode = AutoSizeMode.GrowAndShrink; bgRow.WrapContents = false;
            bgRow.Controls.Add(txtBackground); bgRow.Controls.Add(btnBrowse); bgRow.Controls.Add(btnClear);
            tbDim = Slider(0, 100, 10);
            lblDim = new Label(); lblDim.AutoSize = true;
            right.Controls.Add(Group("Background (PNG, JPG, BMP or animated GIF)", Rows(
                Row("Image", bgRow),
                Row("Darken", Pair(tbDim, lblDim)))));

            // Startup
            cbStartup = new CheckBox(); cbStartup.Text = "Start with Windows (runs as administrator, needed for sensor readings)"; cbStartup.AutoSize = true;
            cbStartup.CheckedChanged += StartupChanged;
            cbStartMinimized = new CheckBox(); cbStartMinimized.Text = "Start minimized to the tray"; cbStartMinimized.AutoSize = true; cbStartMinimized.CheckedChanged += Changed;
            cbCloseToTray = new CheckBox(); cbCloseToTray.Text = "Closing the window keeps the screen running (tray icon)"; cbCloseToTray.AutoSize = true; cbCloseToTray.CheckedChanged += Changed;
            FlowLayoutPanel st = new FlowLayoutPanel(); st.FlowDirection = FlowDirection.TopDown; st.AutoSize = true; st.AutoSizeMode = AutoSizeMode.GrowAndShrink; st.WrapContents = false;
            st.Controls.Add(cbStartup); st.Controls.Add(cbStartMinimized); st.Controls.Add(cbCloseToTray);
            right.Controls.Add(Group("Startup", Rows(new Control[] { null, st })));

            StatusStrip status = new StatusStrip();
            lblScreen = new ToolStripStatusLabel("Screen: …");
            lblSensors = new ToolStripStatusLabel("Sensors: …");
            lblFrame = new ToolStripStatusLabel("");
            lblMsg = new ToolStripStatusLabel(""); lblMsg.Spring = true; lblMsg.TextAlign = ContentAlignment.MiddleLeft;
            status.Items.AddRange(new ToolStripItem[] { lblScreen, new ToolStripStatusLabel("|"), lblSensors, new ToolStripStatusLabel("|"), lblFrame, lblMsg });
            Controls.Add(root);
            Controls.Add(status);
        }

        static TrackBar Slider(int min, int max, int tick)
        {
            TrackBar t = new TrackBar();
            t.Minimum = min; t.Maximum = max; t.TickFrequency = tick; t.Width = 220; t.AutoSize = false; t.Height = 32;
            return t;
        }

        CheckBox Check(string text, Control parent)
        {
            CheckBox c = new CheckBox();
            c.Text = text; c.AutoSize = true; c.Margin = new Padding(3, 3, 12, 3);
            c.CheckedChanged += Changed;
            parent.Controls.Add(c);
            return c;
        }

        static GroupBox Group(string title, Control content)
        {
            GroupBox g = new GroupBox();
            g.Text = title;
            g.AutoSize = true; g.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            g.Padding = new Padding(8, 6, 8, 8);
            g.MinimumSize = new Size(480, 0);
            content.Dock = DockStyle.Top;
            g.Controls.Add(content);
            return g;
        }

        static TableLayoutPanel Rows(params Control[][] rows)
        {
            TableLayoutPanel t = new TableLayoutPanel();
            t.AutoSize = true; t.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            t.ColumnCount = 2;
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            int r = 0;
            foreach (Control[] row in rows)
            {
                t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                if (row[0] != null) { row[0].Anchor = AnchorStyles.Left; t.Controls.Add(row[0], 0, r); }
                row[1].Anchor = AnchorStyles.Left;
                t.Controls.Add(row[1], 1, r);
                r++;
            }
            t.RowCount = r;
            return t;
        }

        static Control[] Row(string label, Control c)
        {
            Label l = new Label(); l.Text = label; l.AutoSize = true; l.Margin = new Padding(3, 8, 3, 3);
            return new Control[] { l, c };
        }

        static Control Pair(Control a, Control b)
        {
            FlowLayoutPanel f = new FlowLayoutPanel();
            f.AutoSize = true; f.AutoSizeMode = AutoSizeMode.GrowAndShrink; f.WrapContents = false;
            f.Controls.Add(a); f.Controls.Add(b);
            b.Margin = new Padding(6, 8, 3, 3);
            return f;
        }

        void BuildTray()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("Open settings", null, delegate { ShowFromTray(); });
            miPause = new ToolStripMenuItem("Pause display");
            miPause.Click += delegate { engine.Paused = !engine.Paused; miPause.Text = engine.Paused ? "Resume display" : "Pause display"; };
            menu.Items.Add(miPause);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Exit", null, delegate { ExitApp(); });
            tray = new NotifyIcon();
            tray.Icon = Icon ?? SystemIcons.Application;
            tray.Text = "LA360S LCD";
            tray.ContextMenuStrip = menu;
            tray.Visible = true;
            tray.DoubleClick += delegate { ShowFromTray(); };
        }

        // ---------------- settings <-> UI ----------------

        void LoadSettingsIntoUi()
        {
            cbRotation.SelectedIndex = Math.Max(0, Array.IndexOf(Rotations, settings.Rotation));
            tbBrightness.Value = settings.Brightness; lblBrightness.Text = settings.Brightness + "%";
            nudInterval.Value = settings.IntervalMs;
            cbCpuTemp.Checked = settings.ShowCpuTemp; cbCpuLoad.Checked = settings.ShowCpuLoad; cbCpuFan.Checked = settings.ShowCpuFan;
            cbCpuPower.Checked = settings.ShowCpuPower; cbGpu.Checked = settings.ShowGpu; cbRam.Checked = settings.ShowRam; cbClock.Checked = settings.ShowClock;
            cbFahrenheit.Checked = settings.Fahrenheit;
            nudFont.Value = settings.FontScale;
            accentSwatch.BackColor = Renderer.ParseColor(settings.AccentColor, Color.FromArgb(80, 220, 255));
            txtBackground.Text = settings.BackgroundPath;
            tbDim.Value = settings.BackgroundDim; lblDim.Text = settings.BackgroundDim + "%";
            cbStartMinimized.Checked = settings.StartMinimized;
            cbCloseToTray.Checked = settings.CloseToTray;
            try { cbStartup.Checked = StartupTask.IsEnabled(); } catch (Exception) { }
        }

        void ReadUiIntoSettings()
        {
            settings.Rotation = Rotations[Math.Max(0, cbRotation.SelectedIndex)];
            settings.Brightness = tbBrightness.Value;
            settings.IntervalMs = (int)nudInterval.Value;
            settings.ShowCpuTemp = cbCpuTemp.Checked; settings.ShowCpuLoad = cbCpuLoad.Checked; settings.ShowCpuFan = cbCpuFan.Checked;
            settings.ShowCpuPower = cbCpuPower.Checked; settings.ShowGpu = cbGpu.Checked; settings.ShowRam = cbRam.Checked; settings.ShowClock = cbClock.Checked;
            settings.Fahrenheit = cbFahrenheit.Checked;
            settings.FontScale = (int)nudFont.Value;
            settings.AccentColor = Renderer.ToHex(accentSwatch.BackColor);
            settings.BackgroundPath = txtBackground.Text;
            settings.BackgroundDim = tbDim.Value;
            settings.StartMinimized = cbStartMinimized.Checked;
            settings.CloseToTray = cbCloseToTray.Checked;
        }

        void Changed(object sender, EventArgs e)
        {
            if (loading) return;
            ReadUiIntoSettings();
            lblBrightness.Text = tbBrightness.Value + "%";
            lblDim.Text = tbDim.Value + "%";
            settings.Save();
            engine.UpdateSettings(settings);
        }

        void StartupChanged(object sender, EventArgs e)
        {
            if (loading) return;
            try { StartupTask.SetEnabled(cbStartup.Checked); }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not change the startup setting:\r\n" + ex.Message, "LA360S LCD", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                loading = true;
                try { cbStartup.Checked = StartupTask.IsEnabled(); } catch (Exception) { }
                loading = false;
            }
        }

        void PickAccent(object sender, EventArgs e)
        {
            using (ColorDialog cd = new ColorDialog())
            {
                cd.Color = accentSwatch.BackColor;
                cd.FullOpen = true;
                if (cd.ShowDialog(this) == DialogResult.OK) { accentSwatch.BackColor = cd.Color; Changed(sender, e); }
            }
        }

        void BrowseBackground(object sender, EventArgs e)
        {
            using (OpenFileDialog od = new OpenFileDialog())
            {
                od.Title = "Choose a background image";
                od.Filter = "Images (*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif|All files (*.*)|*.*";
                if (!string.IsNullOrEmpty(txtBackground.Text) && File.Exists(txtBackground.Text)) od.InitialDirectory = Path.GetDirectoryName(txtBackground.Text);
                if (od.ShowDialog(this) == DialogResult.OK) { txtBackground.Text = od.FileName; Changed(sender, e); }
            }
        }

        // ---------------- engine callbacks (engine thread) ----------------

        void OnFrame(Bitmap frame)
        {
            if (!IsHandleCreated || IsDisposed || !Visible) { frame.Dispose(); return; }
            try
            {
                BeginInvoke(new Action(delegate
                {
                    Image old = preview.Image;
                    preview.Image = frame;
                    if (old != null) old.Dispose();
                }));
            }
            catch (Exception) { frame.Dispose(); }
        }

        void OnStatus(EngineStatus st)
        {
            if (!IsHandleCreated || IsDisposed) return;
            try
            {
                BeginInvoke(new Action(delegate
                {
                    lblScreen.Text = st.ScreenConnected ? "Screen: connected" : "Screen: " + (string.IsNullOrEmpty(st.Message) ? "not found" : st.Message);
                    lblScreen.ForeColor = st.ScreenConnected ? Color.DarkGreen : Color.Firebrick;
                    lblSensors.Text = st.SensorsFresh ? "Sensors: live" : (st.SamplerRunning ? "Sensors: waiting for data" : "Sensors: sampler not running");
                    lblSensors.ForeColor = st.SensorsFresh ? Color.DarkGreen : Color.DarkOrange;
                    lblFrame.Text = (st.ScreenConnected && st.LastFrameMs > 0) ? string.Format("{0:0.00} s/frame", st.LastFrameMs / 1000.0) : "";
                    lblMsg.Text = (st.ScreenConnected && !string.IsNullOrEmpty(st.Message)) ? st.Message : "";
                }));
            }
            catch (Exception) { }
        }
    }
}
