using System.Runtime.InteropServices;

namespace KoroQrScanner.Services;

/// <summary>
/// Registers a system-wide global hotkey (single key or modifier+key combination)
/// using Win32 RegisterHotKey on a hidden NativeWindow.
/// </summary>
public sealed class GlobalHotkeyService : NativeWindow, IDisposable
{
    private const int WmHotkey = 0x0312;
    private const int HotkeyId = 0x4B52; // "KR"

    public const uint ModNone = 0x0000;
    public const uint ModAlt = 0x0001;
    public const uint ModControl = 0x0002;
    public const uint ModShift = 0x0004;
    public const uint ModWin = 0x0008;
    private const uint ModNoRepeat = 0x4000;

    public event EventHandler? HotkeyPressed;

    public bool IsRegistered { get; private set; }
    public bool IsPaused { get; set; }
    public uint CurrentModifiers { get; private set; }
    public Keys CurrentKey { get; private set; } = Keys.None;

    public GlobalHotkeyService()
    {
        CreateHandle(new CreateParams());
    }

    public bool Register(uint modifiers, Keys key, out string errorMessage)
    {
        Unregister();

        if (key == Keys.None)
        {
            errorMessage = "Please select a Hotkey.";
            return false;
        }

        uint cleanMods = modifiers & (ModAlt | ModControl | ModShift | ModWin);
        bool ok = RegisterHotKey(Handle, HotkeyId, cleanMods | ModNoRepeat, (uint)key);
        if (!ok)
        {
            int err = Marshal.GetLastWin32Error();
            errorMessage = err == 1409
                ? $"Hotkey {FormatHotkey(cleanMods, key)} is already in use by another application or the system."
                : $"Failed to register hotkey (Win32 Error {err}).";
            return false;
        }

        CurrentModifiers = cleanMods;
        CurrentKey = key;
        IsRegistered = true;
        errorMessage = string.Empty;
        return true;
    }

    public void Unregister()
    {
        if (IsRegistered && Handle != IntPtr.Zero)
        {
            UnregisterHotKey(Handle, HotkeyId);
            IsRegistered = false;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotkey && m.WParam.ToInt32() == HotkeyId)
        {
            if (!IsPaused)
            {
                HotkeyPressed?.Invoke(this, EventArgs.Empty);
            }
            return;
        }
        base.WndProc(ref m);
    }

    public static string FormatHotkey(uint modifiers, Keys key)
    {
        if (key == Keys.None)
        {
            return "(Not set)";
        }

        var parts = new List<string>();
        if ((modifiers & ModControl) != 0) parts.Add("Ctrl");
        if ((modifiers & ModAlt) != 0) parts.Add("Alt");
        if ((modifiers & ModShift) != 0) parts.Add("Shift");
        if ((modifiers & ModWin) != 0) parts.Add("Win");
        parts.Add(FormatKeyName(key));
        return string.Join(" + ", parts);
    }

    public static bool IsModifierOnlyKey(Keys key) =>
        key is Keys.ControlKey or Keys.LControlKey or Keys.RControlKey
            or Keys.ShiftKey or Keys.LShiftKey or Keys.RShiftKey
            or Keys.Menu or Keys.LMenu or Keys.RMenu
            or Keys.LWin or Keys.RWin;

    private static string FormatKeyName(Keys key) => key switch
    {
        Keys.Oemtilde => "`",
        Keys.OemMinus => "-",
        Keys.Oemplus => "=",
        Keys.OemOpenBrackets => "[",
        Keys.OemCloseBrackets => "]",
        Keys.OemPipe => "\\",
        Keys.OemSemicolon => ";",
        Keys.OemQuotes => "'",
        Keys.Oemcomma => ",",
        Keys.OemPeriod => ".",
        Keys.OemQuestion => "/",
        Keys.Return => "Enter",
        Keys.Back => "Backspace",
        Keys.Capital => "CapsLock",
        _ => key.ToString()
    };

    public void Dispose()
    {
        Unregister();
        if (Handle != IntPtr.Zero)
        {
            DestroyHandle();
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
