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
        bool _updatingAuto;
        bool _balloonShown;
        double _nextPresenceCheck;
        double _nextAutoCheck;
        double _durationSec = 35;
        int _brightness = 70;
        bool _autoStartRequested = true;
        bool _autoUpdate = true;
        bool _updateChecking;
        bool _downloading;
        bool _hasDownloaded;
        string _skippedVersion = "";
        string _installerPath;
        double _nextUpdateCheck;
        UpdateInfo _update;
        CancellationTokenSource _downloadCancel;

        System.Windows.Forms.Timer _uiTimer;
        NotifyIcon _tray;
        Icon _icon;
        PreviewPanel _preview;
        Label _lblTime;
        Label _lblDevice;
        Label _lblNext;
        Label _lblBrightValue;
        Label _lblAutoState;
        Label _lblUpdate;
        SlimSlider _sliderBright;
        ToggleSwitch _toggleAuto;
        AccentButton _btnSync;
        AccentButton _btnHide;
        AccentButton _btnUpdate;
        TextBox _logBox;
        ToolTip _updateTip;
        ToolStripMenuItem _trayUpdate;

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
            previewCard.SetBounds(24, 96, 512, 244);
            Controls.Add(previewCard);
            _preview = new PreviewPanel();
            _preview.SetBounds(8, 8, 496, 228);
            _preview.BackColor = Theme.Surface;
            _preview.Paint += PaintPreview;
            previewCard.Controls.Add(_preview);

            Panel legend = new Panel();
            legend.SetBounds(24, 352, 512, 22);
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
            controls.SetBounds(24, 388, 512, 192);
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

            _lblUpdate = Inside(controls, 24, 146, 340, 30, "当前版本 " + AppInfo.Version, 8.5f, false);
            _lblUpdate.ForeColor = Theme.TextDim;
            _lblUpdate.AutoEllipsis = true;
            _btnUpdate = new AccentButton();
            _btnUpdate.Text = "检查更新";
            _btnUpdate.SetBounds(376, 142, 112, 30);
            _btnUpdate.Click += delegate { OnUpdateButton(); };
            controls.Controls.Add(_btnUpdate);
            _updateTip = new ToolTip();
            _updateTip.SetToolTip(_lblUpdate, "启动后自动检查 GitHub 发布页，每 6 小时检查一次");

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
            _nextUpdateCheck = _elapsed.Elapsed.TotalSeconds + 5;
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

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int RegisterWindowMessage(string message);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool ShowWindow(IntPtr window, int command);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool SetForegroundWindow(IntPtr window);

        const int SwRestore = 9;

        static readonly int TaskbarCreatedMessage = RegisterWindowMessage("TaskbarCreated");

        void BuildTray()
        {
            _tray = new NotifyIcon();
            _tray.Icon = _icon;
            _tray.Text = "底座时钟";
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("打开时钟", null, delegate { RestoreWindow(); });
            menu.Items.Add("立即同步", null, delegate { RequestManualSync(); });
            _trayUpdate = new ToolStripMenuItem("检查更新", null, delegate { RestoreWindow(); OnUpdateButton(); });
            menu.Items.Add(_trayUpdate);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出程序", null, delegate { ExitApp(); });
            _tray.ContextMenuStrip = menu;
            _tray.MouseClick += delegate (object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) RestoreWindow();
            };
            _tray.BalloonTipClicked += delegate { RestoreWindow(); ShowUpdatePrompt(); };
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
            if (!_closing && WindowState == FormWindowState.Minimized && _tray != null) HideToTray();
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x001E) _clockChanged = true; // WM_TIMECHANGE
            // Explorer broadcasts this after a restart; without re-adding the icon the
            // notification-area entry silently disappears.
            if (message.Msg == TaskbarCreatedMessage) RefreshTrayIcon();
            base.WndProc(ref message);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // The title-bar X (and Alt+F4) exits the program. Only minimizing keeps
            // it alive in the notification area.
            _closing = true;
            if (_upload != null) _upload.Cancel();
            if (_downloadCancel != null) _downloadCancel.Cancel();
            if (_uiTimer != null) _uiTimer.Dispose();
            if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
            if (_icon != null) _icon.Dispose();
            base.OnFormClosing(e);
        }

        void HideToTray()
        {
            Hide();
            if (_tray != null && !_balloonShown && !_startInTray)
            {
                _tray.ShowBalloonTip(1600, "底座时钟", "已在通知区域继续运行", ToolTipIcon.None);
                _balloonShown = true;
            }
        }

        void RefreshTrayIcon()
        {
            if (_closing || _tray == null || _icon == null) return;
            _tray.Icon = _icon;
            _tray.Visible = false;
            _tray.Visible = true;
        }

        void RestoreWindow()
        {
            if (_closing) return;
            ShowInTaskbar = true;
            Show();
            WindowState = FormWindowState.Normal;
            ShowWindow(Handle, SwRestore);
            // A tray click does not always grant foreground rights. Bring the window
            // above other windows even when Windows refuses Activate().
            TopMost = true;
            TopMost = false;
            BringToFront();
            Activate();
            SetForegroundWindow(Handle);
        }

        void ExitApp()
        {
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

        void OnUpdateButton()
        {
            if (_downloading)
            {
                if (_downloadCancel != null) _downloadCancel.Cancel();
                return;
            }
            if (_hasDownloaded && _installerPath != null)
            {
                InstallDownloaded();
                return;
            }
            if (_update != null)
            {
                ShowUpdatePrompt();
                return;
            }
            StartUpdateCheck(true);
        }

        void StartUpdateCheck(bool manual)
        {
            if (_updateChecking || _downloading || _closing) return;
            _updateChecking = true;
            SetUpdateStatus("正在检查更新…", Theme.TextDim);
            _btnUpdate.Text = "检查中…";
            _btnUpdate.Invalidate();

            Thread worker = new Thread(new ThreadStart(delegate
            {
                string error;
                UpdateInfo found = null;
                try { found = Updater.Check(out error); }
                catch (Exception ex) { error = "检查更新失败：" + ex.Message; }
                try
                {
                    BeginInvoke(new Action(delegate { OnUpdateChecked(manual, found, error); }));
                }
                catch { }
            }));
            worker.IsBackground = true;
            worker.Start();
        }

        void OnUpdateChecked(bool manual, UpdateInfo found, string error)
        {
            _updateChecking = false;
            if (_closing || IsDisposed) return;
            _nextUpdateCheck = _elapsed.Elapsed.TotalSeconds + (error != null ? 30 * 60 : 6 * 3600);
            _btnUpdate.Invalidate();

            if (error != null)
            {
                SetUpdateStatus("检查更新失败 · 点击重试", Theme.Warning);
                _btnUpdate.Text = "重试";
                Log("检查更新失败：" + error);
                if (manual) MessageBox.Show(error, "检查更新", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (found == null)
            {
                _update = null;
                SetUpdateStatus("当前版本 " + AppInfo.Version + " · 已是最新", Theme.TextDim);
                _btnUpdate.Text = "检查更新";
                UpdateTrayText();
                Log("检查更新：已是最新版本");
                if (manual)
                    MessageBox.Show("当前已是最新版本（" + AppInfo.Version + "）。", "检查更新",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (_update != null && found.Version != _update.Version)
            {
                _hasDownloaded = false;
                _installerPath = null;
            }
            _update = found;
            SetUpdateStatus("发现新版本 " + found.Tag + " · 点击更新", Theme.Accent);
            _btnUpdate.Text = found.HasInstaller ? "立即更新" : "打开发布页";
            UpdateTrayText();
            Log("发现新版本 " + found.Tag + (found.HasInstaller ? "，安装包 " + found.AssetName : "，暂无安装包"));

            if (manual)
            {
                ShowUpdatePrompt();
                return;
            }

            // The automatic check should never steal focus from the tray. If the
            // window is already open, show the dialog; otherwise use a balloon.
            bool skipped = found.Version.ToString() == _skippedVersion;
            if (!skipped)
            {
                if (Visible && WindowState != FormWindowState.Minimized)
                    ShowUpdatePrompt();
                else if (_tray != null)
                    _tray.ShowBalloonTip(4000, "发现新版本 " + found.Tag,
                        found.HasInstaller ? "点击通知区域图标，一键下载并安装" : "点击通知区域图标查看发布页面",
                        ToolTipIcon.Info);
            }
        }

        void ShowUpdatePrompt()
        {
            if (_update == null || _closing) return;
            using (UpdateDialog dialog = new UpdateDialog(_update))
            {
                dialog.ShowDialog(this);
                if (dialog.Choice == UpdateDialog.UpdateChoice.Skip)
                {
                    _skippedVersion = _update.Version.ToString();
                    SaveSettings();
                    SetUpdateStatus("已跳过 " + _update.Tag + " · 可手动更新", Theme.TextDim);
                    Log("已跳过版本 " + _update.Tag);
                    return;
                }
                if (dialog.Choice == UpdateDialog.UpdateChoice.Install)
                    BeginUpdateInstall();
            }
        }

        void BeginUpdateInstall()
        {
            if (_update == null || _closing) return;
            if (_hasDownloaded && _installerPath != null)
            {
                InstallDownloaded();
                return;
            }

            if (!Updater.IsInstalledCopy(Application.ExecutablePath))
            {
                if (MessageBox.Show("当前运行的是免安装版本，自动安装会装到默认目录。\n\n是否打开 GitHub 发布页面手动下载？",
                    "检查更新", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    Updater.OpenPage(_update.PageUrl);
                return;
            }

            if (!_update.HasInstaller)
            {
                if (MessageBox.Show("这个版本还没有上传安装包。\n\n是否打开 GitHub 发布页面？",
                    "检查更新", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    Updater.OpenPage(_update.PageUrl);
                return;
            }

            StartDownload();
        }

        void StartDownload()
        {
            UpdateInfo info = _update;
            if (info == null || !info.HasInstaller) return;

            string directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DockClock", "Updates");
            string fileName = Path.GetFileName(info.AssetName);
            if (string.IsNullOrEmpty(fileName)) fileName = "DockClock-Setup-" + info.Version + ".exe";
            string destination = Path.Combine(directory, fileName);

            _hasDownloaded = false;
            _installerPath = null;
            _downloading = true;
            _downloadCancel = new CancellationTokenSource();
            CancellationTokenSource cancel = _downloadCancel;
            SetUpdateStatus("正在下载 " + info.Tag + " · 0%", Theme.Accent);
            _btnUpdate.Text = "取消下载";
            _btnUpdate.Invalidate();

            Thread worker = new Thread(new ThreadStart(delegate
            {
                string error = null;
                try
                {
                    Updater.Download(info, destination,
                        delegate (int percent) { ReportDownload(percent, info); }, cancel.Token);
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) { error = ex.Message; }
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        OnDownloadFinished(info, destination, error, cancel.IsCancellationRequested);
                    }));
                }
                catch { }
            }));
            worker.IsBackground = true;
            worker.Start();
        }

        void ReportDownload(int percent, UpdateInfo info)
        {
            if (_closing || IsDisposed) return;
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (_closing || !_downloading) return;
                    SetUpdateStatus("正在下载 " + info.Tag + " · " + percent + "%", Theme.Accent);
                }));
            }
            catch { }
        }

        void OnDownloadFinished(UpdateInfo info, string path, string error, bool cancelled)
        {
            _downloading = false;
            if (_downloadCancel != null)
            {
                _downloadCancel.Dispose();
                _downloadCancel = null;
            }
            if (_closing || IsDisposed) return;
            _btnUpdate.Invalidate();

            if (cancelled)
            {
                SetUpdateStatus("已取消下载 · 点击重试", Theme.TextDim);
                _btnUpdate.Text = "立即更新";
                Log("已取消下载更新");
                return;
            }

            if (error != null)
            {
                SetUpdateStatus("下载失败 · 点击重试", Theme.Warning);
                _btnUpdate.Text = "重试";
                Log("下载更新失败：" + error);
                MessageBox.Show("下载更新失败：" + error, "检查更新", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _hasDownloaded = true;
            _installerPath = path;
            SetUpdateStatus("新版本 " + info.Tag + " 已下载 · 点击安装", Theme.Accent);
            _btnUpdate.Text = "安装更新";
            UpdateTrayText();
            Log("更新安装包已下载：" + path);

            if (MessageBox.Show("新版本 " + info.Tag + " 已下载完成。\n\n现在退出程序并安装吗？", "检查更新",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                InstallDownloaded();
        }

        void InstallDownloaded()
        {
            if (!_hasDownloaded || string.IsNullOrEmpty(_installerPath) || !File.Exists(_installerPath))
            {
                _hasDownloaded = false;
                _installerPath = null;
                SetUpdateStatus("安装包不存在 · 请重新下载", Theme.Warning);
                _btnUpdate.Text = _update == null ? "检查更新" : "立即更新";
                return;
            }
            if (!Updater.IsInstalledCopy(Application.ExecutablePath))
            {
                MessageBox.Show("当前运行的是免安装版本，不能自动覆盖安装。\n请先运行安装版，或手动打开下载页面。",
                    "检查更新", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (_syncing && MessageBox.Show("正在向底座传输动画，安装会中断本次传输。\n\n继续安装吗？", "检查更新",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            Log("启动更新安装程序，退出当前版本");
            int processId = System.Diagnostics.Process.GetCurrentProcess().Id;
            if (!Updater.LaunchInstallerAfterExit(_installerPath, processId))
            {
                MessageBox.Show("无法启动安装程序，请手动运行：\n" + _installerPath, "检查更新",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            Close();
        }

        void SetUpdateStatus(string text, Color color)
        {
            if (_lblUpdate == null) return;
            _lblUpdate.Text = text;
            _lblUpdate.ForeColor = color;
            if (_updateTip != null) _updateTip.SetToolTip(_lblUpdate, text);
        }

        void UpdateTrayText()
        {
            if (_trayUpdate == null) return;
            if (_hasDownloaded) _trayUpdate.Text = "安装新版本";
            else if (_update != null)
                _trayUpdate.Text = _update.HasInstaller ? "下载并安装 " + _update.Tag : "查看新版本 " + _update.Tag;
            else _trayUpdate.Text = "检查更新";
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
            if (_autoUpdate && elapsed >= _nextUpdateCheck && !_updateChecking && !_downloading && !_hasDownloaded && !_closing)
            {
                _nextUpdateCheck = elapsed + 6 * 3600;
                StartUpdateCheck(false);
            }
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
            string trayText = "底座时钟 " + clock;
            if (_tray != null && _tray.Text != trayText) _tray.Text = trayText;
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
                    else if (pair[0].Trim() == "updatecheck") _autoUpdate = value != "0";
                    else if (pair[0].Trim() == "skippedversion") _skippedVersion = value;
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
                    "updatecheck=" + (_autoUpdate ? "1" : "0") + Environment.NewLine +
                    "skippedversion=" + _skippedVersion + Environment.NewLine +
                    "uploadseconds=" + _durationSec.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + Environment.NewLine,
                    Encoding.UTF8);
            }
            catch (Exception ex) { Log("保存设置失败：" + ex.Message); }
        }
    }
}
