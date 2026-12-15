namespace KoroQrScanner.Models;

public enum OutputMode
{
    AutoTypeUnicode = 0,
    ClipboardPaste = 1,
    CopyOnly = 2
}

/// <summary>
/// Persistent application settings stored in %LocalAppData%\KoroQrScanner\config.json.
/// </summary>
public sealed class AppConfig
{
    public string? PreferredCameraDevicePath { get; set; }

    /// <summary>
    /// Win32 RegisterHotKey modifier flags: 0=None, 1=Alt, 2=Ctrl, 4=Shift, 8=Win.
    /// </summary>
    public uint HotkeyModifiers { get; set; } = 0;

    /// <summary>
    /// Virtual key code (System.Windows.Forms.Keys). Default is F9 (120).
    /// </summary>
    public int HotkeyKey { get; set; } = (int)Keys.F9;

    public OutputMode OutputMode { get; set; } = OutputMode.AutoTypeUnicode;
    public int ScanTimeoutSeconds { get; set; } = 15;
    public bool PlaySoundOnSuccess { get; set; } = true;
    public bool WarnOnDuplicateScan { get; set; } = true;
    public int DuplicateWindowMinutes { get; set; } = 30;
    public bool AutoStartWithWindows { get; set; } = false;

    public Dictionary<string, string> Templates { get; set; } = CreateDefaultTemplates();

    public static Dictionary<string, string> CreateDefaultTemplates() => new(StringComparer.OrdinalIgnoreCase)
    {
        ["ThaiBankSlip"] = "{bank_name}{TAB}{trans_ref}{ENTER}",
        ["PromptPayQR"] = "{promptpay_id}{TAB}{amount}{ENTER}",
        ["ThaiBillPayment"] = "{tax_id}{TAB}{ref1}{TAB}{ref2}{TAB}{amount}{ENTER}",
        ["Generic"] = "{raw}{ENTER}"
    };

    public string GetTemplateOrDefault(string codeType)
    {
        if (Templates.TryGetValue(codeType, out var tpl) && !string.IsNullOrWhiteSpace(tpl))
        {
            return tpl;
        }
        var defaults = CreateDefaultTemplates();
        return defaults.TryGetValue(codeType, out var def) ? def : "{raw}{ENTER}";
    }
}
