using KoroQrScanner.Models;
using KoroQrScanner.Services;
using OpenCvSharp;
using OpenCvSharp.Extensions;

namespace KoroQrScanner.UI;

/// <summary>
/// Simple, clean 4-tab settings &amp; device management window.
/// Closing this window hides it back to the System Tray rather than exiting.
/// </summary>
public sealed class MainSettingsForm : Form
{
    private readonly TrayApplicationContext _trayContext;
    private readonly AppConfig _config;
    private readonly HistoryService _historyService;

    // Tab 1: Cameras
    private DataGridView _cameraGrid = null!;
    private PictureBox _testPreviewBox = null!;
    private Button _testPreviewBtn = null!;
    private Label _activeCameraLabel = null!;
    private CancellationTokenSource? _previewCts;

    // Tab 2: Hotkey
    private TextBox _hotkeyBox = null!;
    private Label _hotkeyStatusLabel = null!;
    private uint _pendingModifiers;
    private Keys _pendingKey;

    // Tab 3: Templates & Test Parser
    private ComboBox _outputModeCombo = null!;
    private ComboBox _templateTypeCombo = null!;
    private TextBox _templateTextBox = null!;
    private TextBox _testInputBox = null!;
    private TextBox _testOutputBox = null!;

    // Tab 4: History & General
    private DataGridView _historyGrid = null!;
    private NumericUpDown _timeoutNumeric = null!;
    private CheckBox _soundCheck = null!;
    private CheckBox _duplicateCheck = null!;
    private CheckBox _autoStartCheck = null!;

    public MainSettingsForm(
        TrayApplicationContext trayContext,
        AppConfig config,
        HistoryService historyService)
    {
        _trayContext = trayContext;
        _config = config;
        _historyService = historyService;

        Text = "KoroQrScanner — Settings & Devices";
        Size = new System.Drawing.Size(780, 560);
        MinimumSize = new System.Drawing.Size(700, 500);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9.5F);

        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.Add(BuildCameraTab());
        tabs.TabPages.Add(BuildHotkeyTab());
        tabs.TabPages.Add(BuildTemplateTab());
        tabs.TabPages.Add(BuildHistoryAndGeneralTab());

        var bottomBar = new Panel { Dock = DockStyle.Bottom, Height = 44, Padding = new Padding(10, 6, 10, 6) };
        var scanNowBtn = new Button
        {
            Text = "Scan Now",
            Width = 110,
            Dock = DockStyle.Left,
            BackColor = Color.FromArgb(0, 120, 215),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat
        };
        scanNowBtn.Click += (_, _) => _trayContext.TriggerScan();

        var hideToTrayBtn = new Button
        {
            Text = "Hide to System Tray",
            Width = 150,
            Dock = DockStyle.Right
        };
        hideToTrayBtn.Click += (_, _) => Hide();

        bottomBar.Controls.Add(scanNowBtn);
        bottomBar.Controls.Add(hideToTrayBtn);

        Controls.Add(tabs);
        Controls.Add(bottomBar);

        FormClosing += MainSettingsForm_FormClosing;
        Load += (_, _) =>
        {
            LoadCamerasToGrid();
            RefreshHistoryGrid();
        };
    }

    private void MainSettingsForm_FormClosing(object? sender, FormClosingEventArgs e)
    {
        StopPreview();
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
        }
    }

    private TabPage BuildCameraTab()
    {
        var page = new TabPage("Webcam");
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            Padding = new Padding(10)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _activeCameraLabel = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            Text = "Loading cameras..."
        };

        var btnPanel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        var refreshBtn = new Button { Text = "Refresh Devices", AutoSize = true };
        refreshBtn.Click += (_, _) => LoadCamerasToGrid();

        var autoSelectBtn = new Button { Text = "Auto-Select Primary", AutoSize = true };
        autoSelectBtn.Click += (_, _) =>
        {
            _config.PreferredCameraDevicePath = null;
            _trayContext.SaveConfig(_config);
            LoadCamerasToGrid();
        };

        btnPanel.Controls.Add(refreshBtn);
        btnPanel.Controls.Add(autoSelectBtn);

        _cameraGrid = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            RowHeadersVisible = false
        };
        _cameraGrid.Columns.Add("Index", "Index");
        _cameraGrid.Columns.Add("Name", "Device Name");
        _cameraGrid.Columns.Add("Type", "Type");
        _cameraGrid.Columns.Add("Status", "Status");
        _cameraGrid.Columns.Add("Path", "Device Path");
        _cameraGrid.Columns["Index"]!.FillWeight = 12;
        _cameraGrid.Columns["Name"]!.FillWeight = 32;
        _cameraGrid.Columns["Type"]!.FillWeight = 20;
        _cameraGrid.Columns["Status"]!.FillWeight = 16;
        _cameraGrid.Columns["Path"]!.FillWeight = 20;

        _cameraGrid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && _cameraGrid.Rows[e.RowIndex].Tag is CameraDeviceInfo cam)
            {
                _config.PreferredCameraDevicePath = cam.DevicePath;
                _trayContext.SaveConfig(_config);
                LoadCamerasToGrid();
            }
        };

        var previewGroup = new GroupBox { Text = "Camera Preview", Dock = DockStyle.Fill, Padding = new Padding(8) };
        _testPreviewBox = new PictureBox
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Black,
            SizeMode = PictureBoxSizeMode.Zoom
        };
        _testPreviewBtn = new Button
        {
            Text = "Start Camera Preview",
            Dock = DockStyle.Bottom,
            Height = 32
        };
        _testPreviewBtn.Click += (_, _) => TogglePreview();

        var selectCamBtn = new Button
        {
            Text = "Use Selected Camera",
            Dock = DockStyle.Bottom,
            Height = 32
        };
        selectCamBtn.Click += (_, _) =>
        {
            if (_cameraGrid.SelectedRows.Count > 0 && _cameraGrid.SelectedRows[0].Tag is CameraDeviceInfo cam)
            {
                _config.PreferredCameraDevicePath = cam.DevicePath;
                _trayContext.SaveConfig(_config);
                LoadCamerasToGrid();
            }
        };

        previewGroup.Controls.Add(_testPreviewBox);
        previewGroup.Controls.Add(selectCamBtn);
        previewGroup.Controls.Add(_testPreviewBtn);

        root.Controls.Add(_activeCameraLabel, 0, 0);
        root.Controls.Add(btnPanel, 1, 0);
        root.Controls.Add(_cameraGrid, 0, 1);
        root.Controls.Add(previewGroup, 1, 1);
        page.Controls.Add(root);
        return page;
    }

    private TabPage BuildHotkeyTab()
    {
        var page = new TabPage("Hotkey");
        var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(20) };

        var infoLabel = new Label
        {
            Text = "Click the box below and press any key to set as the global scan hotkey.\n" +
                   "Supports single keys (e.g., F9, F8, Pause) and key combinations (e.g., Ctrl + Shift + Q, Alt + S).",
            AutoSize = true,
            Location = new System.Drawing.Point(20, 20)
        };

        _pendingModifiers = _config.HotkeyModifiers;
        _pendingKey = (Keys)_config.HotkeyKey;

        _hotkeyBox = new TextBox
        {
            Location = new System.Drawing.Point(20, 75),
            Width = 340,
            ReadOnly = true,
            Font = new Font("Segoe UI", 12F, FontStyle.Bold),
            Text = GlobalHotkeyService.FormatHotkey(_pendingModifiers, _pendingKey),
            BackColor = Color.White
        };
        _hotkeyBox.PreviewKeyDown += (_, e) => e.IsInputKey = true;
        _hotkeyBox.KeyDown += HotkeyBox_KeyDown;

        var applyBtn = new Button
        {
            Text = "Save Hotkey",
            Location = new System.Drawing.Point(375, 74),
            Width = 120,
            Height = 32
        };
        applyBtn.Click += (_, _) =>
        {
            if (_trayContext.UpdateHotkey(_pendingModifiers, _pendingKey, out string err))
            {
                _hotkeyStatusLabel.ForeColor = Color.DarkGreen;
                _hotkeyStatusLabel.Text = $"Hotkey saved: {GlobalHotkeyService.FormatHotkey(_pendingModifiers, _pendingKey)}";
            }
            else
            {
                _hotkeyStatusLabel.ForeColor = Color.Firebrick;
                _hotkeyStatusLabel.Text = err;
            }
        };

        var resetBtn = new Button
        {
            Text = "Reset to Default (F9)",
            Location = new System.Drawing.Point(505, 74),
            Width = 150,
            Height = 32
        };
        resetBtn.Click += (_, _) =>
        {
            _pendingModifiers = 0;
            _pendingKey = Keys.F9;
            _hotkeyBox.Text = GlobalHotkeyService.FormatHotkey(_pendingModifiers, _pendingKey);
            if (_trayContext.UpdateHotkey(_pendingModifiers, _pendingKey, out string err))
            {
                _hotkeyStatusLabel.ForeColor = Color.DarkGreen;
                _hotkeyStatusLabel.Text = "Reset hotkey to F9.";
            }
            else
            {
                _hotkeyStatusLabel.ForeColor = Color.Firebrick;
                _hotkeyStatusLabel.Text = err;
            }
        };

        _hotkeyStatusLabel = new Label
        {
            Location = new System.Drawing.Point(20, 122),
            AutoSize = true,
            ForeColor = Color.DimGray,
            Text = $"Current Hotkey: {GlobalHotkeyService.FormatHotkey(_config.HotkeyModifiers, (Keys)_config.HotkeyKey)}"
        };

        panel.Controls.Add(infoLabel);
        panel.Controls.Add(_hotkeyBox);
        panel.Controls.Add(applyBtn);
        panel.Controls.Add(resetBtn);
        panel.Controls.Add(_hotkeyStatusLabel);
        page.Controls.Add(panel);
        return page;
    }

    private void HotkeyBox_KeyDown(object? sender, KeyEventArgs e)
    {
        e.SuppressKeyPress = true;
        e.Handled = true;

        if (GlobalHotkeyService.IsModifierOnlyKey(e.KeyCode))
        {
            return;
        }

        uint mods = GlobalHotkeyService.ModNone;
        if (e.Control) mods |= GlobalHotkeyService.ModControl;
        if (e.Alt) mods |= GlobalHotkeyService.ModAlt;
        if (e.Shift) mods |= GlobalHotkeyService.ModShift;

        _pendingModifiers = mods;
        _pendingKey = e.KeyCode;
        _hotkeyBox.Text = GlobalHotkeyService.FormatHotkey(mods, e.KeyCode);
    }

    private TabPage BuildTemplateTab()
    {
        var page = new TabPage("Parse & Field Output");
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            RowCount = 5,
            ColumnCount = 1,
            Padding = new Padding(12)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 70));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // Row 0: Output Mode
        var modeRow = new FlowLayoutPanel { Dock = DockStyle.Fill };
        modeRow.Controls.Add(new Label { Text = "Field Output Mode:", AutoSize = true, Margin = new Padding(0, 6, 8, 0) });
        _outputModeCombo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
        _outputModeCombo.Items.AddRange([
            "Auto-Type at Cursor (Unicode SendInput)",
            "Paste via Clipboard (Ctrl+V)",
            "Copy to Clipboard Only"
        ]);
        _outputModeCombo.SelectedIndex = (int)_config.OutputMode;
        modeRow.Controls.Add(_outputModeCombo);

        // Row 1: Format Selector
        var formatRow = new FlowLayoutPanel { Dock = DockStyle.Fill };
        formatRow.Controls.Add(new Label { Text = "Code Format:", AutoSize = true, Margin = new Padding(0, 6, 8, 0) });
        _templateTypeCombo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
        _templateTypeCombo.Items.AddRange(["ThaiBankSlip", "PromptPayQR", "ThaiBillPayment", "Generic"]);
        _templateTypeCombo.SelectedIndex = 0;
        _templateTypeCombo.SelectedIndexChanged += (_, _) =>
        {
            string type = _templateTypeCombo.SelectedItem?.ToString() ?? "Generic";
            _templateTextBox.Text = _config.GetTemplateOrDefault(type);
            UpdateTestParserOutput();
        };

        var saveTemplateBtn = new Button { Text = "Save Template", Width = 130 };
        saveTemplateBtn.Click += (_, _) =>
        {
            string type = _templateTypeCombo.SelectedItem?.ToString() ?? "Generic";
            _config.OutputMode = (OutputMode)_outputModeCombo.SelectedIndex;
            _config.Templates[type] = _templateTextBox.Text;
            _trayContext.SaveConfig(_config);
            MessageBox.Show("Template settings saved.", "KoroQrScanner", MessageBoxButtons.OK, MessageBoxIcon.Information);
        };

        formatRow.Controls.Add(_templateTypeCombo);
        formatRow.Controls.Add(saveTemplateBtn);

        // Row 2: Template TextBox + Tag Buttons
        var tplPanel = new Panel { Dock = DockStyle.Fill };
        _templateTextBox = new TextBox
        {
            Dock = DockStyle.Top,
            Text = _config.GetTemplateOrDefault("ThaiBankSlip")
        };
        _templateTextBox.TextChanged += (_, _) => UpdateTestParserOutput();

        var tagBar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 32 };
        string[] tags = ["{bank_name}", "{bank_short}", "{bank_code}", "{trans_ref}", "{promptpay_id}", "{amount}", "{ref1}", "{ref2}", "{raw}", "{TAB}", "{ENTER}"];
        foreach (string tag in tags)
        {
            var b = new Button { Text = tag, AutoSize = true, Height = 24, Padding = new Padding(2, 0, 2, 0) };
            b.Click += (_, _) =>
            {
                _templateTextBox.SelectedText = tag;
                _templateTextBox.Focus();
            };
            tagBar.Controls.Add(b);
        }
        tplPanel.Controls.Add(_templateTextBox);
        tplPanel.Controls.Add(tagBar);

        // Row 3: Test Parser header
        var testHeader = new Label
        {
            Text = "Test Parser (paste sample QR/Barcode payload to preview parsed fields & output):",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.BottomLeft,
            Font = new Font("Segoe UI", 9F, FontStyle.Bold)
        };

        // Row 4: Test Input / Output split
        var testSplit = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        testSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        testSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        _testInputBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            Text = "0041000600000101030040220202612151234567890AB5102TH9104ABCD"
        };
        _testInputBox.TextChanged += (_, _) => UpdateTestParserOutput();

        _testOutputBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BackColor = Color.FromArgb(245, 247, 250)
        };

        testSplit.Controls.Add(_testInputBox, 0, 0);
        testSplit.Controls.Add(_testOutputBox, 1, 0);

        layout.Controls.Add(modeRow, 0, 0);
        layout.Controls.Add(formatRow, 0, 1);
        layout.Controls.Add(tplPanel, 0, 2);
        layout.Controls.Add(testHeader, 0, 3);
        layout.Controls.Add(testSplit, 0, 4);
        page.Controls.Add(layout);

        UpdateTestParserOutput();
        return page;
    }

    private void UpdateTestParserOutput()
    {
        if (_testInputBox is null || _testOutputBox is null) return;

        var parsed = CodeParserService.Parse(_testInputBox.Text, "QR_CODE");
        string preview = CodeParserService.FormatTemplatePreviewText(_templateTextBox.Text, parsed);

        var lines = new List<string>
        {
            $"Detected Type: {parsed.CodeType}",
            $"Summary: {parsed.Summary}",
            $"Field Output Preview: {preview}",
            "--- Fields ---"
        };
        foreach (var kv in parsed.Fields)
        {
            lines.Add($"{kv.Key} = {kv.Value}");
        }
        _testOutputBox.Text = string.Join(Environment.NewLine, lines);
    }

    private TabPage BuildHistoryAndGeneralTab()
    {
        var page = new TabPage("History & General");
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            RowCount = 2,
            ColumnCount = 1,
            Padding = new Padding(10)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 115));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var generalGroup = new GroupBox { Text = "General Settings", Dock = DockStyle.Fill, Padding = new Padding(8) };
        var genFlow = new FlowLayoutPanel { Dock = DockStyle.Fill };

        genFlow.Controls.Add(new Label { Text = "Auto-close camera timeout (sec):", AutoSize = true, Margin = new Padding(0, 6, 4, 0) });
        _timeoutNumeric = new NumericUpDown { Minimum = 3, Maximum = 120, Value = Math.Clamp(_config.ScanTimeoutSeconds, 3, 120), Width = 60 };
        _soundCheck = new CheckBox { Text = "Play sound on scan success", Checked = _config.PlaySoundOnSuccess, AutoSize = true, Margin = new Padding(12, 4, 8, 0) };
        _duplicateCheck = new CheckBox { Text = "Warn on duplicate scan", Checked = _config.WarnOnDuplicateScan, AutoSize = true, Margin = new Padding(8, 4, 8, 0) };
        _autoStartCheck = new CheckBox { Text = "Start with Windows", Checked = _config.AutoStartWithWindows, AutoSize = true, Margin = new Padding(8, 4, 8, 0) };

        var saveGenBtn = new Button { Text = "Save General Settings", Width = 150, Margin = new Padding(12, 2, 0, 0) };
        saveGenBtn.Click += (_, _) =>
        {
            _config.ScanTimeoutSeconds = (int)_timeoutNumeric.Value;
            _config.PlaySoundOnSuccess = _soundCheck.Checked;
            _config.WarnOnDuplicateScan = _duplicateCheck.Checked;
            _config.AutoStartWithWindows = _autoStartCheck.Checked;
            _trayContext.SaveConfig(_config);
            MessageBox.Show("General settings saved.", "KoroQrScanner", MessageBoxButtons.OK, MessageBoxIcon.Information);
        };

        genFlow.Controls.Add(_timeoutNumeric);
        genFlow.Controls.Add(_soundCheck);
        genFlow.Controls.Add(_duplicateCheck);
        genFlow.Controls.Add(_autoStartCheck);
        genFlow.Controls.Add(saveGenBtn);
        generalGroup.Controls.Add(genFlow);

        var historyGroup = new GroupBox { Text = "Recent Scans", Dock = DockStyle.Fill, Padding = new Padding(8) };
        _historyGrid = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            RowHeadersVisible = false
        };
        _historyGrid.Columns.Add("Time", "Time");
        _historyGrid.Columns.Add("Type", "Type");
        _historyGrid.Columns.Add("Summary", "Summary");
        _historyGrid.Columns.Add("Raw", "Raw Data");
        _historyGrid.Columns["Time"]!.FillWeight = 18;
        _historyGrid.Columns["Type"]!.FillWeight = 16;
        _historyGrid.Columns["Summary"]!.FillWeight = 36;
        _historyGrid.Columns["Raw"]!.FillWeight = 30;

        var histBtns = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 34, FlowDirection = FlowDirection.RightToLeft };
        var clearHistBtn = new Button { Text = "Clear History", AutoSize = true };
        clearHistBtn.Click += (_, _) =>
        {
            _historyService.Clear();
            RefreshHistoryGrid();
        };
        var copyHistBtn = new Button { Text = "Copy Raw Data", AutoSize = true };
        copyHistBtn.Click += (_, _) =>
        {
            if (_historyGrid.SelectedRows.Count > 0)
            {
                string? raw = _historyGrid.SelectedRows[0].Cells["Raw"].Value?.ToString();
                if (!string.IsNullOrEmpty(raw))
                {
                    Clipboard.SetText(raw);
                }
            }
        };
        histBtns.Controls.Add(clearHistBtn);
        histBtns.Controls.Add(copyHistBtn);

        historyGroup.Controls.Add(_historyGrid);
        historyGroup.Controls.Add(histBtns);

        layout.Controls.Add(generalGroup, 0, 0);
        layout.Controls.Add(historyGroup, 0, 1);
        page.Controls.Add(layout);
        return page;
    }

    public void RefreshHistoryGrid()
    {
        if (_historyGrid is null || _historyGrid.IsDisposed) return;
        if (InvokeRequired)
        {
            BeginInvoke(RefreshHistoryGrid);
            return;
        }

        _historyGrid.Rows.Clear();
        foreach (var entry in _historyService.Entries)
        {
            _historyGrid.Rows.Add(
                entry.ScannedAt.ToString("yyyy-MM-dd HH:mm:ss"),
                entry.CodeType,
                entry.Summary,
                entry.RawText);
        }
    }

    private void LoadCamerasToGrid()
    {
        _trayContext.RefreshCameras();
        var cameras = CameraDiscoveryService.EnumerateCameras();
        var active = CameraDiscoveryService.SelectPrimaryCamera(cameras, _config.PreferredCameraDevicePath);

        _cameraGrid.Rows.Clear();
        foreach (var cam in cameras)
        {
            bool isActive = active is not null &&
                            string.Equals(active.DevicePath, cam.DevicePath, StringComparison.OrdinalIgnoreCase);
            int rowIdx = _cameraGrid.Rows.Add(
                cam.Index,
                cam.Name,
                cam.DeviceType,
                isActive ? "Active (Primary)" : "Ready",
                cam.DevicePath);
            _cameraGrid.Rows[rowIdx].Tag = cam;
            if (isActive)
            {
                _cameraGrid.Rows[rowIdx].Selected = true;
            }
        }

        _activeCameraLabel.Text = active is not null
            ? $"Active Camera: [{active.Index}] {active.Name} ({active.DeviceType})"
            : "No webcam detected";
    }

    private void TogglePreview()
    {
        if (_previewCts is not null)
        {
            StopPreview();
            return;
        }

        if (_cameraGrid.SelectedRows.Count == 0 || _cameraGrid.SelectedRows[0].Tag is not CameraDeviceInfo cam)
        {
            MessageBox.Show("Please select a camera from the table first.", "KoroQrScanner", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        _previewCts = new CancellationTokenSource();
        var token = _previewCts.Token;
        _testPreviewBtn.Text = "Stop Camera Preview";

        Task.Run(() =>
        {
            using VideoCapture? cap = CameraDiscoveryService.OpenCapture(cam.Index);
            if (cap is null || !cap.IsOpened())
            {
                BeginInvoke(() =>
                {
                    StopPreview();
                    MessageBox.Show($"Unable to open camera {cam.Name}.", "KoroQrScanner", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                });
                return;
            }

            using var frame = new Mat();
            while (!token.IsCancellationRequested)
            {
                if (!cap.Read(frame) || frame.Empty())
                {
                    Thread.Sleep(30);
                    continue;
                }

                Bitmap bmp = BitmapConverter.ToBitmap(frame);
                try
                {
                    BeginInvoke(() =>
                    {
                        if (IsDisposed || token.IsCancellationRequested)
                        {
                            bmp.Dispose();
                            return;
                        }
                        var old = _testPreviewBox.Image;
                        _testPreviewBox.Image = bmp;
                        old?.Dispose();
                    });
                }
                catch
                {
                    bmp.Dispose();
                }

                Thread.Sleep(33);
            }
        }, token);
    }

    private void StopPreview()
    {
        if (_previewCts is not null && !_previewCts.IsCancellationRequested)
        {
            _previewCts.Cancel();
        }
        _previewCts?.Dispose();
        _previewCts = null;

        if (_testPreviewBtn is not null && !_testPreviewBtn.IsDisposed)
        {
            _testPreviewBtn.Text = "Start Camera Preview";
        }
        var old = _testPreviewBox?.Image;
        if (_testPreviewBox is not null)
        {
            _testPreviewBox.Image = null;
        }
        old?.Dispose();
    }
}
