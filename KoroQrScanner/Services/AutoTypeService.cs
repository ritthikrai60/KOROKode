using System.Runtime.InteropServices;
using System.Text;
using KoroQrScanner.Models;

namespace KoroQrScanner.Services;

/// <summary>
/// Sends parsed output steps into the currently focused field using Win32 SendInput
/// (Unicode-safe for Thai/English text) or Clipboard paste.
/// </summary>
public static class AutoTypeService
{
    private const uint InputKeyboard = 1;
    private const uint KeyeventfKeyUp = 0x0002;
    private const uint KeyeventfUnicode = 0x0004;

    public static void Execute(IReadOnlyList<OutputStep> steps, OutputMode mode)
    {
        if (steps.Count == 0)
        {
            return;
        }

        if (mode == OutputMode.CopyOnly)
        {
            var sb = new StringBuilder();
            foreach (var step in steps)
            {
                if (step.Kind == OutputStepKind.Text && step.Text is not null)
                {
                    sb.Append(step.Text);
                }
                else if (step.Kind == OutputStepKind.Key && step.Key == Keys.Tab)
                {
                    sb.Append('\t');
                }
            }
            if (sb.Length > 0)
            {
                Clipboard.SetText(sb.ToString());
            }
            return;
        }

        foreach (var step in steps)
        {
            switch (step.Kind)
            {
                case OutputStepKind.Text when !string.IsNullOrEmpty(step.Text):
                    if (mode == OutputMode.ClipboardPaste)
                    {
                        PasteTextViaClipboard(step.Text);
                    }
                    else
                    {
                        SendUnicodeString(step.Text);
                    }
                    break;

                case OutputStepKind.Key when step.Key != Keys.None:
                    SendVirtualKey((ushort)step.Key);
                    Thread.Sleep(20);
                    break;

                case OutputStepKind.Delay when step.DelayMs > 0:
                    Thread.Sleep(step.DelayMs);
                    break;
            }
        }
    }

    private static void PasteTextViaClipboard(string text)
    {
        Clipboard.SetText(text);
        Thread.Sleep(25);
        SendKeyCombo((ushort)Keys.LControlKey, (ushort)Keys.V);
        Thread.Sleep(35);
    }

    private static void SendUnicodeString(string text)
    {
        var inputs = new List<INPUT>(text.Length * 2);
        foreach (char ch in text)
        {
            inputs.Add(new INPUT
            {
                type = InputKeyboard,
                U = new InputUnion
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = 0,
                        wScan = ch,
                        dwFlags = KeyeventfUnicode,
                        time = 0,
                        dwExtraInfo = IntPtr.Zero
                    }
                }
            });

            inputs.Add(new INPUT
            {
                type = InputKeyboard,
                U = new InputUnion
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = 0,
                        wScan = ch,
                        dwFlags = KeyeventfUnicode | KeyeventfKeyUp,
                        time = 0,
                        dwExtraInfo = IntPtr.Zero
                    }
                }
            });
        }

        if (inputs.Count > 0)
        {
            SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<INPUT>());
        }
    }

    private static void SendVirtualKey(ushort vk)
    {
        var inputs = new[]
        {
            new INPUT
            {
                type = InputKeyboard,
                U = new InputUnion { ki = new KEYBDINPUT { wVk = vk } }
            },
            new INPUT
            {
                type = InputKeyboard,
                U = new InputUnion { ki = new KEYBDINPUT { wVk = vk, dwFlags = KeyeventfKeyUp } }
            }
        };

        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }

    private static void SendKeyCombo(ushort modifierVk, ushort keyVk)
    {
        var inputs = new[]
        {
            new INPUT { type = InputKeyboard, U = new InputUnion { ki = new KEYBDINPUT { wVk = modifierVk } } },
            new INPUT { type = InputKeyboard, U = new InputUnion { ki = new KEYBDINPUT { wVk = keyVk } } },
            new INPUT { type = InputKeyboard, U = new InputUnion { ki = new KEYBDINPUT { wVk = keyVk, dwFlags = KeyeventfKeyUp } } },
            new INPUT { type = InputKeyboard, U = new InputUnion { ki = new KEYBDINPUT { wVk = modifierVk, dwFlags = KeyeventfKeyUp } } }
        };

        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public InputUnion U;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
        [FieldOffset(0)] public HARDWAREINPUT hi;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HARDWAREINPUT
    {
        public uint uMsg;
        public ushort wParamL;
        public ushort wParamH;
    }
}
