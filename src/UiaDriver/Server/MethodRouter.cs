using System.Diagnostics;
using System.Security.Principal;
using System.Text.Json;
using UiaDriver.Actions;
using UiaDriver.Interop;
using UiaDriver.Ocr;
using UiaDriver.Protocol;
using UiaDriver.Sessions;
using UiaDriver.Uia;
using UiaDriver.Waiting;
using UiaDriver.Windowing;

namespace UiaDriver.Server;

/// <summary>
/// Routes JSON-RPC methods to the engine layers. Translates typed exceptions into
/// RPC error codes so clients can react programmatically (especially stale_element).
/// </summary>
public sealed class MethodRouter(
    UiaDispatcher dispatcher,
    ElementStore store,
    SnapshotEngine snapshots,
    ActionExecutor actions,
    WaitEngine waits,
    SessionManager sessions)
{
    private static readonly DateTime StartedAt = DateTime.UtcNow; // set at type init, before any request can arrive

    public async Task<object> DispatchAsync(string method, JsonElement? paramsEl, CancellationToken ct)
    {
        try
        {
            return method switch
            {
                "system.ping" => Ping(),
                "system.listWindows" => ListWindows(),
                "session.attach" => Attach(paramsEl),
                "session.detach" => Detach(paramsEl),
                "uia.snapshot" => await Snapshot(paramsEl, ct),
                "uia.find" => await Find(paramsEl, ct),
                "uia.action" => await Action(paramsEl, ct),
                "input.type" => await TypeText(paramsEl, ct),
                "input.key" => KeyChord(paramsEl),
                "input.click" => Click(paramsEl),
                "input.scroll" => Scroll(paramsEl),
                "wait.for" => await WaitFor(paramsEl, ct),
                "ocr.read" => await OcrRead(paramsEl, ct),
                "ocr.click" => await OcrClick(paramsEl, ct),
                _ => throw new RpcException(RpcErrorCodes.MethodNotFound, $"unknown method '{method}'"),
            };
        }
        catch (RpcException)
        {
            throw;
        }
        catch (StaleElementException ex)
        {
            throw new RpcException(RpcErrorCodes.StaleElement, ex.Message);
        }
        catch (ElementNotFoundException ex)
        {
            throw new RpcException(RpcErrorCodes.ElementNotFound, ex.Message);
        }
        catch (SessionNotFoundException ex)
        {
            throw new RpcException(RpcErrorCodes.SessionNotFound, ex.Message);
        }
        catch (TargetNotFoundException ex)
        {
            throw new RpcException(RpcErrorCodes.TargetNotFound, ex.Message);
        }
        catch (ActionFailedException ex)
        {
            throw new RpcException(RpcErrorCodes.ActionFailed, ex.Message);
        }
        catch (InputBlockedException ex)
        {
            throw new RpcException(RpcErrorCodes.ActionFailed, ex.Message);
        }
        catch (UiaComException ex)
        {
            throw new RpcException(RpcErrorCodes.ActionFailed, ex.Message);
        }
        catch (ArgumentException ex)
        {
            throw new RpcException(RpcErrorCodes.InvalidParams, ex.Message);
        }
    }

    private object Ping() => new PingResult
    {
        Version = VersionInfo.Version,
        Pid = Environment.ProcessId,
        Elevated = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator),
        UptimeSeconds = (DateTime.UtcNow - StartedAt).TotalSeconds,
    };

    private object ListWindows() => WindowManager.ListWindows();

    private object Attach(JsonElement? p)
    {
        var target = Deserialize<TargetSpec>(p) ?? throw new ArgumentException("session.attach requires target params");
        return sessions.Attach(target);
    }

    private object Detach(JsonElement? p)
    {
        var target = Deserialize<TargetSpec>(p);
        if (target?.Session == null)
            throw new ArgumentException("session.detach requires {session}");
        return new { detached = sessions.Detach(target.Session) };
    }

    private async Task<object> Snapshot(JsonElement? p, CancellationToken ct)
    {
        var req = Deserialize<SnapshotRequest>(p) ?? new SnapshotRequest();
        var hwnd = sessions.ResolveHwnd(req.Target);
        var options = new SnapshotOptions
        {
            Depth = Clamp(req.Depth ?? 50, 1, 100),
            MaxNodes = Clamp(req.MaxNodes ?? 800, 1, 20000),
            FullFidelity = req.Fidelity == "full",
            IncludeOffscreen = req.IncludeOffscreen ?? false,
        };

        if (req.Scope != null)
        {
            var scopeEl = store.Resolve(req.Scope);
            return await snapshots.SnapshotElementAsync(scopeEl, options, ct);
        }
        return await snapshots.SnapshotAsync(hwnd, options, ct);
    }

    private async Task<object> Find(JsonElement? p, CancellationToken ct)
    {
        var req = Deserialize<ActionRequest>(p) ?? throw new ArgumentException("uia.find requires params");
        if (req.Selector == null)
            throw new ArgumentException("uia.find requires 'selector'");

        var hwnd = sessions.ResolveHwnd(req.Target);
        var found = await dispatcher.RunAsync(uia =>
        {
            var hr = uia.ElementFromHandle(hwnd, out var root);
            if (hr < 0 || root == null)
                throw new UiaComException(hr, "ElementFromHandle");
            return ElementFinder.Find(uia, root, req.Selector, maxResults: 10);
        }, ct);

        if (found.Count == 0)
            throw new RpcException(RpcErrorCodes.ElementNotFound, "no element matches the selector");

        // ids minted outside a snapshot still belong to a generation, so staleness
        // diagnostics read correctly and eviction bookkeeping stays consistent
        var generation = store.CurrentGeneration == 0 ? store.BeginGeneration() : store.CurrentGeneration;
        var ids = found.Select(el => store.Add(el, generation)).ToList();
        return new { ids, count = ids.Count, ambiguous = ids.Count > 1 };
    }

    private async Task<object> Action(JsonElement? p, CancellationToken ct)
    {
        var req = Deserialize<ActionRequest>(p) ?? throw new ArgumentException("uia.action requires params");
        if (string.IsNullOrEmpty(req.Action))
            throw new ArgumentException("uia.action requires 'action'");

        var element = await ResolveElement(req, ct);
        var result = await actions.ExecuteAsync(element, req, ct);

        // mutations may change the tree: invalidate generations so stale ids fail loudly
        if (req.Action is not ("focus" or "scrollIntoView"))
            store.Invalidate();

        return result;
    }

    private async Task<object> TypeText(JsonElement? p, CancellationToken ct)
    {
        var req = Deserialize<TypeTextRequest>(p) ?? throw new ArgumentException("input.type requires params");
        if (req.Id != null)
        {
            var element = store.Resolve(req.Id);
            var focusOk = await dispatcher.RunAsync(uia =>
            {
                element.SetFocus();
                if (req.ClearFirst)
                {
                    if (element.GetCurrentPattern(UiaIds.ValuePattern, out var obj) >= 0 && obj is Interop.IUIAutomationValuePattern vp)
                        vp.SetValue("");
                }
                return 0;
            }, ct);
            // focus needs a moment to land cross-process
            await Task.Delay(80, ct);

            // keystrokes go to whatever has foreground focus. HasKeyboardFocus is NOT sufficient
            // proof — an element can hold logical focus within a background window while keystrokes
            // still land in the foreground window. The honest check is the foreground window itself.
            // Windowless controls (WPF/WinUI/Electron) have NativeWindowHandle == 0, so walk up
            // the UIA tree to find the hosting HWND.
            var targetRootHwnd = await dispatcher.RunAsync(uia =>
            {
                var cur = element;
                uia.get_ControlViewWalker(out var walker);
                for (int i = 0; i < 64 && cur != null; i++)
                {
                    cur.get_CurrentNativeWindowHandle(out var controlHwnd);
                    if (controlHwnd != IntPtr.Zero)
                        return Win32.GetAncestor(controlHwnd, Win32.GA_ROOT);
                    if (walker == null || walker.GetParentElement(cur, out var parent) < 0)
                        break;
                    cur = parent;
                }
                return IntPtr.Zero;
            }, ct);
            var foreground = Win32.GetForegroundWindow();
            if (targetRootHwnd == IntPtr.Zero || foreground != targetRootHwnd)
                throw new RpcException(RpcErrorCodes.ActionFailed,
                    "the target window is not in the foreground — keystrokes would land in whatever window is. " +
                    "Bring the window forward first, or use 'uia.action setValue' for semantic text entry " +
                    "that works on background windows.");
        }
        else if (req.ClearFirst)
        {
            Input.SendChord("ctrl+a");
            await Task.Delay(20, ct);
            Input.SendChord("delete");
            await Task.Delay(20, ct);
        }

        Input.TypeText(req.Text);
        return new ActionResult { Ok = true, Via = "sendInput" };
    }

    private object KeyChord(JsonElement? p)
    {
        var req = Deserialize<KeyChordRequest>(p) ?? throw new ArgumentException("input.key requires params");
        Input.SendChord(req.Chord);
        return new ActionResult { Ok = true, Via = "sendInput" };
    }

    private object Click(JsonElement? p)
    {
        var req = Deserialize<ActionRequest>(p) ?? throw new ArgumentException("input.click requires params");
        if (req.X == null || req.Y == null)
            throw new ArgumentException("input.click requires x and y (screen coordinates)");
        Input.Click(req.X.Value, req.Y.Value);
        return new ActionResult { Ok = true, Via = "mouseClick" };
    }

    private object Scroll(JsonElement? p)
    {
        var req = Deserialize<ScrollRequest>(p) ?? throw new ArgumentException("input.scroll requires params");
        int x, y;
        if (req.Id != null)
        {
            var element = store.Resolve(req.Id);
            var rect = dispatcher.Run(uia =>
            {
                element.get_CurrentBoundingRectangle(out var r);
                return r;
            });
            x = rect.Left + (rect.Right - rect.Left) / 2;
            y = rect.Top + (rect.Bottom - rect.Top) / 2;
        }
        else if (req.X != null && req.Y != null)
        {
            x = req.X.Value;
            y = req.Y.Value;
        }
        else
        {
            throw new ArgumentException("input.scroll requires element id or x/y");
        }
        Input.Scroll(x, y, req.Delta == 0 ? -360 : req.Delta, req.Horizontal);
        return new ActionResult { Ok = true, Via = "mouseWheel" };
    }

    private async Task<object> WaitFor(JsonElement? p, CancellationToken ct)
    {
        var req = Deserialize<WaitRequest>(p) ?? throw new ArgumentException("wait.for requires params");
        var hwnd = sessions.ResolveHwnd(req.Target);
        return await waits.WaitAsync(hwnd, req, ct);
    }

    private async Task<object> OcrRead(JsonElement? p, CancellationToken ct)
    {
        var req = Deserialize<OcrReadRequest>(p) ?? throw new ArgumentException("ocr.read requires params");
        var hwnd = sessions.ResolveHwnd(req.Target);
        try
        {
            return await OcrService.ReadAsync(hwnd, req.Rect, req.Language, ct);
        }
        catch (Exception ex) when (ex is not RpcException)
        {
            throw new RpcException(RpcErrorCodes.OcrFailed, ex.Message);
        }
    }

    private async Task<object> OcrClick(JsonElement? p, CancellationToken ct)
    {
        var req = Deserialize<OcrClickRequest>(p) ?? throw new ArgumentException("ocr.click requires params");
        if (string.IsNullOrEmpty(req.Text))
            throw new ArgumentException("ocr.click requires 'text'");
        var hwnd = sessions.ResolveHwnd(req.Target);

        (int x, int y, int w, int h, string matched)? hit;
        try
        {
            hit = await OcrService.FindTextAsync(hwnd, req.Text, req.Occurrence, req.Fuzzy, req.Language, ct);
        }
        catch (Exception ex) when (ex is not RpcException)
        {
            throw new RpcException(RpcErrorCodes.OcrFailed, ex.Message);
        }

        if (hit == null)
            throw new RpcException(RpcErrorCodes.ElementNotFound, $"text '{req.Text}' not found via OCR");

        var (x, y, w, h, matched) = hit.Value;
        Input.Click(x + w / 2, y + h / 2);
        return new { ok = true, via = "ocr+mouseClick", matched, rect = new[] { x, y, w, h } };
    }

    private async Task<Interop.IUIAutomationElement> ResolveElement(ActionRequest req, CancellationToken ct)
    {
        if (req.Id != null)
            return store.Resolve(req.Id);

        if (req.Selector != null)
        {
            var hwnd = sessions.ResolveHwnd(req.Target);
            var found = await dispatcher.RunAsync(uia =>
            {
                var hr = uia.ElementFromHandle(hwnd, out var root);
                if (hr < 0 || root == null)
                    throw new UiaComException(hr, "ElementFromHandle");
                return ElementFinder.Find(uia, root, req.Selector, maxResults: 2);
            }, ct);
            if (found.Count == 0)
                throw new RpcException(RpcErrorCodes.ElementNotFound, "no element matches the selector");
            if (found.Count > 1)
                throw new RpcException(RpcErrorCodes.ElementNotFound,
                    "selector matches multiple elements; use a snapshot id or refine the selector");
            return found[0];
        }

        throw new ArgumentException("action requires element 'id' or 'selector'");
    }

    private static int Clamp(int v, int min, int max) => Math.Max(min, Math.Min(max, v));

    private static T? Deserialize<T>(JsonElement? el) where T : class
    {
        if (el is not { } je || je.ValueKind == JsonValueKind.Undefined || je.ValueKind == JsonValueKind.Null)
            return null;
        try
        {
            return je.Deserialize<T>(WireJson.Options);
        }
        catch (JsonException ex)
        {
            throw new ArgumentException($"invalid params: {ex.Message}");
        }
    }
}
