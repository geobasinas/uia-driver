using System.Diagnostics;
using System.Text;
using UiaDriver.Interop;
using UiaDriver.Protocol;

namespace UiaDriver.Windowing;

/// <summary>
/// Top-level window enumeration and target resolution. Pure Win32 — safe off the UIA thread.
/// </summary>
public static class WindowManager
{
    public static List<WindowInfo> ListWindows()
    {
        var result = new List<WindowInfo>();
        Win32.EnumWindows((hwnd, _) =>
        {
            if (!Win32.IsWindowVisible(hwnd))
                return true;
            var title = GetTitle(hwnd);
            if (title.Length == 0)
                return true;

            Win32.GetWindowThreadProcessId(hwnd, out uint pid);
            Win32.GetWindowRect(hwnd, out var rect);
            result.Add(new WindowInfo
            {
                Hwnd = hwnd.ToInt64(),
                Pid = (int)pid,
                Title = title,
                ProcessName = GetProcessName((int)pid),
                Rect = [rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top],
                Minimized = Win32.IsIconic(hwnd),
            });
            return true;
        }, IntPtr.Zero);
        return result;
    }

    /// <summary>Resolve a TargetSpec to a single hwnd. Throws TargetNotFoundException if zero or ambiguous matches.</summary>
    public static IntPtr ResolveTarget(TargetSpec spec)
    {
        if (spec.Hwnd is { } hwnd)
        {
            var ptr = new IntPtr(hwnd);
            if (!Win32.IsWindow(ptr))
                throw new TargetNotFoundException($"hwnd 0x{hwnd:x} is not a valid window");
            return ptr;
        }

        var windows = ListWindows();
        IEnumerable<WindowInfo> matches = windows;

        if (spec.Pid is { } pid)
            matches = matches.Where(w => w.Pid == pid);
        if (spec.ProcessName is { } pn)
            matches = matches.Where(w => w.ProcessName.Equals(pn, StringComparison.OrdinalIgnoreCase));
        if (spec.Title is { } t)
            matches = matches.Where(w => w.Title.Equals(t, StringComparison.OrdinalIgnoreCase));
        if (spec.TitleContains is { } tc)
            matches = matches.Where(w => w.Title.Contains(tc, StringComparison.OrdinalIgnoreCase));

        var list = matches.ToList();
        return list.Count switch
        {
            0 => throw new TargetNotFoundException($"no window matches the target spec ({Describe(spec)})"),
            1 => new IntPtr(list[0].Hwnd),
            _ => throw new TargetNotFoundException(
                $"{list.Count} windows match the target spec ({Describe(spec)}); disambiguate with hwnd or pid. " +
                "Matches: " + string.Join("; ", list.Take(5).Select(w => $"0x{w.Hwnd:x} '{Trunc(w.Title)}'")))
        };
    }

    private static string Describe(TargetSpec spec)
    {
        var parts = new List<string>();
        if (spec.Pid != null) parts.Add($"pid={spec.Pid}");
        if (spec.ProcessName != null) parts.Add($"processName={spec.ProcessName}");
        if (spec.Title != null) parts.Add($"title={spec.Title}");
        if (spec.TitleContains != null) parts.Add($"titleContains={spec.TitleContains}");
        return string.Join(", ", parts);
    }

    private static string Trunc(string s) => s.Length <= 40 ? s : s[..40] + "…";

    private static string GetTitle(IntPtr hwnd)
    {
        var sb = new StringBuilder(512);
        Win32.GetWindowTextW(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    private static string GetProcessName(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            return p.ProcessName;
        }
        catch
        {
            return "";
        }
    }
}

public sealed class TargetNotFoundException(string message) : Exception(message);
