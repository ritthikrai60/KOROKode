using System.Media;
using KoroQrScanner.Models;
using KoroQrScanner.Services;
using OpenCvSharp;
using OpenCvSharp.Extensions;

namespace KoroQrScanner.UI;

/// <summary>
/// Borderless, focus-preserving floating webcam scanner overlay.
/// Uses WS_EX_NOACTIVATE so the user's cursor stays in their target input field
/// (Excel, POS, Web Form) while scanning.
/// </summary>
public sealed class ScannerOverlayForm : Form
{
    private const int WsExNoActivate = 0x08000000;
    private const int WsExTopMost = 0x00000008;
    private const int WsExToolWindow = 0x00000080;

    private readonly CameraDeviceInfo _camera;
    private readonly AppConfig _config;
    private readonly QrDecoderService _decoder = new();
    private readonly PictureBox _previewBox;
    private readonly Label _statusLabel;
    private readonly Label _countdownLabel;
    private readonly Button _cancelButton;
    private readonly System.Windows.Forms.Timer _timeoutTimer;

    private CancellationTokenSource? _cts;
    private Task? _captureTask;
    private int _remainingSeconds;
    private Color _borderColor = Color.FromArgb(0, 120, 215);
    private bool _completed;

    public event EventHandler<ParsedCodeResult>? CodeScanned;
    public event EventHandler<string>? ScanFailed;

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WsExNoActivate | WsExTopMost | WsExToolWindow;
            return cp;
        }
    }

    public ScannerOverlayForm(CameraDeviceInfo camera, AppConfig config)
    {
        _camera = camera;
        _config = config;
        _remainingSeconds = Math.Max(3, config.ScanTimeoutSeconds);

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        ShowInTaskbar = false;
        BackColor = Color.FromArgb(24, 24, 28);
        Size = new System.Drawing.Size(360, 290);
        Padding = new Padding(3);
        DoubleBuffered = true;

        var workingArea = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 720);
        Location = new System.Drawing.Point(
            workingArea.Right - Width - 18,
            workingArea.Bottom - Height - 18);

        var headerPanel = new Panel
        {
            Dock = DockStyle.Top,
            Height = 32,
            BackColor = Color.FromArgb(32, 32, 38),
            Padding = new Padding(10, 0, 6, 0)
        };

        var titleLabel = new Label
        {
            Text = $"Scan QR ({camera.Name})",
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };

        _countdownLabel = new Label
        {
            Text = $"{_remainingSeconds}s",
            ForeColor = Color.FromArgb(180, 190, 200),
            Font = new Font("Segoe UI", 9F),
            Width = 34,
            Dock = DockStyle.Right,
            TextAlign = ContentAlignment.MiddleRight
        };

        _cancelButton = new Button
        {
            Text = "✕",
            ForeColor = Color.White,
            BackColor = Color.FromArgb(60, 60, 68),
            FlatStyle = FlatStyle.Flat,
            Width = 28,
            Dock = DockStyle.Right,
            TabStop = false
        };
        _cancelButton.FlatAppearance.BorderSize = 0;
        _cancelButton.Click += (_, _) => StopAndClose();

        headerPanel.Controls.Add(titleLabel);
        headerPanel.Controls.Add(_countdownLabel);
        headerPanel.Controls.Add(_cancelButton);

        _previewBox = new PictureBox
        {
            Dock = DockStyle.Fill,
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = Color.Black
        };
        _previewBox.Paint += PreviewBox_Paint;

        _statusLabel = new Label
        {
            Dock = DockStyle.Bottom,
            Height = 28,
            Text = "Opening camera...",
            ForeColor = Color.FromArgb(220, 225, 230),
            BackColor = Color.FromArgb(32, 32, 38),
            Font = new Font("Segoe UI", 8.5F),
            TextAlign = ContentAlignment.MiddleCenter
        };

        Controls.Add(_previewBox);
        Controls.Add(headerPanel);
        Controls.Add(_statusLabel);

        _timeoutTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        _timeoutTimer.Tick += (_, _) =>
        {
            _remainingSeconds--;
            _countdownLabel.Text = $"{Math.Max(0, _remainingSeconds)}s";
            if (_remainingSeconds <= 0)
            {
                StopAndClose();
            }
        };

        Shown += (_, _) => StartScanning();
        FormClosing += (_, _) => CleanupCapture();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(_borderColor, 3);
        e.Graphics.DrawRectangle(pen, 1, 1, Width - 3, Height - 3);
    }

    private void PreviewBox_Paint(object? sender, PaintEventArgs e)
    {
        // Draw centered QR target reticle
        int boxSize = Math.Min(_previewBox.Width, _previewBox.Height) * 62 / 100;
        if (boxSize <= 20) return;

        int x = (_previewBox.Width - boxSize) / 2;
        int y = (_previewBox.Height - boxSize) / 2;
        int corner = 18;

        using var pen = new Pen(_borderColor, 2.5f);
        // Top-left
        e.Graphics.DrawLine(pen, x, y, x + corner, y);
        e.Graphics.DrawLine(pen, x, y, x, y + corner);
        // Top-right
        e.Graphics.DrawLine(pen, x + boxSize - corner, y, x + boxSize, y);
        e.Graphics.DrawLine(pen, x + boxSize, y, x + boxSize, y + corner);
        // Bottom-left
        e.Graphics.DrawLine(pen, x, y + boxSize - corner, x, y + boxSize);
        e.Graphics.DrawLine(pen, x, y + boxSize, x + corner, y + boxSize);
        // Bottom-right
        e.Graphics.DrawLine(pen, x + boxSize - corner, y + boxSize, x + boxSize, y + boxSize);
        e.Graphics.DrawLine(pen, x + boxSize, y + boxSize - corner, x + boxSize, y + boxSize);
    }

    private void StartScanning()
    {
        _cts = new CancellationTokenSource();
        _timeoutTimer.Start();
        var token = _cts.Token;

        _captureTask = Task.Run(() => CaptureLoop(token), token);
    }

    private void CaptureLoop(CancellationToken token)
    {
        using VideoCapture? capture = CameraDiscoveryService.OpenCapture(_camera.Index);
        if (capture is null || !capture.IsOpened())
        {
            BeginInvoke(() =>
            {
                ScanFailed?.Invoke(this, $"Unable to open camera {_camera.Name}.");
                StopAndClose();
            });
            return;
        }

        BeginInvoke(() => _statusLabel.Text = "Point QR Code / Slip inside the frame");

        using var frame = new Mat();
        while (!token.IsCancellationRequested)
        {
            if (!capture.Read(frame) || frame.Empty())
            {
                Thread.Sleep(25);
                continue;
            }

            // Decode QR / Barcode
            DecodedBarcode? decoded = _decoder.DecodeFrame(frame);
            if (decoded is not null && !_completed)
            {
                _completed = true;
                ParsedCodeResult parsed = CodeParserService.Parse(decoded.Text, decoded.Format);

                BeginInvoke(() =>
                {
                    _borderColor = Color.FromArgb(40, 200, 95);
                    _statusLabel.Text = $"Decoded: {parsed.Summary}";
                    Invalidate();
                    _previewBox.Invalidate();
                    if (_config.PlaySoundOnSuccess)
                    {
                        SystemSounds.Asterisk.Play();
                    }
                });

                Thread.Sleep(180);
                BeginInvoke(() =>
                {
                    StopAndClose();
                    CodeScanned?.Invoke(this, parsed);
                });
                return;
            }

            // Update preview bitmap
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
                    var old = _previewBox.Image;
                    _previewBox.Image = bmp;
                    old?.Dispose();
                });
            }
            catch
            {
                bmp.Dispose();
            }

            Thread.Sleep(33);
        }
    }

    public void StopAndClose()
    {
        CleanupCapture();
        if (!IsDisposed)
        {
            Close();
        }
    }

    private void CleanupCapture()
    {
        _timeoutTimer.Stop();
        if (_cts is not null && !_cts.IsCancellationRequested)
        {
            _cts.Cancel();
        }
        var old = _previewBox.Image;
        _previewBox.Image = null;
        old?.Dispose();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            CleanupCapture();
            _timeoutTimer.Dispose();
            _cts?.Dispose();
        }
        base.Dispose(disposing);
    }
}
