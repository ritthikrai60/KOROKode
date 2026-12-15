using System.Drawing.Drawing2D;
using KoroQrScanner.Models;
using KoroQrScanner.Services;

namespace KoroQrScanner.UI;

/// <summary>
/// Manages the Windows System Tray icon, context menu, global hotkey registration,
/// camera selection, and focus-preserving QR scanning workflow.
/// </summary>
public sealed class TrayApplicationContext : ApplicationContext
{
    private readonly NotifyIcon _notifyIcon;
    private readonly Icon _trayIcon;
    private readonly GlobalHotkeyService _hotkeyService;
    private readonly HistoryService _historyService;
    private AppConfig _config;
    private IReadOnlyList<CameraDeviceInfo> _cameras = [];
    private CameraDeviceInfo? _activeCamera;
    private MainSettingsForm? _settingsForm;
    private ScannerOverlayForm? _activeOverlay;

    private ToolStripMenuItem _scanMenuItem = null!;
    private ToolStripMenuItem _cameraSubMenu = null!;
    private ToolStripMenuItem _pauseHotkeyMenuItem = null!;

    public TrayApplicationContext()
    {
        _config = ConfigService.Load();
        _historyService = new HistoryService();
        _hotkeyService = new GlobalHotkeyService();
        _hotkeyService.HotkeyPressed += (_, _) => TriggerScan();

        _trayIcon = CreateQrTrayIcon();
        _notifyIcon = new NotifyIcon
        {
            Icon = _trayIcon,
            Visible = true,
            Text = "KoroQrScanner — Ready",
            ContextMenuStrip = BuildContextMenu()
        };
        _notifyIcon.DoubleClick += (_, _) => ShowSettingsForm();

        RefreshCameras();
        RegisterConfiguredHotkey(showBalloonOnError: true);
        UpdateTrayTooltip();

        _notifyIcon.ShowBalloonTip(
            2500,
            "KoroQrScanner Ready",
            $"Press {GlobalHotkeyService.FormatHotkey(_config.HotkeyModifiers, (Keys)_config.HotkeyKey)} to scan QR\nPrimary Camera: {_activeCamera?.Name ?? "No camera found"}",
            ToolTipIcon.Info);
    }

    private ContextMenuStrip BuildContextMenu()
    {
        var menu = new ContextMenuStrip();

        _scanMenuItem = new ToolStripMenuItem("Scan QR / Barcode Now", null, (_, _) => TriggerScan())
        {
            Font = new Font("Segoe UI", 9F, FontStyle.Bold)
        };

        var settingsItem = new ToolStripMenuItem("Settings & Devices", null, (_, _) => ShowSettingsForm());
        _cameraSubMenu = new ToolStripMenuItem("Switch Webcam");
        _pauseHotkeyMenuItem = new ToolStripMenuItem("Pause Hotkey", null, (_, _) => TogglePauseHotkey())
        {
            CheckOnClick = true
        };
        var exitItem = new ToolStripMenuItem("Exit", null, (_, _) => ExitApplication());

        menu.Items.Add(_scanMenuItem);
        menu.Items.Add(settingsItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_cameraSubMenu);
        menu.Items.Add(_pauseHotkeyMenuItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exitItem);

        menu.Opening += (_, _) => RebuildCameraSubMenu();
        return menu;
    }

    private void RebuildCameraSubMenu()
    {
        RefreshCameras();
        _cameraSubMenu.DropDownItems.Clear();

        var autoItem = new ToolStripMenuItem("Auto-Select Primary Camera (Recommended)")
        {
            Checked = string.IsNullOrWhiteSpace(_config.PreferredCameraDevicePath)
        };
        autoItem.Click += (_, _) =>
        {
            _config.PreferredCameraDevicePath = null;
            ConfigService.Save(_config);
            RefreshCameras();
            UpdateTrayTooltip();
        };
        _cameraSubMenu.DropDownItems.Add(autoItem);
        _cameraSubMenu.DropDownItems.Add(new ToolStripSeparator());

        if (_cameras.Count == 0)
        {
            _cameraSubMenu.DropDownItems.Add(new ToolStripMenuItem("(No webcam detected)") { Enabled = false });
            return;
        }

        foreach (var cam in _cameras)
        {
            var item = new ToolStripMenuItem(cam.DisplayLabel)
            {
                Checked = _activeCamera is not null &&
                          string.Equals(_activeCamera.DevicePath, cam.DevicePath, StringComparison.OrdinalIgnoreCase)
            };
            item.Click += (_, _) =>
            {
                _config.PreferredCameraDevicePath = cam.DevicePath;
                ConfigService.Save(_config);
                RefreshCameras();
                UpdateTrayTooltip();
            };
            _cameraSubMenu.DropDownItems.Add(item);
        }
    }

    public void RefreshCameras()
    {
        _cameras = CameraDiscoveryService.EnumerateCameras();
        _activeCamera = CameraDiscoveryService.SelectPrimaryCamera(_cameras, _config.PreferredCameraDevicePath);
    }

    public bool UpdateHotkey(uint modifiers, Keys key, out string error)
    {
        bool ok = _hotkeyService.Register(modifiers, key, out error);
        if (ok)
        {
            _config.HotkeyModifiers = modifiers;
            _config.HotkeyKey = (int)key;
            ConfigService.Save(_config);
            UpdateTrayTooltip();
        }
        return ok;
    }

    private void RegisterConfiguredHotkey(bool showBalloonOnError)
    {
        if (!_hotkeyService.Register(_config.HotkeyModifiers, (Keys)_config.HotkeyKey, out string err) && showBalloonOnError)
        {
            _notifyIcon.ShowBalloonTip(3500, "Hotkey Registration Failed", err, ToolTipIcon.Warning);
        }
    }

    private void TogglePauseHotkey()
    {
        _hotkeyService.IsPaused = _pauseHotkeyMenuItem.Checked;
        UpdateTrayTooltip();
    }

    public void UpdateTrayTooltip()
    {
        string hotkeyText = GlobalHotkeyService.FormatHotkey(_config.HotkeyModifiers, (Keys)_config.HotkeyKey);
        _scanMenuItem.Text = $"Scan QR / Barcode Now ({hotkeyText})";

        string status = _hotkeyService.IsPaused ? " [Paused]" : string.Empty;
        string camName = _activeCamera?.Name ?? "No camera found";
        string full = $"KoroQrScanner{status}\nHotkey: {hotkeyText}\nCamera: {camName}";
        _notifyIcon.Text = full.Length > 63 ? full[..63] : full;
    }

    public void TriggerScan()
    {
        if (_activeOverlay is not null && !_activeOverlay.IsDisposed)
        {
            _activeOverlay.StopAndClose();
            _activeOverlay = null;
            return;
        }

        RefreshCameras();
        if (_activeCamera is null)
        {
            _notifyIcon.ShowBalloonTip(3000, "No Webcam Detected", "Please connect a webcam and try again.", ToolTipIcon.Warning);
            return;
        }

        _activeOverlay = new ScannerOverlayForm(_activeCamera, _config);
        _activeOverlay.CodeScanned += OnCodeScanned;
        _activeOverlay.ScanFailed += (_, msg) =>
            _notifyIcon.ShowBalloonTip(3000, "Unable to Open Camera", msg, ToolTipIcon.Error);
        _activeOverlay.FormClosed += (_, _) => _activeOverlay = null;
        _activeOverlay.Show();
    }

    private void OnCodeScanned(object? sender, ParsedCodeResult result)
    {
        bool isDuplicate = _config.WarnOnDuplicateScan &&
                           _historyService.IsDuplicateRecent(result, _config.DuplicateWindowMinutes);

        _historyService.Add(result);
        _settingsForm?.RefreshHistoryGrid();

        if (isDuplicate)
        {
            _notifyIcon.ShowBalloonTip(
                4000,
                "Duplicate Scan Detected!",
                $"This code was already scanned within the last {_config.DuplicateWindowMinutes} minutes:\n{result.Summary}",
                ToolTipIcon.Warning);
        }
        else
        {
            _notifyIcon.ShowBalloonTip(2000, "QR Scan Complete", result.Summary, ToolTipIcon.Info);
        }

        string template = _config.GetTemplateOrDefault(result.CodeType);
        var steps = CodeParserService.FormatTemplate(template, result);

        // Give Windows a brief moment to ensure focus remains on the target field before typing
        Task.Run(() =>
        {
            Thread.Sleep(80);
            AutoTypeService.Execute(steps, _config.OutputMode);
        });
    }

    public void ShowSettingsForm()
    {
        if (_settingsForm is null || _settingsForm.IsDisposed)
        {
            _settingsForm = new MainSettingsForm(this, _config, _historyService);
        }

        if (!_settingsForm.Visible)
        {
            _settingsForm.Show();
        }
        if (_settingsForm.WindowState == FormWindowState.Minimized)
        {
            _settingsForm.WindowState = FormWindowState.Normal;
        }
        _settingsForm.Activate();
    }

    public void SaveConfig(AppConfig updated)
    {
        _config = updated;
        ConfigService.Save(_config);
        RefreshCameras();
        UpdateTrayTooltip();
    }

    private void ExitApplication()
    {
        _activeOverlay?.StopAndClose();
        _hotkeyService.Dispose();
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _trayIcon.Dispose();
        ExitThread();
    }

    private static Icon CreateQrTrayIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.FromArgb(18, 110, 210));

            using var whiteBrush = new SolidBrush(Color.White);
            // Draw stylized QR finder squares
            g.FillRectangle(whiteBrush, 4, 4, 10, 10);
            g.FillRectangle(whiteBrush, 18, 4, 10, 10);
            g.FillRectangle(whiteBrush, 4, 18, 10, 10);

            using var blueBrush = new SolidBrush(Color.FromArgb(18, 110, 210));
            g.FillRectangle(blueBrush, 6, 6, 6, 6);
            g.FillRectangle(blueBrush, 20, 6, 6, 6);
            g.FillRectangle(blueBrush, 6, 20, 6, 6);

            g.FillRectangle(whiteBrush, 8, 8, 2, 2);
            g.FillRectangle(whiteBrush, 22, 8, 2, 2);
            g.FillRectangle(whiteBrush, 8, 22, 2, 2);

            g.FillRectangle(whiteBrush, 18, 18, 4, 4);
            g.FillRectangle(whiteBrush, 24, 18, 4, 4);
            g.FillRectangle(whiteBrush, 18, 24, 4, 4);
            g.FillRectangle(whiteBrush, 24, 24, 4, 4);
        }

        IntPtr hIcon = bmp.GetHicon();
        return Icon.FromHandle(hIcon);
    }
}
