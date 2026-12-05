using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using UiaDriver.Server;
using UiaDriver.Actions;
using UiaDriver.Waiting;
using UiaDriver.Uia;
using UiaDriver.Security;
using Xunit;

namespace UiaDriver.Tests;

/// <summary>
/// End-to-end: boots an in-process daemon, launches notepad, snapshots it, types text,
/// verifies through a fresh snapshot. Requires an interactive Windows session â€”
/// skipped when UIADRIVER_SKIP_INTEGRATION is set or no desktop is available.
/// </summary>
public class IntegrationTests : IAsyncLifetime
{
    private UiaDispatcher? _dispatcher;
    private PipeServer? _server;
    private CancellationTokenSource? _serverCts;
    private Process? _notepad;
    private IntPtr? _targetHwnd;
    private string? _token;

    public static bool Enabled =>
        Environment.GetEnvironmentVariable("UIADRIVER_SKIP_INTEGRATION") == null
        && Environment.UserInteractive
        && OperatingSystem.IsWindows();

    public async Task InitializeAsync()
    {
        if (!Enabled)
            return;

        _token = Auth.LoadOrCreateToken();
        _dispatcher = new UiaDispatcher();
        var store = new ElementStore();
        var snapshots = new SnapshotEngine(_dispatcher, store);
        var actions = new ActionExecutor(_dispatcher);
        var waits = new WaitEngine(_dispatcher, store);
        var sessions = new UiaDriver.Sessions.SessionManager();
        var router = new MethodRouter(_dispatcher, store, snapshots, actions, waits, sessions);
        _server = new PipeServer(router, _token);
        _serverCts = new CancellationTokenSource();
        _ = Task.Run(() => _server.RunAsync(_serverCts.Token));

        // Windows 11 notepad multiplexes all windows into ONE shared process — pid targeting
        // is ambiguous by design. Diff the visible-window set before/after launch instead
        // and target the new window by hwnd, which is unambiguous.
        var preWindows = UiaDriver.Windowing.WindowManager.ListWindows()
            .Where(w => w.ProcessName.Equals("notepad", StringComparison.OrdinalIgnoreCase))
            .Select(w => w.Hwnd).ToHashSet();
        var launcher = Process.Start("notepad.exe");
        for (int i = 0; i < 40; i++)
        {
            await Task.Delay(250);
            var hwnd = UiaDriver.Windowing.WindowManager.ListWindows()
                .Where(w => w.ProcessName.Equals("notepad", StringComparison.OrdinalIgnoreCase))
                .Select(w => w.Hwnd)
                .FirstOrDefault(h => !preWindows.Contains(h));
            if (hwnd != 0)
            {
                _targetHwnd = new IntPtr(hwnd);
                _notepad = launcher;
                break;
            }
        }
        if (_targetHwnd == null || _targetHwnd == IntPtr.Zero)
        {
            try { launcher.Kill(); } catch { }
            throw new InvalidOperationException("new notepad window never appeared");
        }
    }

    public async Task DisposeAsync()
    {
        try
        {
            // notepad is a shared process across windows — killing it would destroy the user's
            // other windows. Close just our window via WM_CLOSE; unsaved-content dialogs are
            // avoided because we undo-type nothing (test content remains, harmless in a throwaway window).
            if (_targetHwnd is { } h && h != IntPtr.Zero)
                PostMessage(h, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
        }
        catch { }
        if (_serverCts != null)
            await _serverCts.CancelAsync();
        _dispatcher?.Dispose();
    }

    private async Task<JsonElement> Call(JsonDocument? _, string method, object? parameters)
    {
        using var pipe = new NamedPipeClientStream(".", PipeServer.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(5000);
        using var reader = new StreamReader(pipe, new UTF8Encoding(false), leaveOpen: true);
        using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };

        await writer.WriteLineAsync(JsonSerializer.Serialize(new
        {
            jsonrpc = "2.0",
            id = 1,
            method = "session.hello",
            @params = new { token = _token },
        }));
        var hello = await reader.ReadLineAsync();
        Assert.DoesNotContain("\"error\"", hello ?? "");

        var callObj = parameters == null
            ? $"{{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"{method}\"}}"
            : $"{{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"{method}\",\"params\":{JsonSerializer.Serialize(parameters)}}}";
        await writer.WriteLineAsync(callObj);
        var line = await reader.ReadLineAsync();
        Assert.NotNull(line);
        return JsonDocument.Parse(line!).RootElement.Clone();
    }

    [Fact]
    public async Task Notepad_Snapshot_Type_Verify()
    {
        if (!Enabled)
            return; // environment-dependent; documented in README
        Assert.NotNull(_notepad);

        // snapshot
        var snap = await Call(null, "uia.snapshot", new { target = new { hwnd = _targetHwnd!.Value.ToInt64() } });
        Assert.True(snap.TryGetProperty("result", out var result), "snapshot failed: " + snap);
        var tree = result.GetProperty("tree");
        var docId = FindRole(tree, "document");
        Assert.NotNull(docId);
        Assert.True(result.GetProperty("elapsedMs").GetInt64() < 2000, "snapshot too slow");

        // type into the document
        // keystroke typing honestly requires the foreground: in a console test session the
        // window usually can't claim it, so either outcome is correct - success, or the loud
        // typed refusal. what must never happen is silent wrong-window typing.
        var typeRes = await Call(null, "input.type", new { id = docId, text = "uia-integration-test" });
        var typedViaKeystrokes = typeRes.TryGetProperty("result", out _);
        if (!typedViaKeystrokes)
        {
            var err = typeRes.GetProperty("error");
            Assert.Equal(-32003, err.GetProperty("code").GetInt32());
            Assert.Contains("foreground", err.GetProperty("message").GetString());
        }

        // semantic text entry works regardless of foreground - the path agents should prefer
        var setRes = await Call(null, "uia.action", new { id = docId, action = "setValue", value = "uia-integration-test" });
        Assert.True(setRes.TryGetProperty("result", out _), "setValue failed: " + setRes);

        // keystrokes queue into notepad's message pump faster than it processes them, and
        // win11 notepad restores prior session content asynchronously at startup -
        // poll the value for a few seconds instead of betting on a fixed delay
        var val = "";
        for (int i = 0; i < 20; i++)
        {
            await Task.Delay(500);
            var snap2 = await Call(null, "uia.snapshot", new { target = new { hwnd = _targetHwnd!.Value.ToInt64() } });
            var tree2 = snap2.GetProperty("result").GetProperty("tree");
            val = FindValue(tree2, "document");
            if (val.Contains("uia-integration-test"))
                break;
        }
        Assert.Contains("uia-integration-test", val);

        // undo our typing (best effort cleanup of the user's notepad instance is unnecessary â€”
        // this is our own instance and we kill it anyway)
    }

    [Fact]
    public async Task Ping_RequiresAuth_AndReturnsVersion()
    {
        if (!Enabled)
            return;

        // unauthenticated ping must be rejected
        using var pipe = new NamedPipeClientStream(".", PipeServer.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(5000);
        using var reader = new StreamReader(pipe, new UTF8Encoding(false), leaveOpen: true);
        using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };
        await writer.WriteLineAsync("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"system.ping\"}");
        var line = await reader.ReadLineAsync();
        Assert.NotNull(line);
        Assert.Contains("-32004", line!); // unauthorized

        // authed ping works
        var ping = await Call(null, "system.ping", null);
        Assert.True(ping.TryGetProperty("result", out var result), "ping failed: " + ping);
        Assert.False(string.IsNullOrEmpty(result.GetProperty("version").GetString()));
    }

    private static string? FindRole(JsonElement node, string role)
    {
        if (node.TryGetProperty("role", out var r) && r.GetString() == role)
            return node.GetProperty("id").GetString();
        if (node.TryGetProperty("kids", out var kids))
        {
            foreach (var kid in kids.EnumerateArray())
            {
                var found = FindRole(kid, role);
                if (found != null)
                    return found;
            }
        }
        return null;
    }

    private const uint WM_CLOSE = 0x0010;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    private static string FindValue(JsonElement node, string role)
    {
        if (node.TryGetProperty("role", out var r) && r.GetString() == role && node.TryGetProperty("val", out var v))
            return v.GetString() ?? "";
        if (node.TryGetProperty("kids", out var kids))
        {
            foreach (var kid in kids.EnumerateArray())
            {
                var found = FindValue(kid, role);
                if (found.Length > 0)
                    return found;
            }
        }
        return "";
    }
}
