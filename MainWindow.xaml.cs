using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Threading;
using Microsoft.Win32;
using Application = System.Windows.Application;
using MessageBox = System.Windows.MessageBox;

namespace GHelperAutoProfileSwitcher
{
    public partial class MainWindow : Window
    {
        private const int ProcessScanIntervalSeconds = 2;
        private const int SwitchFailureCooldownSeconds = 60;
        private const int MaxTrayTooltipLength = 63;

        private readonly AppConfig _config;
        private readonly ObservableCollection<AppProfile> _profiles;
        private readonly DispatcherTimer _timer;

        private NotifyIcon? _notifyIcon;
        private IntPtr _currentIconHandle = IntPtr.Zero;
        private ToolStripMenuItem? _statusModeMenuItem;
        private ToolStripMenuItem? _statusRuleMenuItem;
        private ToolStripMenuItem? _statusPendingMenuItem;
        private ToolStripMenuItem? _pauseMenuItem;
        private ToolStripMenuItem? _resumeMenuItem;

        private TargetMode _currentMode = TargetMode.Balanced;
        private bool _isCustomModeActive = false;
        private int? _currentCustomModeRaw = null;
        private bool _isGHelperRunning = true;

        private bool _isInitializing = true;
        private bool _isTickRunning = false;
        private bool _isSwitching = false;
        private bool _isFirstEvaluation = true;
        private bool _forceImmediateEval = true;
        private bool _configJustChanged = false;
        private bool _bypassDelayOnce = false;
        private DateTime _lastScanUtc = DateTime.MinValue;

        private bool _hadMatchedProfile = false;
        private TargetMode? _lastEvaluatedTargetMode = null;
        private string? _lastEvaluatedRuleKey = null;
        private bool? _lastWasOnBattery = null;
        private string _activeMatchSummary = "Default (Balanced)";

        // Pending delayed switch state
        private TargetMode? _pendingTargetMode = null;
        private DateTime _pendingSinceUtc = DateTime.MinValue;
        private int _pendingDelaySeconds = 0;
        private bool _pendingIsAppExit = false;

        // Failure tracking / backoff state
        private TargetMode? _failedTargetMode = null;
        private DateTime _failedCooldownUntilUtc = DateTime.MinValue;
        private bool _hasShownFailureBalloon = false;
        private string? _warningMessage = null;

        // Pause state
        private bool _isPaused = false;
        private DateTime? _pauseUntil = null;
        private int _lastSelectedPauseIndex = 4; // Default to 'Indefinitely'

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Auto)]
        private static extern bool DestroyIcon(IntPtr handle);

        private static GraphicsPath CreateRoundedRectPath(RectangleF rect, float radius)
        {
            float d = radius * 2f;
            var path = new GraphicsPath();
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static bool IsRunningOnBattery()
        {
            return SystemInformation.PowerStatus.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Offline;
        }

        private string FormatCurrentModeDisplay()
        {
            if (_isCustomModeActive)
            {
                return _currentCustomModeRaw.HasValue ? $"Custom (#{_currentCustomModeRaw.Value})" : "Custom";
            }
            return _currentMode.ToString();
        }

        private int GetPendingRemainingSeconds()
        {
            if (!_pendingTargetMode.HasValue)
            {
                return 0;
            }
            double remaining = _pendingDelaySeconds - (DateTime.UtcNow - _pendingSinceUtc).TotalSeconds;
            return Math.Max(0, (int)Math.Ceiling(remaining));
        }

        private void ClearPendingSwitch()
        {
            _pendingTargetMode = null;
            _pendingDelaySeconds = 0;
            _pendingIsAppExit = false;
        }

        private void ClearSwitchFailure()
        {
            _failedTargetMode = null;
            _failedCooldownUntilUtc = DateTime.MinValue;
            _hasShownFailureBalloon = false;
            if (_isGHelperRunning)
            {
                _warningMessage = null;
            }
        }

        private void SetTrayTooltip(string text)
        {
            if (_notifyIcon == null) return;
            if (text.Length > MaxTrayTooltipLength)
            {
                text = text[..(MaxTrayTooltipLength - 3)] + "...";
            }
            _notifyIcon.Text = text;
        }

        private void UpdateTrayIcon()
        {
            if (_notifyIcon == null) return;
            const int size = 32;
            using (Bitmap bitmap = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bitmap))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.Clear(System.Drawing.Color.Transparent);

                    System.Drawing.Color topColor;
                    System.Drawing.Color bottomColor;
                    System.Drawing.Color borderColor;
                    System.Drawing.Color textColor = System.Drawing.Color.White;

                    if (_isPaused || !_isGHelperRunning)
                    {
                        topColor = System.Drawing.Color.FromArgb(110, 118, 129);
                        bottomColor = System.Drawing.Color.FromArgb(66, 72, 82);
                        borderColor = System.Drawing.Color.FromArgb(170, 178, 189);
                    }
                    else if (_isCustomModeActive)
                    {
                        topColor = System.Drawing.Color.FromArgb(171, 71, 188);
                        bottomColor = System.Drawing.Color.FromArgb(106, 27, 154);
                        borderColor = System.Drawing.Color.FromArgb(225, 190, 231);
                    }
                    else
                    {
                        switch (_currentMode)
                        {
                            case TargetMode.Silent:
                                topColor = System.Drawing.Color.FromArgb(41, 182, 246);
                                bottomColor = System.Drawing.Color.FromArgb(2, 119, 189);
                                borderColor = System.Drawing.Color.FromArgb(144, 218, 252);
                                break;
                            case TargetMode.Turbo:
                                topColor = System.Drawing.Color.FromArgb(255, 82, 82);
                                bottomColor = System.Drawing.Color.FromArgb(183, 28, 28);
                                borderColor = System.Drawing.Color.FromArgb(255, 158, 158);
                                break;
                            default: // Balanced
                                topColor = System.Drawing.Color.FromArgb(255, 255, 255);
                                bottomColor = System.Drawing.Color.FromArgb(212, 220, 232);
                                borderColor = System.Drawing.Color.FromArgb(76, 86, 106);
                                textColor = System.Drawing.Color.FromArgb(24, 30, 40);
                                break;
                        }
                    }

                    var badgeRect = new RectangleF(1.5f, 1.5f, size - 3f, size - 3f);
                    using (GraphicsPath badgePath = CreateRoundedRectPath(badgeRect, 7f))
                    {
                        using (var bgBrush = new LinearGradientBrush(badgeRect, topColor, bottomColor, LinearGradientMode.Vertical))
                        {
                            g.FillPath(bgBrush, badgePath);
                        }

                        using (var borderPen = new Pen(borderColor, 1.75f))
                        {
                            g.DrawPath(borderPen, badgePath);
                        }
                    }

                    if (_isPaused)
                    {
                        using (var barBrush = new SolidBrush(System.Drawing.Color.White))
                        {
                            g.FillRectangle(barBrush, 9f, 8f, 5f, 16f);
                            g.FillRectangle(barBrush, 18f, 8f, 5f, 16f);
                        }
                    }
                    else
                    {
                        // Performance gauge icon: needle left = Silent, up = Balanced/Custom, right = Turbo
                        float cx = 16f;
                        float cy = 17.5f;
                        float r = 8.5f;
                        var arcRect = new RectangleF(cx - r, cy - r, r * 2f, r * 2f);

                        using (var arcPen = new Pen(textColor, 2.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        {
                            g.DrawArc(arcPen, arcRect, 145f, 250f);
                        }

                        (float nx, float ny) = _isCustomModeActive
                            ? (cx, cy - 7.2f)
                            : _currentMode switch
                            {
                                TargetMode.Silent => (cx - 6.2f, cy - 3.6f),
                                TargetMode.Turbo => (cx + 6.2f, cy - 3.6f),
                                _ => (cx, cy - 7.2f)
                            };

                        using (var needlePen = new Pen(textColor, 2.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        {
                            g.DrawLine(needlePen, cx, cy, nx, ny);
                        }

                        using (var pivotBrush = new SolidBrush(textColor))
                        {
                            g.FillEllipse(pivotBrush, cx - 2.3f, cy - 2.3f, 4.6f, 4.6f);
                        }
                    }
                }

                IntPtr hIcon = bitmap.GetHicon();
                System.Drawing.Icon newIcon = System.Drawing.Icon.FromHandle(hIcon);

                var oldIcon = _notifyIcon.Icon;
                _notifyIcon.Icon = newIcon;

                if (_currentIconHandle != IntPtr.Zero)
                {
                    DestroyIcon(_currentIconHandle);
                }
                if (oldIcon != null && oldIcon != SystemIcons.Application)
                {
                    oldIcon.Dispose();
                }
                _currentIconHandle = hIcon;
            }

            UpdateTrayTextAndMenu();
        }

        private void UpdateTrayTextAndMenu()
        {
            if (_notifyIcon == null) return;

            string modeDisplay = FormatCurrentModeDisplay();
            int remaining = GetPendingRemainingSeconds();
            bool showPending = _config.ShowPendingSwitchStatus && _pendingTargetMode.HasValue && !_isPaused && _isGHelperRunning;

            string tooltip;
            if (_isPaused)
            {
                tooltip = "G-Helper Agent - Paused";
            }
            else if (!_isGHelperRunning)
            {
                tooltip = "G-Helper Agent - G-Helper not running";
            }
            else if (showPending)
            {
                tooltip = $"G-Helper - {modeDisplay} → {_pendingTargetMode} ({remaining}s)";
            }
            else if (_config.ShowActiveMatch)
            {
                tooltip = $"G-Helper - {modeDisplay} | {_activeMatchSummary}";
            }
            else
            {
                tooltip = $"G-Helper - {modeDisplay}";
            }

            SetTrayTooltip(tooltip);

            if (_statusModeMenuItem != null)
            {
                _statusModeMenuItem.Text = _isPaused
                    ? $"Mode: {modeDisplay} (Paused)"
                    : (!_isGHelperRunning ? "G-Helper Not Running" : $"Mode: {modeDisplay}");
            }

            if (_statusRuleMenuItem != null)
            {
                _statusRuleMenuItem.Visible = _config.ShowActiveMatch && !_isPaused && _isGHelperRunning;
                _statusRuleMenuItem.Text = $"Rule: {_activeMatchSummary}";
            }

            if (_statusPendingMenuItem != null)
            {
                _statusPendingMenuItem.Visible = showPending;
                if (showPending)
                {
                    _statusPendingMenuItem.Text = $"Switching → {_pendingTargetMode} in {remaining}s";
                }
            }
        }

        private void UpdateStatusUI()
        {
            CurrentModeText.Text = FormatCurrentModeDisplay();

            if (_config.EnablePowerAwareness)
            {
                PowerStateText.Text = IsRunningOnBattery() ? "[Battery]" : "[AC]";
                PowerStateText.Visibility = Visibility.Visible;
            }
            else
            {
                PowerStateText.Visibility = Visibility.Collapsed;
            }

            bool showPending = _config.ShowPendingSwitchStatus && _pendingTargetMode.HasValue && !_isPaused && _isGHelperRunning;
            if (showPending)
            {
                int remaining = GetPendingRemainingSeconds();
                PendingSwitchText.Text = $"→ {_pendingTargetMode} in {remaining}s";
                PendingSwitchText.Visibility = Visibility.Visible;
            }
            else
            {
                PendingSwitchText.Visibility = Visibility.Collapsed;
            }

            if (_config.ShowActiveMatch)
            {
                ActiveRuleText.Text = _activeMatchSummary;
                ActiveRulePanel.Visibility = Visibility.Visible;
            }
            else
            {
                ActiveRulePanel.Visibility = Visibility.Collapsed;
            }

            if (!string.IsNullOrEmpty(_warningMessage))
            {
                WarningText.Text = _warningMessage;
                WarningPanel.Visibility = Visibility.Visible;
                RetrySwitchButton.Visibility = _failedTargetMode.HasValue && _isGHelperRunning
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            }
            else
            {
                WarningPanel.Visibility = Visibility.Collapsed;
                RetrySwitchButton.Visibility = Visibility.Collapsed;
            }

            UpdateTrayTextAndMenu();
        }

        public MainWindow()
        {
            InitializeComponent();

            ModeColumn.ItemsSource = Enum.GetValues(typeof(TargetMode));

            _config = ConfigManager.LoadConfig();
            _profiles = new ObservableCollection<AppProfile>(_config.Profiles);
            ProfilesGrid.ItemsSource = _profiles;

            DefaultModeComboBox.ItemsSource = Enum.GetValues(typeof(TargetMode));
            DefaultModeComboBox.SelectedItem = _config.DefaultMode;

            var initialInfo = GHelperStatus.GetCurrentModeInfo();
            if (initialInfo.Mode.HasValue)
            {
                _currentMode = initialInfo.Mode.Value;
                _isCustomModeActive = false;
            }
            else if (initialInfo.IsCustomMode)
            {
                _currentMode = _config.DefaultMode;
                _isCustomModeActive = true;
                _currentCustomModeRaw = initialInfo.RawModeValue;
            }
            else
            {
                _currentMode = _config.DefaultMode;
            }

            _activeMatchSummary = $"Default ({_config.DefaultMode})";

            SetupTrayIcon();
            CheckStartWithWindows();
            UpdateStatusUI();

            SystemEvents.PowerModeChanged += SystemEvents_PowerModeChanged;

            _isInitializing = false;

            _timer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            _timer.Tick += Timer_Tick;
            _timer.Start();
        }

        public void BringToForeground()
        {
            Show();
            if (WindowState == WindowState.Minimized)
            {
                WindowState = WindowState.Normal;
            }
            Activate();
            Topmost = true;
            Topmost = false;
            Focus();
        }

        private void SetupTrayIcon()
        {
            _notifyIcon = new NotifyIcon
            {
                Visible = true
            };

            _notifyIcon.DoubleClick += (s, e) => BringToForeground();

            var contextMenu = new ContextMenuStrip();

            _statusModeMenuItem = new ToolStripMenuItem("Mode: Balanced") { Enabled = false };
            contextMenu.Items.Add(_statusModeMenuItem);

            _statusRuleMenuItem = new ToolStripMenuItem("Rule: Default") { Enabled = false };
            contextMenu.Items.Add(_statusRuleMenuItem);

            _statusPendingMenuItem = new ToolStripMenuItem("Switching...") { Enabled = false, Visible = false };
            contextMenu.Items.Add(_statusPendingMenuItem);

            contextMenu.Items.Add(new ToolStripSeparator());

            contextMenu.Items.Add("Open", null, (s, e) => BringToForeground());
            contextMenu.Items.Add("Settings...", null, (s, e) => OpenSettingsDialog());

            _pauseMenuItem = new ToolStripMenuItem("Pause Agent");
            _pauseMenuItem.DropDownItems.Add("1 Hour", null, (s, e) => PauseAgent(1));
            _pauseMenuItem.DropDownItems.Add("4 Hours", null, (s, e) => PauseAgent(4));
            _pauseMenuItem.DropDownItems.Add("8 Hours", null, (s, e) => PauseAgent(8));
            _pauseMenuItem.DropDownItems.Add("24 Hours", null, (s, e) => PauseAgent(24));
            _pauseMenuItem.DropDownItems.Add("Indefinitely", null, (s, e) => PauseAgent(0));
            contextMenu.Items.Add(_pauseMenuItem);

            _resumeMenuItem = new ToolStripMenuItem("Resume Agent");
            _resumeMenuItem.Click += (s, e) => ResumeAgent();
            _resumeMenuItem.Visible = false;
            contextMenu.Items.Add(_resumeMenuItem);

            contextMenu.Items.Add(new ToolStripSeparator());

            contextMenu.Items.Add("Exit", null, (s, e) => ShutdownApplication());

            _notifyIcon.ContextMenuStrip = contextMenu;
            UpdateTrayIcon();
        }

        private void ShutdownApplication()
        {
            _timer.Stop();
            SystemEvents.PowerModeChanged -= SystemEvents_PowerModeChanged;
            CleanupTrayIcon();
            Application.Current.Shutdown();
        }

        private void CleanupTrayIcon()
        {
            if (_notifyIcon != null)
            {
                _notifyIcon.Visible = false;
                var oldIcon = _notifyIcon.Icon;
                _notifyIcon.Icon = null;
                if (oldIcon != null && oldIcon != SystemIcons.Application)
                {
                    oldIcon.Dispose();
                }
                _notifyIcon.Dispose();
                _notifyIcon = null;
            }

            if (_currentIconHandle != IntPtr.Zero)
            {
                DestroyIcon(_currentIconHandle);
                _currentIconHandle = IntPtr.Zero;
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            _timer.Stop();
            SystemEvents.PowerModeChanged -= SystemEvents_PowerModeChanged;
            CleanupTrayIcon();
            base.OnClosed(e);
        }

        private void SystemEvents_PowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.StatusChange || e.Mode == PowerModes.Resume)
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _forceImmediateEval = true;
                    UpdateStatusUI();
                }));
            }
        }

        private static HashSet<string> GetRunningProcessNames()
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Process[] processes = Process.GetProcesses();
            try
            {
                foreach (var proc in processes)
                {
                    names.Add(proc.ProcessName);
                }
            }
            finally
            {
                foreach (var proc in processes)
                {
                    proc.Dispose();
                }
            }
            return names;
        }

        private async void Timer_Tick(object? sender, EventArgs e)
        {
            if (_isTickRunning) return;
            _isTickRunning = true;
            try
            {
                await EvaluateTickAsync();
            }
            finally
            {
                _isTickRunning = false;
            }
        }

        private async Task EvaluateTickAsync()
        {
            if (_isPaused)
            {
                ClearPendingSwitch();
                if (_pauseUntil.HasValue && DateTime.Now >= _pauseUntil.Value)
                {
                    ResumeAgent();
                }
                else
                {
                    if (_pauseUntil.HasValue)
                    {
                        var remaining = _pauseUntil.Value - DateTime.Now;
                        if (remaining < TimeSpan.Zero) remaining = TimeSpan.Zero;
                        PauseDurationComboBox.Text = $"{(int)remaining.TotalHours:D2}h {remaining.Minutes:D2}m";
                    }
                    return;
                }
            }

            if (_isSwitching) return;

            DateTime nowUtc = DateTime.UtcNow;
            bool pendingReady = _pendingTargetMode.HasValue && (nowUtc - _pendingSinceUtc).TotalSeconds >= _pendingDelaySeconds;
            bool scanDue = _forceImmediateEval || pendingReady || (nowUtc - _lastScanUtc).TotalSeconds >= ProcessScanIntervalSeconds;

            if (!scanDue)
            {
                if (_pendingTargetMode.HasValue)
                {
                    UpdateStatusUI();
                }
                return;
            }

            _forceImmediateEval = false;
            _lastScanUtc = nowUtc;

            var runningProcesses = GetRunningProcessNames();
            bool gHelperRunning = GHelperStatus.IsGHelperRunning(runningProcesses);

            if (!gHelperRunning)
            {
                bool statusChanged = _isGHelperRunning;
                _isGHelperRunning = false;
                ClearPendingSwitch();
                _failedTargetMode = null;
                _failedCooldownUntilUtc = DateTime.MinValue;
                _warningMessage = "G-Helper is not running.";
                if (statusChanged)
                {
                    UpdateTrayIcon();
                }
                UpdateStatusUI();
                return;
            }

            bool gHelperJustStarted = !_isGHelperRunning;
            _isGHelperRunning = true;
            if (gHelperJustStarted)
            {
                GHelperStatus.InvalidateCache();
                ClearSwitchFailure();
                UpdateTrayIcon();
            }

            // Read actual G-Helper mode
            var modeInfo = GHelperStatus.GetCurrentModeInfo();
            bool iconNeedsRefresh = false;

            if (modeInfo.Mode.HasValue)
            {
                if (_isCustomModeActive || _currentMode != modeInfo.Mode.Value)
                {
                    _currentMode = modeInfo.Mode.Value;
                    _isCustomModeActive = false;
                    _currentCustomModeRaw = null;
                    iconNeedsRefresh = true;
                }
            }
            else if (modeInfo.IsCustomMode)
            {
                if (!_isCustomModeActive || _currentCustomModeRaw != modeInfo.RawModeValue)
                {
                    _isCustomModeActive = true;
                    _currentCustomModeRaw = modeInfo.RawModeValue;
                    iconNeedsRefresh = true;
                }
            }

            bool isOnBattery = IsRunningOnBattery();
            var eval = ProfileEvaluator.Evaluate(_profiles, runningProcesses, _config, isOnBattery);
            _activeMatchSummary = eval.ActiveMatchSummary;

            bool isFirstEval = _isFirstEvaluation;
            _isFirstEvaluation = false;

            bool wasMatched = _hadMatchedProfile;
            bool stateChanged =
                !_lastEvaluatedTargetMode.HasValue
                || _lastEvaluatedTargetMode.Value != eval.TargetMode
                || !string.Equals(_lastEvaluatedRuleKey, eval.RuleKey, StringComparison.OrdinalIgnoreCase)
                || _lastWasOnBattery != eval.IsOnBattery
                || _configJustChanged
                || gHelperJustStarted;

            _hadMatchedProfile = eval.HasMatchedProfile;
            _lastEvaluatedTargetMode = eval.TargetMode;
            _lastEvaluatedRuleKey = eval.RuleKey;
            _lastWasOnBattery = eval.IsOnBattery;
            bool bypassDelay = _bypassDelayOnce;
            _configJustChanged = false;
            _bypassDelayOnce = false;

            if (_failedTargetMode.HasValue && _failedTargetMode.Value != eval.TargetMode)
            {
                ClearSwitchFailure();
            }

            bool matchesActual = !_isCustomModeActive
                && _currentMode == eval.TargetMode
                && (!modeInfo.Mode.HasValue || modeInfo.Mode.Value == eval.TargetMode);

            if (matchesActual)
            {
                ClearPendingSwitch();
                ClearSwitchFailure();
                if (iconNeedsRefresh)
                {
                    UpdateTrayIcon();
                }
                UpdateStatusUI();
                return;
            }

            // Decide if we should switch under the configured sync behavior
            if (_config.SyncBehavior == SyncBehavior.OnStateChange)
            {
                if (isFirstEval && !eval.HasMatchedProfile)
                {
                    // On startup with no matched profile, respect current G-Helper mode
                    ClearPendingSwitch();
                    if (iconNeedsRefresh)
                    {
                        UpdateTrayIcon();
                    }
                    UpdateStatusUI();
                    return;
                }

                if (!stateChanged && !_pendingTargetMode.HasValue)
                {
                    // Manual user override detected while rule state has not changed
                    if (iconNeedsRefresh)
                    {
                        UpdateTrayIcon();
                    }
                    UpdateStatusUI();
                    return;
                }
            }

            // Respect switch failure cooldown to avoid infinite hotkey spam
            if (_failedTargetMode == eval.TargetMode && DateTime.UtcNow < _failedCooldownUntilUtc)
            {
                ClearPendingSwitch();
                if (iconNeedsRefresh)
                {
                    UpdateTrayIcon();
                }
                UpdateStatusUI();
                return;
            }

            if (bypassDelay)
            {
                ClearPendingSwitch();
                if (iconNeedsRefresh)
                {
                    UpdateTrayIcon();
                }
                await ApplyModeChangeAsync(eval.TargetMode, wasMatched && !eval.HasMatchedProfile);
                return;
            }

            if (_pendingTargetMode == eval.TargetMode)
            {
                double elapsed = (DateTime.UtcNow - _pendingSinceUtc).TotalSeconds;
                if (elapsed >= _pendingDelaySeconds)
                {
                    bool isAppExit = _pendingIsAppExit;
                    ClearPendingSwitch();
                    await ApplyModeChangeAsync(eval.TargetMode, isAppExit);
                }
                else
                {
                    if (iconNeedsRefresh)
                    {
                        UpdateTrayIcon();
                    }
                    UpdateStatusUI();
                }
                return;
            }

            int delaySeconds = ProfileEvaluator.GetDelaySeconds(_currentMode, eval.TargetMode, wasMatched, eval.HasMatchedProfile, _config);

            if (delaySeconds <= 0)
            {
                ClearPendingSwitch();
                if (iconNeedsRefresh)
                {
                    UpdateTrayIcon();
                }
                await ApplyModeChangeAsync(eval.TargetMode, wasMatched && !eval.HasMatchedProfile);
                return;
            }

            _pendingTargetMode = eval.TargetMode;
            _pendingSinceUtc = DateTime.UtcNow;
            _pendingDelaySeconds = delaySeconds;
            _pendingIsAppExit = wasMatched && !eval.HasMatchedProfile;
            if (iconNeedsRefresh)
            {
                UpdateTrayIcon();
            }
            UpdateStatusUI();
        }

        private async Task ApplyModeChangeAsync(TargetMode targetMode, bool isAppExit)
        {
            _isSwitching = true;
            try
            {
                if (isAppExit)
                {
                    // Allow exclusive fullscreen / DirectX resolution changes to settle
                    await Task.Delay(300);
                }

                GHelperModeInfo verifiedInfo = default;
                bool verifiedSuccess = false;
                const int maxAttempts = 3;

                for (int attempt = 1; attempt <= maxAttempts; attempt++)
                {
                    await GHelperHotkeys.SetModeAsync(targetMode);
                    await Task.Delay(700);

                    verifiedInfo = GHelperStatus.GetCurrentModeInfo();
                    if (!verifiedInfo.ConfigFound || (!verifiedInfo.IsCustomMode && verifiedInfo.Mode == targetMode))
                    {
                        verifiedSuccess = true;
                        break;
                    }
                }

                if (verifiedSuccess)
                {
                    _currentMode = verifiedInfo.Mode ?? targetMode;
                    _isCustomModeActive = false;
                    _currentCustomModeRaw = null;
                    ClearSwitchFailure();
                }
                else
                {
                    if (verifiedInfo.Mode.HasValue)
                    {
                        _currentMode = verifiedInfo.Mode.Value;
                        _isCustomModeActive = false;
                        _currentCustomModeRaw = null;
                    }
                    else if (verifiedInfo.IsCustomMode)
                    {
                        _isCustomModeActive = true;
                        _currentCustomModeRaw = verifiedInfo.RawModeValue;
                    }

                    _failedTargetMode = targetMode;
                    _failedCooldownUntilUtc = DateTime.UtcNow.AddSeconds(SwitchFailureCooldownSeconds);

                    bool elevationMismatch = GHelperStatus.IsLikelyElevationMismatch();
                    _warningMessage = elevationMismatch
                        ? "Switch blocked: G-Helper runs as Admin. Run this app as Admin."
                        : $"Failed to switch to {targetMode}. Check G-Helper hotkeys or Admin rights.";

                    if (_config.ShowFailureNotifications && !_hasShownFailureBalloon && _notifyIcon != null)
                    {
                        _notifyIcon.ShowBalloonTip(5000, "G-Helper Profile Agent", _warningMessage, ToolTipIcon.Warning);
                        _hasShownFailureBalloon = true;
                    }
                }

                UpdateTrayIcon();
                UpdateStatusUI();
            }
            finally
            {
                _isSwitching = false;
            }
        }

        private void TriggerImmediateReevaluation(bool bypassDelay = false)
        {
            _configJustChanged = true;
            _forceImmediateEval = true;
            if (bypassDelay)
            {
                _bypassDelayOnce = true;
                ClearPendingSwitch();
            }
            UpdateStatusUI();
        }

        private void DefaultModeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing) return;
            if (DefaultModeComboBox.SelectedItem is TargetMode mode)
            {
                _config.DefaultMode = mode;
                SaveConfig();
                TriggerImmediateReevaluation(bypassDelay: true);
            }
        }

        private void SaveConfig()
        {
            _config.Profiles = _profiles.ToList();
            ConfigManager.SaveConfig(_config);
        }

        private void AddCurrentApp_Click(object sender, RoutedEventArgs e)
        {
            var existingProcesses = _profiles
                .Select(p => ProcessNameHelper.Normalize(p.ProcessName))
                .Where(n => !string.IsNullOrEmpty(n))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var dialog = new ProcessSelectionDialog(existingProcesses)
            {
                Owner = this
            };

            if (dialog.ShowDialog() == true)
            {
                string selectedProcess = ProcessNameHelper.Normalize(dialog.SelectedProcess);
                if (!string.IsNullOrEmpty(selectedProcess)
                    && !_profiles.Any(p => p.ProcessName.Equals(selectedProcess, StringComparison.OrdinalIgnoreCase)))
                {
                    _profiles.Add(new AppProfile
                    {
                        ProcessName = selectedProcess,
                        Mode = dialog.SelectedMode,
                        IsEnabled = true
                    });
                    SaveConfig();
                    TriggerImmediateReevaluation();
                }
            }
        }

        private void Settings_Click(object sender, RoutedEventArgs e)
        {
            OpenSettingsDialog();
        }

        private void OpenSettingsDialog()
        {
            var dialog = new SettingsWindow(_config);
            if (IsVisible)
            {
                dialog.Owner = this;
            }
            else
            {
                dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }

            if (dialog.ShowDialog() == true)
            {
                bool behaviorChanged =
                    _config.SwitchInDelaySeconds != dialog.ResultConfig.SwitchInDelaySeconds
                    || _config.SwitchBackDelaySeconds != dialog.ResultConfig.SwitchBackDelaySeconds
                    || _config.SyncBehavior != dialog.ResultConfig.SyncBehavior
                    || _config.PriorityMode != dialog.ResultConfig.PriorityMode
                    || _config.EnablePowerAwareness != dialog.ResultConfig.EnablePowerAwareness
                    || _config.BatteryDefaultMode != dialog.ResultConfig.BatteryDefaultMode
                    || _config.PreventTurboOnBattery != dialog.ResultConfig.PreventTurboOnBattery;

                _config.CopySettingsFrom(dialog.ResultConfig);
                SaveConfig();

                if (behaviorChanged)
                {
                    ClearPendingSwitch();
                    TriggerImmediateReevaluation();
                }
                else
                {
                    UpdateStatusUI();
                }
            }
        }

        private void ProfileEnabled_Click(object sender, RoutedEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                SaveConfig();
                TriggerImmediateReevaluation();
            }), DispatcherPriority.Background);
        }

        private void MoveProfileUp_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as System.Windows.Controls.Button)?.DataContext is AppProfile profile)
            {
                int index = _profiles.IndexOf(profile);
                if (index > 0)
                {
                    _profiles.Move(index, index - 1);
                    SaveConfig();
                    TriggerImmediateReevaluation();
                }
            }
        }

        private void MoveProfileDown_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as System.Windows.Controls.Button)?.DataContext is AppProfile profile)
            {
                int index = _profiles.IndexOf(profile);
                if (index >= 0 && index < _profiles.Count - 1)
                {
                    _profiles.Move(index, index + 1);
                    SaveConfig();
                    TriggerImmediateReevaluation();
                }
            }
        }

        private void ProfilesGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            if (e.EditAction != DataGridEditAction.Commit)
            {
                return;
            }

            if (e.Row.Item is AppProfile editedProfile && e.EditingElement is System.Windows.Controls.TextBox textBox)
            {
                string normalized = ProcessNameHelper.Normalize(textBox.Text);
                if (string.IsNullOrEmpty(normalized))
                {
                    MessageBox.Show("Process name cannot be empty.", "Invalid Process Name", MessageBoxButton.OK, MessageBoxImage.Warning);
                    textBox.Text = editedProfile.ProcessName;
                    e.Cancel = true;
                    return;
                }

                bool duplicate = _profiles.Any(p => !ReferenceEquals(p, editedProfile)
                    && p.ProcessName.Equals(normalized, StringComparison.OrdinalIgnoreCase));
                if (duplicate)
                {
                    MessageBox.Show($"\"{normalized}\" already exists in the profile list.", "Duplicate Process", MessageBoxButton.OK, MessageBoxImage.Warning);
                    textBox.Text = editedProfile.ProcessName;
                    e.Cancel = true;
                    return;
                }

                if (!string.Equals(textBox.Text, normalized, StringComparison.Ordinal))
                {
                    textBox.Text = normalized;
                }
            }

            Dispatcher.BeginInvoke(new Action(() =>
            {
                SaveConfig();
                TriggerImmediateReevaluation();
            }), DispatcherPriority.Background);
        }

        private void RemoveProfile_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as System.Windows.Controls.Button)?.DataContext is AppProfile profile)
            {
                _profiles.Remove(profile);
                SaveConfig();
                TriggerImmediateReevaluation();
            }
        }

        private void RetrySwitch_Click(object sender, RoutedEventArgs e)
        {
            ClearSwitchFailure();
            TriggerImmediateReevaluation(bypassDelay: true);
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            ProfilesGrid.CommitEdit(DataGridEditingUnit.Row, true);
            SaveConfig();
            MessageBox.Show("Configuration saved.", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void Window_StateChanged(object sender, EventArgs e)
        {
            if (WindowState == WindowState.Minimized)
            {
                Hide();
            }
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            e.Cancel = true;
            Hide();
        }

        private static string GetExpectedAutostartCommand()
        {
            string? path = Environment.ProcessPath;
            if (string.IsNullOrEmpty(path))
            {
                using var currentProc = Process.GetCurrentProcess();
                path = currentProc.MainModule?.FileName;
            }
            return string.IsNullOrEmpty(path) ? string.Empty : $"\"{path}\" -hidden";
        }

        private void CheckStartWithWindows()
        {
            try
            {
                using RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", false);
                if (key != null)
                {
                    string? registeredValue = key.GetValue("GHelperAutoProfileSwitcher")?.ToString();
                    string expectedCommand = GetExpectedAutostartCommand();
                    StartWithWindowsCheckBox.IsChecked = !string.IsNullOrEmpty(registeredValue)
                        && !string.IsNullOrEmpty(expectedCommand)
                        && string.Equals(registeredValue, expectedCommand, StringComparison.OrdinalIgnoreCase);
                }
            }
            catch
            {
                StartWithWindowsCheckBox.IsChecked = false;
            }
        }

        private void StartWithWindowsCheckBox_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                using RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true);
                if (key != null)
                {
                    if (StartWithWindowsCheckBox.IsChecked == true)
                    {
                        string expectedCommand = GetExpectedAutostartCommand();
                        if (!string.IsNullOrEmpty(expectedCommand))
                        {
                            key.SetValue("GHelperAutoProfileSwitcher", expectedCommand);
                        }
                    }
                    else
                    {
                        key.DeleteValue("GHelperAutoProfileSwitcher", false);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to update startup setting: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                CheckStartWithWindows();
            }
        }

        private void PauseAgent(double hours)
        {
            _lastSelectedPauseIndex = PauseDurationComboBox.SelectedIndex;
            _isPaused = true;
            _pauseUntil = hours > 0 ? DateTime.Now.AddHours(hours) : null;
            ClearPendingSwitch();

            UpdatePauseUI();
            UpdateTrayIcon();
            UpdateStatusUI();
        }

        private void ResumeAgent()
        {
            _isPaused = false;
            _pauseUntil = null;

            UpdatePauseUI();
            UpdateTrayIcon();
            PauseDurationComboBox.SelectedIndex = _lastSelectedPauseIndex;
            TriggerImmediateReevaluation();
        }

        private void UpdatePauseUI()
        {
            if (_pauseMenuItem != null) _pauseMenuItem.Visible = !_isPaused;
            if (_resumeMenuItem != null) _resumeMenuItem.Visible = _isPaused;

            if (_isPaused)
            {
                PauseResumeButton.Content = "Resume";
                PauseDurationComboBox.IsEditable = true;
                PauseDurationComboBox.IsReadOnly = true;
                if (_pauseUntil.HasValue)
                {
                    var remaining = _pauseUntil.Value - DateTime.Now;
                    if (remaining < TimeSpan.Zero) remaining = TimeSpan.Zero;
                    PauseDurationComboBox.Text = $"{(int)remaining.TotalHours:D2}h {remaining.Minutes:D2}m";
                }
                else
                {
                    PauseDurationComboBox.Text = "Indefinite";
                }
            }
            else
            {
                PauseResumeButton.Content = "Pause";
                PauseDurationComboBox.IsEditable = false;
                PauseDurationComboBox.IsReadOnly = false;
            }
        }

        private void PauseResumeButton_Click(object sender, RoutedEventArgs e)
        {
            if (_isPaused)
            {
                ResumeAgent();
            }
            else
            {
                if (PauseDurationComboBox.SelectedItem is ComboBoxItem item &&
                    item.Tag != null && double.TryParse(item.Tag.ToString(), out double hours))
                {
                    PauseAgent(hours);
                }
                else
                {
                    PauseAgent(0);
                }
            }
        }
    }
}