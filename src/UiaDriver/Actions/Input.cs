using System.ComponentModel;
using System.Runtime.InteropServices;
using UiaDriver.Interop;

namespace UiaDriver.Actions;

/// <summary>
/// Raw input injection via SendInput: unicode text typing, key chords, mouse clicks, wheel.
/// Pure Win32 — does not need the UIA thread. Subject to UIPI: injecting into elevated
/// apps requires this process to run elevated too.
/// </summary>
public static class Input
{
    private static readonly int InputSize = Marshal.SizeOf<Win32.INPUT>();

    // wall-clock time of the most recent injected input. the settled-wait uses this to
    // avoid matching during the false silence before the target processes its input queue.
    private static long _lastInjectionTicks = Environment.TickCount64 - 60_000; // "long ago" at startup

    public static long LastInjectionTickCount64 => Interlocked.Read(ref _lastInjectionTicks);

    private static void MarkInjection() => Interlocked.Exchange(ref _lastInjectionTicks, Environment.TickCount64);

    public static void TypeText(string text, int delayMsPerChar = 0)
    {
        MarkInjection();
        // KEYEVENTF_UNICODE handles arbitrary unicode including surrogate pairs correctly
        if (delayMsPerChar > 0)
        {
            foreach (var rune in text.EnumerateRunes())
            {
                var charInputs = new List<Win32.INPUT>(4);
                foreach (var ch in rune.ToString())
                {
                    charInputs.Add(KeyInput(0, ch, Win32.KEYEVENTF_UNICODE));
                    charInputs.Add(KeyInput(0, ch, Win32.KEYEVENTF_UNICODE | Win32.KEYEVENTF_KEYUP));
                }
                Send(charInputs);
                Thread.Sleep(delayMsPerChar);
            }
            return;
        }
        var inputs = new List<Win32.INPUT>();
        foreach (var rune in text.EnumerateRunes())
        {
            var s = rune.ToString();
            foreach (var ch in s)
            {
                inputs.Add(KeyInput(0, ch, Win32.KEYEVENTF_UNICODE));
                inputs.Add(KeyInput(0, ch, Win32.KEYEVENTF_UNICODE | Win32.KEYEVENTF_KEYUP));
            }
        }
        Send(inputs);
    }

    /// <summary>Send a key chord like "ctrl+s", "alt+f4", "shift+tab", "enter".</summary>
    public static void SendChord(string chord)
    {
        MarkInjection();
        var parts = chord.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
            throw new ArgumentException("empty chord");

        var modifiers = new List<ushort>();
        ushort mainKey = 0;
        foreach (var part in parts)
        {
            var vk = ParseKey(part);
            if (vk is Win32.VK_CONTROL or Win32.VK_SHIFT or Win32.VK_MENU or Win32.VK_LWIN)
                modifiers.Add(vk);
            else
                mainKey = vk;
        }
        if (mainKey == 0 && modifiers.Count == 0)
            throw new ArgumentException($"cannot parse chord '{chord}'");

        var inputs = new List<Win32.INPUT>();
        foreach (var mod in modifiers)
            inputs.Add(KeyInput(mod, 0, 0));
        if (mainKey != 0)
        {
            inputs.Add(KeyInput(mainKey, 0, 0));
            inputs.Add(KeyInput(mainKey, 0, Win32.KEYEVENTF_KEYUP));
        }
        for (int i = modifiers.Count - 1; i >= 0; i--)
            inputs.Add(KeyInput(modifiers[i], 0, Win32.KEYEVENTF_KEYUP));
        Send(inputs);
    }

    public static void Click(int x, int y, string button = "left")
    {
        MarkInjection();
        uint down, up;
        switch (button.ToLowerInvariant())
        {
            case "left": down = Win32.MOUSEEVENTF_LEFTDOWN; up = Win32.MOUSEEVENTF_LEFTUP; break;
            case "right": down = Win32.MOUSEEVENTF_RIGHTDOWN; up = Win32.MOUSEEVENTF_RIGHTUP; break;
            case "middle": down = Win32.MOUSEEVENTF_MIDDLEDOWN; up = Win32.MOUSEEVENTF_MIDDLEUP; break;
            default: throw new ArgumentException($"unknown button '{button}'");
        }
        // button events fire at the current cursor position, so warp first, then click in place
        MoveTo(x, y);
        Send([MouseInputDelta(down, 0), MouseInputDelta(up, 0)]);
    }

    public static void MoveTo(int x, int y)
    {
        if (!Win32.SetCursorPos(x, y))
            ThrowLastError("SetCursorPos");
    }

    public static void Scroll(int x, int y, int delta, bool horizontal)
    {
        MarkInjection();
        // wheel units: positive = up/left, negative = down/right; 120 per notch
        MoveTo(x, y);
        var flag = horizontal ? Win32.MOUSEEVENTF_HWHEEL : Win32.MOUSEEVENTF_WHEEL;
        Send([MouseInputDelta(flag, delta)]);
    }

    private static Win32.INPUT KeyInput(ushort vk, ushort scan, uint flags)
    {
        return new Win32.INPUT
        {
            type = Win32.INPUT_KEYBOARD,
            u = new Win32.INPUTUNION
            {
                ki = new Win32.KEYBDINPUT
                {
                    wVk = vk,
                    wScan = scan,
                    dwFlags = flags,
                    time = 0,
                    dwExtraInfo = IntPtr.Zero,
                },
            },
        };
    }

    private static Win32.INPUT MouseInputDelta(uint flags, int delta)
    {
        return new Win32.INPUT
        {
            type = Win32.INPUT_MOUSE,
            u = new Win32.INPUTUNION
            {
                mi = new Win32.MOUSEINPUT
                {
                    dx = 0, dy = 0,
                    mouseData = unchecked((uint)delta),
                    dwFlags = flags,
                    time = 0,
                    dwExtraInfo = IntPtr.Zero,
                },
            },
        };
    }

    private static void Send(List<Win32.INPUT> inputs)
    {
        var real = inputs.ToArray();
        var sent = Win32.SendInput((uint)real.Length, real, InputSize);
        if (sent != real.Length)
        {
            var err = Marshal.GetLastWin32Error();
            throw new InputBlockedException(
                $"SendInput sent {sent}/{real.Length} events (error {err}). " +
                "If the target app is elevated, uia-driver must run elevated too (UIPI).");
        }
    }

    private static void ThrowLastError(string what) =>
        throw new Win32Exception(Marshal.GetLastWin32Error(), what);

    public static ushort ParseKey(string name)
    {
        var n = name.Trim().ToLowerInvariant();
        return n switch
        {
            "ctrl" or "control" => Win32.VK_CONTROL,
            "shift" => Win32.VK_SHIFT,
            "alt" => Win32.VK_MENU,
            "win" or "meta" or "super" => Win32.VK_LWIN,
            "enter" or "return" => 0x0D,
            "tab" => 0x09,
            "escape" or "esc" => 0x1B,
            "space" => 0x20,
            "backspace" => 0x08,
            "delete" or "del" => 0x2E,
            "insert" or "ins" => 0x2D,
            "home" => 0x24,
            "end" => 0x23,
            "pageup" or "pgup" => 0x21,
            "pagedown" or "pgdn" => 0x22,
            "up" => 0x26,
            "down" => 0x28,
            "left" => 0x25,
            "right" => 0x27,
            "f1" => 0x70, "f2" => 0x71, "f3" => 0x72, "f4" => 0x73,
            "f5" => 0x74, "f6" => 0x75, "f7" => 0x76, "f8" => 0x77,
            "f9" => 0x78, "f10" => 0x79, "f11" => 0x7A, "f12" => 0x7B,
            _ when n.Length == 1 && char.IsAsciiLetterOrDigit(n[0]) => (ushort)char.ToUpperInvariant(n[0]),
            _ => throw new ArgumentException($"unknown key name '{name}'"),
        };
    }
}

public sealed class InputBlockedException(string message) : Exception(message);
