using System.Collections.Concurrent;
using UiaDriver.Interop;
using UiaDriver.Protocol;
using UiaDriver.Windowing;

namespace UiaDriver.Sessions;

/// <summary>
/// Attach/detach session model. Sessions are lightweight handles over a target hwnd —
/// they let clients omit target specs per call and give the server a place to hang
/// per-target optimizations. Sessions auto-expire when their window dies.
/// </summary>
public sealed class SessionManager
{
    private readonly ConcurrentDictionary<string, SessionEntry> _sessions = new();
    private int _nextId;

    private sealed class SessionEntry
    {
        public required IntPtr Hwnd { get; init; }
        public required int Pid { get; init; }
        public required string Title { get; init; }
        public required DateTime AttachedAt { get; init; }
    }

    public SessionInfo Attach(TargetSpec spec)
    {
        var hwnd = WindowManager.ResolveTarget(spec);
        Win32.GetWindowThreadProcessId(hwnd, out uint pid);
        var title = WindowManager.ListWindows().FirstOrDefault(w => w.Hwnd == hwnd.ToInt64())?.Title ?? "";

        var id = "s" + (++_nextId);
        _sessions[id] = new SessionEntry { Hwnd = hwnd, Pid = (int)pid, Title = title, AttachedAt = DateTime.UtcNow };
        return new SessionInfo { Session = id, Hwnd = hwnd.ToInt64(), Pid = (int)pid, Title = title };
    }

    public bool Detach(string sessionId) => _sessions.TryRemove(sessionId, out _);

    /// <summary>Resolve the effective target: explicit spec wins, session fills in.</summary>
    public IntPtr ResolveHwnd(TargetSpec? spec)
    {
        if (spec?.Session is { } sid)
        {
            if (!_sessions.TryGetValue(sid, out var entry))
                throw new SessionNotFoundException(sid);
            if (!Win32.IsWindow(entry.Hwnd))
            {
                _sessions.TryRemove(sid, out _);
                throw new SessionNotFoundException(sid + " (window closed)");
            }
            return entry.Hwnd;
        }
        if (spec != null && (spec.Hwnd != null || spec.Pid != null || spec.ProcessName != null || spec.Title != null || spec.TitleContains != null))
            return WindowManager.ResolveTarget(spec);
        throw new ArgumentException("request requires a target: hwnd/pid/processName/title, or an attached session");
    }

    public void SweepDead()
    {
        foreach (var (id, entry) in _sessions)
        {
            if (!Win32.IsWindow(entry.Hwnd))
                _sessions.TryRemove(id, out _);
        }
    }
}

public sealed class SessionNotFoundException(string sessionId)
    : Exception($"session '{sessionId}' not found or expired");
