using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace DockClock
{
    internal sealed class PreviewPanel : Control
    {
        internal PreviewPanel()
        {
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
        }
    }

    public class MainForm : Form
    {
        readonly bool _startInTray;
        readonly System.Diagnostics.Stopwatch _elapsed = System.Diagnostics.Stopwatch.StartNew();
        readonly SyncSchedule _schedule;
        CancellationTokenSource _upload;
        bool _syncing;
        bool _present;
        bool _clockChanged;
        bool _closing;
        bool _exit;
        bool _updatingAuto;
        bool _balloonShown;
        double _nextPresenceCheck;
        double _nextAutoCheck;
        double _durationSec = 35;
        int _brightness = 70;
        bool _autoStartRequested = true;

        System.Windows.Forms.Timer _uiTimer;
        NotifyIcon _tray;
        Icon _icon;
        PreviewPanel _preview;
        Label _lblTime;
        Label _lblDevice;
        Label _lblNext;
        Label _lblBrightValue;
        Label _lblAutoState;
        SlimSlider _sliderBright;
        ToggleSwitch _toggleAuto;
        AccentButton _btnSync;
        AccentButton _btnHide;
        TextBox _logBox;

        public MainForm(bool startInTray)
        {
            _startInTray = startInTray;
            LoadSettings();
            Text = Program.Title;
            ClientSize = new Size(560, 706);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.Head(9f, false);
            _icon = CreateClockIcon();
            Icon = _icon;
            if (_startInTray) ShowInTaskbar = false;

            Label title = Label(20, 22, 260, 30, "底座时钟", 16f, true, Theme.Text);
            Controls.Add(title);
            _lblTime = Label(300, 16, 236, 44, "--:--", 26f, true, Theme.Text);
            _lblTime.TextAlign = ContentAlignment.MiddleRight;
            _lblTime.Font = Theme.Mono(26f, true);
            Controls.Add(_lblTime);

            _lblDevice = Label(24, 66, 300, 22, "正在检测底座", 9f, false, Theme.TextDim);
            Controls.Add(_lblDevice);
            _lblNext = Label(300, 66, 236, 22, "下次校准 --:--", 9f, false, Theme.TextDim);
            _lblNext.TextAlign = ContentAlignment.MiddleRight;
            Controls.Add(_lblNext);

            CardPanel previewCard = new CardPanel();
            previewCard.SetBounds(24, 96, 512, 300);
            Controls.Add(previewCard);
            _preview = new PreviewPanel();
            _preview.SetBounds(8, 8, 496, 284);
            _preview.BackColor = Theme.Surface;
            _preview.Paint += PaintPreview;
            previewCard.Controls.Add(_preview);

            Panel legend = new Panel();
            legend.SetBounds(24, 408, 512, 22);
            legend.BackColor = Theme.Bg;
            Controls.Add(legend);
            AddDot(legend, 0, Theme.Hour);
            AddLegend(legend, 14, "小时");
            AddDot(legend, 80, Theme.Minute);
            AddLegend(legend, 94, "分钟");
            Label points = new Label();
            points.SetBounds(300, 0, 212, 22);
            points.Text = "162 颗点 · 24 小时制";
            points.TextAlign = ContentAlignment.MiddleRight;
            points.Font = Theme.Head(8.5f, false);
            points.ForeColor = Theme.TextFaint;
            legend.Controls.Add(points);

            CardPanel controls = new CardPanel();
            controls.SetBounds(24, 444, 512, 136);
            Controls.Add(controls);

            Label brightLabel = Inside(controls, 24, 26, 60, 26, "亮度", 9f, false);
            _sliderBright = new SlimSlider();
            _sliderBright.SetBounds(88, 24, 300, 26);
            _sliderBright.Minimum = 10;
            _sliderBright.Maximum = 100;
            _sliderBright.Value = _brightness;
            _sliderBright.ValueChanged += delegate
            {
                _brightness = _sliderBright.Value;
                _lblBrightValue.Text = _brightness.ToString();
                SaveSettings();
            };
            controls.Controls.Add(_sliderBright);
            _lblBrightValue = Inside(controls, 400, 26, 66, 26, _brightness.ToString(), 9f, false);
            _lblBrightValue.TextAlign = ContentAlignment.MiddleRight;
            _lblBrightValue.Font = Theme.Mono(9.5f, true);

            Label autoLabel = Inside(controls, 24, 84, 90, 26, "开机自启", 9f, false);
            _lblAutoState = Inside(controls, 120, 84, 300, 26, "检查中", 8.5f, false);
            _lblAutoState.ForeColor = Theme.TextDim;
            _lblAutoState.TextAlign = ContentAlignment.MiddleRight;
            _toggleAuto = new ToggleSwitch();
            _toggleAuto.SetBounds(452, 84, 48, 26);
            _toggleAuto.CheckedChanged += AutoChanged;
            controls.Controls.Add(_toggleAuto);

            _btnSync = new AccentButton();
            _btnSync.Primary = true;
            _btnSync.Text = "立即同步";
            _btnSync.SetBounds(24, 596, 200, 40);
            _btnSync.Click += delegate { RequestManualSync(); };
            Controls.Add(_btnSync);

            _btnHide = new AccentButton();
            _btnHide.Text = "隐藏到托盘";
            _btnHide.SetBounds(236, 596, 150, 40);
            _btnHide.Click += delegate { HideToTray(); };
            Controls.Add(_btnHide);

            _logBox = new TextBox();
            _logBox.SetBounds(24, 650, 512, 46);
            _logBox.Multiline = true;
            _logBox.ReadOnly = true;
            _logBox.BorderStyle = BorderStyle.None;
            _logBox.ScrollBars = ScrollBars.None;
            _logBox.BackColor = Theme.Bg;
            _logBox.ForeColor = Theme.TextDim;
            _logBox.Font = Theme.Mono(8.5f, false);
            _logBox.TabStop = false;
            Controls.Add(_logBox);

            BuildTray();
            RefreshAutoStart();
            DateTime now = DateTime.Now;
            _schedule = new SyncSchedule(_durationSec);
            _schedule.Observe(now, _elapsed.Elapsed.TotalSeconds);
            _schedule.Reset(now);
            _present = HidDock.IsPresent();
            _nextPresenceCheck = _elapsed.Elapsed.TotalSeconds + 5;
            _uiTimer = new System.Windows.Forms.Timer();
            _uiTimer.Interval = 500;
            _uiTimer.Tick += UiTick;
            _uiTimer.Start();
            Log("程序启动 " + now.ToString("yyyy-MM-dd HH:mm:ss"));
            UpdateChrome();
        }

        static Label Label(int x, int y, int width, int height, string text, float size, bool bold, Color color)
        {
            Label label = new Label();
            label.SetBounds(x, y, width, height);
            label.Text = text;
            label.Font = Theme.Head(size, bold);
            label.ForeColor = color;
            label.BackColor = Color.Transparent;
            label.TextAlign = ContentAlignment.MiddleLeft;
            return label;
        }

        static Label Inside(Control parent, int x, int y, int width, int height, string text, float size, bool bold)
        {
            Label label = Label(x, y, width, height, text, size, bold, Theme.Text);
            parent.Controls.Add(label);
            return label;
        }

        static void AddDot(Control parent, int x, Color color)
        {
            Label dot = new Label();
            dot.SetBounds(x, 1, 12, 20);
            dot.Text = "●";
            dot.Font = Theme.Head(11f, false);
            dot.ForeColor = color;
            dot.BackColor = Color.Transparent;
            dot.TextAlign = ContentAlignment.MiddleLeft;
            parent.Controls.Add(dot);
        }

        static void AddLegend(Control parent, int x, string text)
        {
            Label label = new Label();
            label.SetBounds(x, 0, 70, 22);
            label.Text = text;
            label.Font = Theme.Head(8.5f, false);
            label.ForeColor = Theme.TextDim;
            label.BackColor = Color.Transparent;
            label.TextAlign = ContentAlignment.MiddleLeft;
            parent.Controls.Add(label);
        }

        static Icon CreateClockIcon()
        {
            using (Bitmap image = new Bitmap(32, 32))
            using (Graphics g = Graphics.FromImage(image))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (Brush fill = new SolidBrush(Color.FromArgb(24, 39, 43))) g.FillEllipse(fill, 1, 1, 30, 30);
                using (Pen outline = new Pen(Theme.Accent, 2.6f)) g.DrawEllipse(outline, 2.5f, 2.5f, 27, 27);
                using (Pen hands = new Pen(Color.White, 2.6f))
                {
                    g.DrawLine(hands, 16, 16, 16, 8);
                    g.DrawLine(hands, 16, 16, 22, 19);
                }
                IntPtr native = image.GetHicon();
                try { return (Icon)Icon.FromHandle(native).Clone(); }
                finally { DestroyIcon32(native); }
            }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "DestroyIcon")]
        static extern bool DestroyIcon32(IntPtr icon);

        void BuildTray()
        {
            _tray = new NotifyIcon();
            _tray.Icon = _icon;
            _tray.Text = "底座时钟";
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("打开时钟", null, delegate { RestoreWindow(); });
            menu.Items.Add("立即同步", null, delegate { RequestManualSync(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出程序", null, delegate { ExitApp(); });
            _tray.ContextMenuStrip = menu;
            _tray.MouseDoubleClick += delegate (object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) RestoreWindow(); };
            _tray.Visible = true;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (_startInTray) HideToTray();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (WindowState == FormWindowState.Minimized && _tray != null) HideToTray();
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x001E) _clockChanged = true; // WM_TIMECHANGE
            base.WndProc(ref message);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_exit && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }
            _closing = true;
            if (_upload != null) _upload.Cancel();
            if (_uiTimer != null) _uiTimer.Dispose();
            if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
            if (_icon != null) _icon.Dispose();
            base.OnFormClosing(e);
        }

        void HideToTray()
        {
            Hide();
            ShowInTaskbar = false;
            if (_tray != null && !_balloonShown && !_startInTray)
            {
                _tray.ShowBalloonTip(1600, "底座时钟", "已在通知区域继续运行", ToolTipIcon.None);
                _balloonShown = true;
            }
        }

        void RestoreWindow()
        {
            ShowInTaskbar = true;
            WindowState = FormWindowState.Normal;
            Show();
            BringToFront();
            Activate();
        }

        void ExitApp()
        {
            if (_syncing)
            {
                MessageBox.Show("正在向底座传输动画，请稍候再退出。", "底座时钟", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            _exit = true;
            Close();
        }

        void RequestManualSync()
        {
            DateTime now = DateTime.Now;
            _clockChanged = false;
            _schedule.Observe(now, _elapsed.Elapsed.TotalSeconds);
            ResetSync(now);
            DispatchSync(now);
        }

        void ResetSync(DateTime now)
        {
            if (_upload != null) _upload.Cancel();
            _schedule.Reset(now);
        }

        void RefreshAutoStart()
        {
            try
            {
                string status;
                bool registered = AutoStart.IsEnabled(Application.ExecutablePath, out status);
                bool enabled = registered && _autoStartRequested;
                _updatingAuto = true;
                _toggleAuto.Checked = enabled;
                _updatingAuto = false;
                _lblAutoState.Text = registered && !_autoStartRequested ? "已暂停 · 可手动打开" : status;
                _lblAutoState.ForeColor = enabled ? Theme.TextDim : Theme.Warning;
            }
            catch (Exception ex)
            {
                _updatingAuto = false;
                _lblAutoState.Text = "无法读取启动状态：" + ex.Message;
                _lblAutoState.ForeColor = Theme.Warning;
            }
            _nextAutoCheck = _elapsed.Elapsed.TotalSeconds + 15;
        }

        void AutoChanged(object sender, EventArgs e)
        {
            if (_updatingAuto) return;
            bool enabled = _toggleAuto.Checked;
            string status;
            bool registered = AutoStart.IsEnabled(Application.ExecutablePath, out status);
            if (enabled && !registered)
            {
                string error;
                if (!AutoStart.TrySet(true, Application.ExecutablePath, out error))
                {
                    RefreshAutoStart();
                    Log("开机自启设置失败：" + error);
                    MessageBox.Show("无法注册开机启动：" + error + "\n请运行目录中的启用开机自启.cmd。",
                        "底座时钟", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
            }
            _autoStartRequested = enabled;
            SaveSettings();
            RefreshAutoStart();
            Log(enabled ? "开机自启已开启" : "开机自启已关闭");
        }

        void ObserveClock(DateTime now, double elapsed)
        {
            bool jumped = _schedule.Observe(now, elapsed);
            if (_clockChanged || jumped)
            {
                _clockChanged = false;
                ResetSync(now);
                Log("系统时间已更改，按当前时间重新同步：" + now.ToString("HH:mm"));
            }
        }

        void DispatchSync(DateTime now)
        {
            DateTime boundary;
            if (!_closing && !_syncing && _schedule.TryTake(now, _elapsed.Elapsed.TotalSeconds, out boundary))
                StartSync(boundary);
        }

        void UiTick(object sender, EventArgs e)
        {
            if (Program.ShowEvent != null && Program.ShowEvent.WaitOne(0)) RestoreWindow();
            DateTime now = DateTime.Now;
            double elapsed = _elapsed.Elapsed.TotalSeconds;
            ObserveClock(now, elapsed);
            if (elapsed >= _nextPresenceCheck)
            {
                _nextPresenceCheck = elapsed + 5;
                try
                {
                    bool present = HidDock.IsPresent();
                    if (present && !_present) ResetSync(now);
                    _present = present;
                }
                catch (Exception ex) { Log("设备检测失败：" + ex.Message); }
            }
            DispatchSync(now);
            UpdateChrome();
            if (elapsed >= _nextAutoCheck) RefreshAutoStart();
        }

        void UpdateChrome()
        {
            DateTime now = DateTime.Now;
            string clock = now.ToString("HH:mm");
            if (_lblTime.Text != clock) _lblTime.Text = clock;
            _lblDevice.Text = _present ? "●  已连接 · Flydigi CD2" : "●  未检测到底座，请检查 USB";
            _lblDevice.ForeColor = _present ? Theme.Accent : Theme.Warning;
            string mode = _syncing ? "正在传输" : _schedule.HasCoverage(now) ? "底座自动走时" : "每分钟同步";
            _lblNext.Text = mode + " · 下次校准 " + _schedule.Boundary.ToString("HH:mm");
            if (_tray != null) _tray.Text = "底座时钟 " + clock;
            if (_preview != null) _preview.Invalidate();
        }

        void StartSync(DateTime boundary)
        {
            _syncing = true;
            int brightness = _brightness;
            CancellationTokenSource upload = new CancellationTokenSource();
            _upload = upload;
            Thread worker = new Thread(new ThreadStart(delegate { DoSync(boundary, brightness, upload); }));
            worker.IsBackground = true;
            worker.Start();
        }

        void DoSync(DateTime boundary, int brightness, CancellationTokenSource upload)
        {
            bool window = boundary != DateTime.MinValue;
            DateTime shownFrom = boundary;
            double duration = 0;
            string failure = null;
            bool mismatch = false;
            try
            {
                CancellationToken token = upload.Token;
                token.ThrowIfCancellationRequested();
                string path = HidDock.FindPath();
                if (path == null) throw new IOException("未检测到底座");
                using (HidDock dock = new HidDock(path))
                {
                    if (!window) shownFrom = SyncSchedule.FloorMinute(DateTime.Now);
                    byte[] payload = window
                        ? Wedge.BuildBlob(shownFrom, brightness)
                        : Wedge.BuildStill(shownFrom, brightness);
                    System.Diagnostics.Stopwatch timer = System.Diagnostics.Stopwatch.StartNew();
                    string error;
                    if (!dock.UploadFrames(payload, out error, null, token)) throw new IOException(error);
                    duration = timer.Elapsed.TotalSeconds;
                    token.ThrowIfCancellationRequested();
                    byte[] readback = dock.Query(HidDock.CmdReadLed, 500, token);
                    mismatch = readback != null && readback.Length >= 7 &&
                        (readback[4] != 3 || readback[6] != (window ? Wedge.PeriodTicks : 1));
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { failure = ex.Message; }

            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (_closing) { upload.Dispose(); return; }
                    DateTime now = DateTime.Now;
                    double elapsed = _elapsed.Elapsed.TotalSeconds;
                    ObserveClock(now, elapsed);
                    bool cancelled = upload.IsCancellationRequested;
                    _upload = null;
                    upload.Dispose();
                    _syncing = false;
                    if (cancelled) { DispatchSync(now); return; }
                    if (failure != null || mismatch)
                    {
                        _schedule.Retry(now, elapsed);
                        Log("同步失败：" + (failure ?? "底座回读灯效与预期不同，可能被其他软件覆盖"));
                        return;
                    }
                    if (window)
                    {
                        _schedule.CompleteWindow(boundary, duration);
                        _durationSec = _schedule.LeadSeconds;
                        SaveSettings();
                        Log(string.Format("15 分钟校准完成：{0:HH:mm} 至 {1:HH:mm}，用时 {2:0.0} 秒", boundary, boundary.AddMinutes(Wedge.WindowMinutes), duration));
                    }
                    else
                        Log(string.Format("已显示 {0:HH:mm}，单帧上传 {1:0.0} 秒；下次校准 {2:HH:mm}", shownFrom, duration, _schedule.Boundary));
                    DispatchSync(now);
                }));
            }
            catch (InvalidOperationException) { upload.Dispose(); }
        }

        void PaintPreview(object sender, PaintEventArgs e)
        {
            Graphics graphics = e.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.Clear(Theme.Surface);
            DateTime now = DateTime.Now;
            byte[] frame = Wedge.BuildFrame(now.Hour, now.Minute);
            float pitchX = _preview.Width / 17.4f;
            float pitchY = (_preview.Height - 24f) / 9.6f;
            float cx = _preview.Width / 2f;
            float top = (_preview.Height - 9f * pitchY) / 2f + 6f;
            float dot = Math.Min(pitchX, pitchY) * 0.6f;
            int offset = 0;
            for (int row = 0; row < Wedge.Rows.Length; row++)
            {
                int width = Wedge.Rows[row];
                if (row >= 10) break; // only the two digit bands carry content
                for (int col = 0; col < width; col++)
                {
                    int index = (offset + col) * 3;
                    float x = cx + (col - (width - 1) / 2f) * pitchX;
                    float y = top + row * pitchY;
                    bool lit = frame[index] != 0 || frame[index + 1] != 0 || frame[index + 2] != 0;
                    Color color = lit ? Color.FromArgb(frame[index], frame[index + 1], frame[index + 2]) : Theme.DotOff;
                    float size = lit ? dot : dot * 0.78f;
                    using (Brush brush = new SolidBrush(color))
                        graphics.FillEllipse(brush, x - size / 2, y - size / 2, size, size);
                }
                offset += width;
            }
        }

        void Log(string message)
        {
            string line = DateTime.Now.ToString("HH:mm:ss ") + message;
            try { File.AppendAllText(LogPath, line + Environment.NewLine, Encoding.UTF8); }
            catch { }
            if (IsDisposed || _logBox == null) return;
            if (InvokeRequired)
            {
                try { BeginInvoke(new Action(delegate { AppendLog(line); })); }
                catch { }
            }
            else AppendLog(line);
        }

        void AppendLog(string line)
        {
            List<string> lines = new List<string>(_logBox.Lines);
            lines.Add(line);
            while (lines.Count > 2) lines.RemoveAt(0);
            _logBox.Lines = lines.ToArray();
        }

        static string _dataDir;

        static string DataDir
        {
            get { return _dataDir ?? (_dataDir = ResolveDataDir()); }
        }

        // Prefer the program folder; fall back to a per-user folder when the install
        // location is read-only (for example inside Program Files).
        static string ResolveDataDir()
        {
            string exeDir = Path.GetDirectoryName(Application.ExecutablePath);
            try
            {
                string probe = Path.Combine(exeDir, ".dockclock-write-test");
                File.WriteAllText(probe, "x");
                File.Delete(probe);
                return exeDir;
            }
            catch
            {
                string fallback = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DockClock");
                Directory.CreateDirectory(fallback);
                return fallback;
            }
        }

        static string IniPath { get { return Path.Combine(DataDir, "DockClock.ini"); } }
        static string LogPath { get { return Path.Combine(DataDir, "DockClock.log"); } }

        void LoadSettings()
        {
            try
            {
                if (!File.Exists(IniPath)) return;
                foreach (string raw in File.ReadAllLines(IniPath))
                {
                    string[] pair = raw.Split(new[] { '=' }, 2);
                    if (pair.Length != 2) continue;
                    string value = pair[1].Trim();
                    int number;
                    if (pair[0].Trim() == "brightness" && int.TryParse(value, out number) && number >= 10 && number <= 100) _brightness = number;
                    else if (pair[0].Trim() == "autostart") _autoStartRequested = value != "0";
                    else if (pair[0].Trim() == "uploadseconds")
                    {
                        double seconds;
                        if (double.TryParse(value, System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out seconds) && seconds >= 8 && seconds <= 65)
                            _durationSec = seconds;
                    }
                }
            }
            catch { }
        }

        void SaveSettings()
        {
            try
            {
                File.WriteAllText(IniPath, "# DockClock settings" + Environment.NewLine +
                    "brightness=" + _brightness + Environment.NewLine +
                    "autostart=" + (_autoStartRequested ? "1" : "0") + Environment.NewLine +
                    "uploadseconds=" + _durationSec.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + Environment.NewLine,
                    Encoding.UTF8);
            }
            catch (Exception ex) { Log("保存设置失败：" + ex.Message); }
        }
    }
}
