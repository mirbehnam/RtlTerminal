using System.Globalization;
using System.Text;
using System.Windows.Input;
using System.Runtime.InteropServices;

namespace RtlTerminal;

internal static class TerminalInputEncoding
{
    [DllImport("user32.dll")] private static extern uint MapVirtualKey(uint code, uint mapType);

    // Win32 input mode (DEC 9001): CSI Vk;Sc;Uc;Kd;Cs;Rc _. Never encode
    // terminal replies or bracketed paste as key reports.
    internal static string Key(string legacy, Key key, ModifierKeys modifiers)
    {
        var vk = KeyInterop.VirtualKeyFromKey(key);
        var character = key switch
        {
            System.Windows.Input.Key.Return => '\r',
            System.Windows.Input.Key.Tab => '\t',
            System.Windows.Input.Key.Back => '\b',
            System.Windows.Input.Key.Escape => '\x1b',
            System.Windows.Input.Key.Space => modifiers.HasFlag(ModifierKeys.Control) ? '\0' : ' ',
            _ => legacy.Length == 1 ? legacy[0] : '\0'
        };
        var state = (modifiers.HasFlag(ModifierKeys.Shift) ? 0x10 : 0) |
            (modifiers.HasFlag(ModifierKeys.Control) ? 0x08 : 0) |
            (modifiers.HasFlag(ModifierKeys.Alt) ? 0x02 : 0) |
            (key is System.Windows.Input.Key.Left or System.Windows.Input.Key.Right or System.Windows.Input.Key.Up or
                System.Windows.Input.Key.Down or System.Windows.Input.Key.Home or System.Windows.Input.Key.End or
                System.Windows.Input.Key.Insert or System.Windows.Input.Key.Delete or System.Windows.Input.Key.PageUp or
                System.Windows.Input.Key.PageDown ? 0x100 : 0);
        var scan = (int)MapVirtualKey((uint)vk, 0);
        return Report(vk, scan, character, 1, state) +
            Report(vk, scan, character, 0, state);
    }

    internal static string Text(string text)
    {
        var result = new StringBuilder(text.Length * 32);
        // Unicode input is represented as UTF-16 key records, including paired
        // surrogates. VK=0 preserves committed IME text without keyboard guessing.
        foreach (var character in text)
        {
            result.Append(Report(0, 0, character, 1, 0));
            result.Append(Report(0, 0, character, 0, 0));
        }
        return result.ToString();
    }

    private static string Report(int vk, int scan, char character, int down, int state) =>
        string.Create(CultureInfo.InvariantCulture, $"\x1b[{vk};{scan};{(int)character};{down};{state};1_");

    internal static string Paste(string text, bool bracketed)
    {
        var result = new StringBuilder(text.Length + (bracketed ? 12 : 0));
        if (bracketed) result.Append("\x1b[200~");
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '\r')
            {
                if (i + 1 < text.Length && text[i + 1] == '\n') i++;
                result.Append(bracketed ? '\n' : '\r');
                continue;
            }
            if (c == '\n')
            {
                result.Append(bracketed ? '\n' : '\r');
                continue;
            }
            // An embedded ESC must not terminate the paste and turn its remaining
            // lines into commands. Match the terminal clipboard safety boundary.
            if (bracketed && char.IsControl(c) && c != '\t') continue;
            result.Append(c);
        }
        if (bracketed) result.Append("\x1b[201~");
        return result.ToString();
    }
}
