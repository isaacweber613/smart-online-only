using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SmartOnlineOnly
{
    public sealed class MainForm : Form
    {
        private readonly AppConfig _cfg;
        private readonly bool _startHidden;
        private readonly string _screenshotPath;
        private readonly NotifyIcon _tray;
        private readonly System.Windows.Forms.Timer _scheduleTimer;

        private Label _statusBadge;
        private Label _driveLabel;
        private ProgressBar _driveBar;
        private ListView _rootsList;
        private NumericUpDown _numSmallMB;
        private NumericUpDown _numMediumMB;
        private NumericUpDown _numMediumHours;
        private NumericUpDown _numLargeHours;
        private NumericUpDown _numIntervalHours;
        private CheckBox _chkStartup;
        private Label _summaryLabel;
        private Button _btnRunNow;
        private Button _btnPreview;
        private Button _btnPause;
        private Button _btnLog;
        private Button _btnUninstall;
        private ToolStripMenuItem _trayPauseItem;

        private bool _isBusy;
        private bool _reallyExit;
        private bool _suppressItemCheck;
        private bool _shownTrayHint;

        private static readonly Color BgPage = Color.FromArgb(247, 249, 252);
        private static readonly Color BgCard = Color.White;
        private static readonly Color BorderSubtle = Color.FromArgb(226, 232, 240);
        private static readonly Color TextPrimary = Color.FromArgb(15, 23, 42);
        private static readonly Color TextMuted = Color.FromArgb(100, 116, 139);
        private static readonly Color AccentBlue = Color.FromArgb(37, 99, 235);
        private static readonly Color GreenBg = Color.FromArgb(220, 252, 231);
        private static readonly Color GreenFg = Color.FromArgb(22, 101, 52);
        private static readonly Color AmberBg = Color.FromArgb(254, 243, 199);
        private static readonly Color AmberFg = Color.FromArgb(146, 64, 14);

        public MainForm(bool startHidden, string screenshotPath)
        {
            _cfg = AppConfig.Load();
            _startHidden = startHidden;
            _screenshotPath = screenshotPath;

            Text = Installer.AppName;
            Icon = Icon.ExtractAssociatedIcon(Installer.CurrentExePath);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            BackColor = BgPage;
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
            ClientSize = new Size(650, 615);

            BuildUi();

            var trayMenu = new ContextMenuStrip();
            trayMenu.Items.Add("Open Smart Online-Only", null, (s, e) => ShowFromTray());
            trayMenu.Items.Add("Run Now", null, (s, e) => StartRun(false));
            _trayPauseItem = new ToolStripMenuItem(_cfg.Enabled ? "Pause Automatic Runs" : "Resume Automatic Runs", null, (s, e) => TogglePause());
            trayMenu.Items.Add(_trayPauseItem);
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add("Exit", null, (s, e) => ExitApp());

            _tray = new NotifyIcon
            {
                Icon = Icon,
                Text = Installer.AppName,
                ContextMenuStrip = trayMenu,
                Visible = string.IsNullOrEmpty(_screenshotPath)
            };
            _tray.DoubleClick += (s, e) => ShowFromTray();

            _scheduleTimer = new System.Windows.Forms.Timer();
            UpdateTimerInterval();
            _scheduleTimer.Tick += (s, e) =>
            {
                if (_cfg.Enabled && !_isBusy) StartRun(false);
            };
            _scheduleTimer.Start();

            Load += MainForm_Load;
            FormClosing += MainForm_FormClosing;
        }

        private void BuildUi()
        {
            int pad = 20;
            int contentW = ClientSize.Width - (pad * 2);

            // Header row
            var title = new Label
            {
                Text = "Smart Online-Only",
                Font = new Font("Segoe UI Semibold", 15f),
                ForeColor = TextPrimary,
                AutoSize = true,
                Location = new Point(pad, 16)
            };
            Controls.Add(title);

            var subtitle = new Label
            {
                Text = "Keeps small and recently used cloud files local. Offloads big idle files automatically.",
                ForeColor = TextMuted,
                AutoSize = true,
                Location = new Point(pad, 46)
            };
            Controls.Add(subtitle);

            _statusBadge = new Label
            {
                AutoSize = false,
                Size = new Size(88, 26),
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Segoe UI Semibold", 9f),
                Location = new Point(ClientSize.Width - pad - 88, 18)
            };
            Controls.Add(_statusBadge);

            // Card 1: Drive + Cloud Folders
            var foldersCard = CreateCard(pad, 78, contentW, 215);
            Controls.Add(foldersCard);

            _driveLabel = new Label
            {
                Text = "Checking drive space...",
                Font = new Font("Segoe UI Semibold", 9.5f),
                ForeColor = TextPrimary,
                AutoSize = true,
                Location = new Point(14, 12)
            };
            foldersCard.Controls.Add(_driveLabel);

            _driveBar = new ProgressBar
            {
                Location = new Point(14, 34),
                Size = new Size(contentW - 28, 10),
                Style = ProgressBarStyle.Continuous
            };
            foldersCard.Controls.Add(_driveBar);

            var lblFolders = new Label
            {
                Text = "Detected Cloud Folders (uncheck any folder to leave it alone)",
                ForeColor = TextMuted,
                Font = new Font("Segoe UI", 8.8f),
                AutoSize = true,
                Location = new Point(14, 54)
            };
            foldersCard.Controls.Add(lblFolders);

            _rootsList = new ListView
            {
                Location = new Point(14, 76),
                Size = new Size(contentW - 28, 124),
                View = View.Details,
                FullRowSelect = true,
                CheckBoxes = true,
                BorderStyle = BorderStyle.FixedSingle,
                HeaderStyle = ColumnHeaderStyle.Nonclickable
            };
            _rootsList.Columns.Add("Folder", 235);
            _rootsList.Columns.Add("Provider", 90);
            _rootsList.Columns.Add("On Disk", 110);
            _rootsList.Columns.Add("Ready to Offload", 143);
            _rootsList.ItemChecked += RootsList_ItemChecked;
            foldersCard.Controls.Add(_rootsList);

            // Card 2: Smart Rules
            var rulesCard = CreateCard(pad, 305, contentW, 182);
            Controls.Add(rulesCard);

            var lblRulesTitle = new Label
            {
                Text = "Smart Offload Rules",
                Font = new Font("Segoe UI Semibold", 10f),
                ForeColor = TextPrimary,
                AutoSize = true,
                Location = new Point(14, 12)
            };
            rulesCard.Controls.Add(lblRulesTitle);

            int y = 44;
            AddRuleLabel(rulesCard, "Always keep files smaller than:", 14, y + 3);
            _numSmallMB = AddNum(rulesCard, 250, y, 1, 5000, _cfg.SmallFileLimitMB);
            AddRuleLabel(rulesCard, "MB locally (docs, PDFs, photos)", 332, y + 3);

            y += 34;
            AddRuleLabel(rulesCard, "Offload files up to:", 14, y + 3);
            _numMediumMB = AddNum(rulesCard, 250, y, 10, 50000, _cfg.MediumFileLimitMB);
            AddRuleLabel(rulesCard, "MB after", 332, y + 3);
            _numMediumHours = AddNum(rulesCard, 396, y, 1, 720, _cfg.MediumKeepHours);
            AddRuleLabel(rulesCard, "hours untouched", 478, y + 3);

            y += 34;
            AddRuleLabel(rulesCard, "Offload larger files after:", 14, y + 3);
            _numLargeHours = AddNum(rulesCard, 250, y, 1, 720, _cfg.LargeKeepHours);
            AddRuleLabel(rulesCard, "hours untouched (videos, zips)", 332, y + 3);

            y += 34;
            AddRuleLabel(rulesCard, "Check automatically every:", 14, y + 3);
            _numIntervalHours = AddNum(rulesCard, 250, y, 1, 48, _cfg.CheckIntervalHours);
            AddRuleLabel(rulesCard, "hours (skips unsynced and pinned files)", 332, y + 3);

            EventHandler ruleChanged = (s, e) => SaveRulesFromUi();
            _numSmallMB.ValueChanged += ruleChanged;
            _numMediumMB.ValueChanged += ruleChanged;
            _numMediumHours.ValueChanged += ruleChanged;
            _numLargeHours.ValueChanged += ruleChanged;
            _numIntervalHours.ValueChanged += ruleChanged;

            // Startup checkbox + status line
            _chkStartup = new CheckBox
            {
                Text = "Start automatically when I sign in to Windows (runs silently in system tray)",
                AutoSize = true,
                ForeColor = TextPrimary,
                Location = new Point(pad, 498),
                Checked = Installer.IsAutoStartEnabled()
            };
            _chkStartup.CheckedChanged += ChkStartup_CheckedChanged;
            Controls.Add(_chkStartup);

            _summaryLabel = new Label
            {
                Location = new Point(pad, 526),
                Size = new Size(contentW, 24),
                ForeColor = TextMuted,
                Text = FormatSummaryLine()
            };
            Controls.Add(_summaryLabel);

            // Buttons row
            int btnY = 560;
            _btnRunNow = new Button
            {
                Text = "Run Now",
                Location = new Point(pad, btnY),
                Size = new Size(116, 36),
                BackColor = AccentBlue,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI Semibold", 9.5f),
                Cursor = Cursors.Hand
            };
            _btnRunNow.FlatAppearance.BorderSize = 0;
            _btnRunNow.Click += (s, e) => StartRun(false);
            Controls.Add(_btnRunNow);

            _btnPreview = CreateSecondaryButton("Scan Preview", pad + 126, btnY, 118);
            _btnPreview.Click += (s, e) => StartRun(true);
            Controls.Add(_btnPreview);

            _btnPause = CreateSecondaryButton(_cfg.Enabled ? "Pause" : "Resume", pad + 254, btnY, 94);
            _btnPause.Click += (s, e) => TogglePause();
            Controls.Add(_btnPause);

            _btnLog = CreateSecondaryButton("View Log", pad + 358, btnY, 96);
            _btnLog.Click += (s, e) => OpenLog();
            Controls.Add(_btnLog);

            _btnUninstall = CreateSecondaryButton("Uninstall", ClientSize.Width - pad - 96, btnY, 96);
            _btnUninstall.ForeColor = Color.FromArgb(185, 28, 28);
            _btnUninstall.Click += (s, e) => PromptUninstall();
            Controls.Add(_btnUninstall);

            RefreshStatusBadge();
            RefreshDriveBar();
        }

        private static Panel CreateCard(int x, int y, int w, int h)
        {
            var p = new Panel
            {
                Location = new Point(x, y),
                Size = new Size(w, h),
                BackColor = BgCard
            };
            p.Paint += (s, e) =>
            {
                using (var pen = new Pen(BorderSubtle))
                    e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1);
            };
            return p;
        }

        private static void AddRuleLabel(Control parent, string text, int x, int y)
        {
            parent.Controls.Add(new Label
            {
                Text = text,
                AutoSize = true,
                ForeColor = TextPrimary,
                Location = new Point(x, y)
            });
        }

        private static NumericUpDown AddNum(Control parent, int x, int y, int min, int max, int val)
        {
            var n = new NumericUpDown
            {
                Location = new Point(x, y),
                Size = new Size(74, 25),
                Minimum = min,
                Maximum = max,
                Value = Math.Max(min, Math.Min(max, val))
            };
            parent.Controls.Add(n);
            return n;
        }

        private static Button CreateSecondaryButton(string text, int x, int y, int w)
        {
            var b = new Button
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, 36),
                BackColor = BgCard,
                ForeColor = TextPrimary,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderColor = BorderSubtle;
            return b;
        }

        private void MainForm_Load(object sender, EventArgs e)
        {
            if (_startHidden)
            {
                BeginInvoke(new Action(() =>
                {
                    Hide();
                    if (_cfg.Enabled) StartRun(false);
                }));
            }
            else
            {
                StartRun(true);
            }
        }

        private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (!_reallyExit && string.IsNullOrEmpty(_screenshotPath))
            {
                e.Cancel = true;
                Hide();
                if (!_shownTrayHint)
                {
                    _shownTrayHint = true;
                    _tray.ShowBalloonTip(2500, Installer.AppName,
                        "Still running in the system tray. Right-click the icon to exit.",
                        ToolTipIcon.Info);
                }
            }
        }

        private void ShowFromTray()
        {
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
            RefreshDriveBar();
        }

        private void ExitApp()
        {
            _reallyExit = true;
            _tray.Visible = false;
            Application.Exit();
        }

        private void RefreshStatusBadge()
        {
            if (_cfg.Enabled)
            {
                _statusBadge.Text = "Active";
                _statusBadge.BackColor = GreenBg;
                _statusBadge.ForeColor = GreenFg;
            }
            else
            {
                _statusBadge.Text = "Paused";
                _statusBadge.BackColor = AmberBg;
                _statusBadge.ForeColor = AmberFg;
            }
            if (_btnPause != null) _btnPause.Text = _cfg.Enabled ? "Pause" : "Resume";
            if (_trayPauseItem != null) _trayPauseItem.Text = _cfg.Enabled ? "Pause Automatic Runs" : "Resume Automatic Runs";
        }

        private void RefreshDriveBar()
        {
            try
            {
                var di = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory));
                long total = di.TotalSize;
                long free = di.AvailableFreeSpace;
                long used = total - free;
                int pctUsed = total > 0 ? (int)Math.Round(100.0 * used / total) : 0;
                int pctFree = 100 - pctUsed;
                _driveLabel.Text = string.Format("System Drive ({0})  |  {1} free of {2} ({3}% free)",
                    di.Name.TrimEnd('\\'), OffloadEngine.FormatBytes(free), OffloadEngine.FormatBytes(total), pctFree);
                _driveBar.Value = Math.Max(0, Math.Min(100, pctUsed));
            }
            catch { }
        }

        private string FormatSummaryLine()
        {
            string freed = _cfg.TotalFreedBytes > 0
                ? "  |  Total offloaded: " + OffloadEngine.FormatBytes(_cfg.TotalFreedBytes)
                : "";
            string when = string.IsNullOrEmpty(_cfg.LastRunLocalTime) ? "" : " (" + _cfg.LastRunLocalTime + ")";
            return "Last run: " + _cfg.LastRunSummary + when + freed;
        }

        private void SaveRulesFromUi()
        {
            if (_numMediumMB.Value < _numSmallMB.Value)
                _numMediumMB.Value = _numSmallMB.Value;
            _cfg.SmallFileLimitMB = (int)_numSmallMB.Value;
            _cfg.MediumFileLimitMB = (int)_numMediumMB.Value;
            _cfg.MediumKeepHours = (int)_numMediumHours.Value;
            _cfg.LargeKeepHours = (int)_numLargeHours.Value;
            _cfg.CheckIntervalHours = (int)_numIntervalHours.Value;
            _cfg.Save();
            UpdateTimerInterval();
        }

        private void UpdateTimerInterval()
        {
            int hours = Math.Max(1, _cfg.CheckIntervalHours);
            _scheduleTimer.Interval = hours * 60 * 60 * 1000;
        }

        private void TogglePause()
        {
            _cfg.Enabled = !_cfg.Enabled;
            _cfg.Save();
            RefreshStatusBadge();
        }

        private void ChkStartup_CheckedChanged(object sender, EventArgs e)
        {
            try
            {
                Installer.SetAutoStart(_chkStartup.Checked);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not update startup setting: " + ex.Message, Installer.AppName,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void RootsList_ItemChecked(object sender, ItemCheckedEventArgs e)
        {
            if (_suppressItemCheck) return;
            string path = e.Item.Tag as string;
            if (string.IsNullOrEmpty(path)) return;
            if (e.Item.Checked) _cfg.DisabledRoots.Remove(path);
            else _cfg.DisabledRoots.Add(path);
            _cfg.Save();
        }

        private void OpenLog()
        {
            try
            {
                if (!File.Exists(AppConfig.LogPath))
                    AppConfig.AppendLog("Log opened.");
                Process.Start(new ProcessStartInfo(AppConfig.LogPath) { UseShellExecute = true });
            }
            catch { }
        }

        private void PromptUninstall()
        {
            var r = MessageBox.Show(
                "Remove Smart Online-Only from startup and delete its app folder and settings?\n\nYour Dropbox and OneDrive files will NOT be touched.",
                "Uninstall Smart Online-Only",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (r == DialogResult.Yes)
            {
                Installer.UninstallSelf();
                ExitApp();
            }
        }

        private void SetBusy(bool busy, string statusText)
        {
            _isBusy = busy;
            _btnRunNow.Enabled = !busy;
            _btnPreview.Enabled = !busy;
            if (!string.IsNullOrEmpty(statusText))
                _summaryLabel.Text = statusText;
        }

        private async void StartRun(bool dryRun)
        {
            if (_isBusy) return;
            SetBusy(true, dryRun ? "Scanning cloud folders..." : "Scanning and offloading...");
            try
            {
                var report = await Task.Run(() =>
                    OffloadEngine.Execute(_cfg, dryRun, msg =>
                    {
                        if (!IsDisposed && IsHandleCreated)
                            BeginInvoke(new Action(() => _summaryLabel.Text = msg));
                    }));

                PopulateRoots(report);
                RefreshDriveBar();

                if (dryRun)
                {
                    _summaryLabel.Text = report.Roots.Count == 0
                        ? "No Dropbox or OneDrive Cloud Files folders found for this Windows user."
                        : string.Format("Preview: {0} local across {1} folder(s), {2} files ({3}) ready to offload.",
                            OffloadEngine.FormatBytes(report.TotalLocalBytes),
                            report.Roots.Count,
                            report.TotalEligibleCount,
                            OffloadEngine.FormatBytes(report.TotalEligibleBytes));
                }
                else
                {
                    _summaryLabel.Text = FormatSummaryLine();
                }

                if (!string.IsNullOrEmpty(_screenshotPath))
                {
                    SetBusy(false, null);
                    await Task.Delay(350);
                    CaptureSelf(_screenshotPath);
                    _reallyExit = true;
                    Close();
                }
            }
            catch (Exception ex)
            {
                _summaryLabel.Text = "Error: " + ex.Message;
                AppConfig.AppendLog("UI ERROR: " + ex.Message);
            }
            finally
            {
                SetBusy(false, null);
            }
        }

        private void PopulateRoots(RunReport report)
        {
            _suppressItemCheck = true;
            _rootsList.Items.Clear();
            if (report.Roots.Count == 0)
            {
                var empty = new ListViewItem("No supported cloud folders detected");
                empty.SubItems.Add("-");
                empty.SubItems.Add("-");
                empty.SubItems.Add("Needs Dropbox/OneDrive CfApi");
                empty.Checked = false;
                _rootsList.Items.Add(empty);
            }
            else
            {
                foreach (var rr in report.Roots)
                {
                    var item = new ListViewItem(rr.Root.DisplayName);
                    item.Tag = rr.Root.LocalPath;
                    item.Checked = rr.Enabled;
                    string prov = rr.Root.Kind == CloudProviderKind.Dropbox ? "Dropbox"
                        : rr.Root.Kind == CloudProviderKind.OneDrive ? "OneDrive" : "Cloud Files";
                    if (!rr.ProviderRunning) prov += " (off)";
                    item.SubItems.Add(prov);
                    item.SubItems.Add(OffloadEngine.FormatBytes(rr.LocalBytes));
                    string ready = rr.EligiblePaths.Count > 0
                        ? string.Format("{0} ({1})", OffloadEngine.FormatBytes(rr.EligibleBytes), rr.EligiblePaths.Count)
                        : "0 B";
                    item.SubItems.Add(ready);
                    _rootsList.Items.Add(item);
                }
            }
            _suppressItemCheck = false;
        }

        private void CaptureSelf(string path)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
                using (var bmp = new Bitmap(Width, Height))
                {
                    DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height));
                    bmp.Save(path, ImageFormat.Png);
                }
            }
            catch { }
        }
    }
}
