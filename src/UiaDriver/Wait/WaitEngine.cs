using System.Diagnostics;
using UiaDriver.Actions;
using UiaDriver.Interop;
using UiaDriver.Protocol;
using UiaDriver.Uia;
using UiaDriver.Windowing;

namespace UiaDriver.Waiting;

/// <summary>
/// Event-driven wait-for-condition engine. Waits evaluate immediately, then re-evaluate on
/// UIA structure-changed / property-changed events within the target scope. A slow safety
/// re-evaluation (500ms) covers providers that under-report events. Window lifecycle
/// conditions use cheap Win32 polling — WindowOpened events at desktop scope are too noisy
/// to be worth it.
/// </summary>
public sealed class WaitEngine(UiaDispatcher dispatcher, ElementStore store)
{
    public async Task<WaitResult> WaitAsync(IntPtr hwnd, WaitRequest req, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var timeout = TimeSpan.FromMilliseconds(req.TimeoutMs <= 0 ? 10000 : req.TimeoutMs);
        using var timeoutCts = new CancellationTokenSource(timeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token);

        var condition = req.Condition;

        // window lifecycle conditions don't need UIA at all
        if (condition.Type is "windowClosed")
            return await WaitWindowClosed(hwnd, sw, linked.Token);
        if (condition.Type is "windowOpened")
            return await WaitWindowOpened(condition, sw, linked.Token);

        return await WaitUiaCondition(hwnd, req, sw, timeoutCts, linked.Token);
    }

    private async Task<WaitResult> WaitUiaCondition(
        IntPtr hwnd, WaitRequest req, Stopwatch sw, CancellationTokenSource timeoutCts, CancellationToken ct)
    {
        var tcs = new TaskCompletionSource<WaitResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var condition = req.Condition;

        // subscriptions must be registered on the UIA thread
        var registration = await dispatcher.RunAsync(uia =>
        {
            var hr = uia.ElementFromHandle(hwnd, out var root);
            if (hr < 0 || root == null)
                throw new UiaComException(hr, "ElementFromHandle");

            var scope = new EventScope(uia, root, dispatcher);
            scope.SubscribeStructureChanged();
            if (condition.Type == "property")
                scope.SubscribePropertyChanged();
            return scope;
        }, ct);

        try
        {
            // capture state must be declared before any lambda that transitively uses it
            var clock = new MutationClock();
            var quietMs = condition.QuietMs ?? 400;

            registration.Changed += () => _ = Evaluate();
            registration.Mutated += () => clock.Touch();

            // safety net for under-reporting providers
            using var safetyTimer = new Timer(_ => _ = Evaluate(), null, 500, 500);

            await Evaluate();

            using var ctReg = ct.Register(() =>
                tcs.TrySetResult(new WaitResult { Matched = false, TimedOut = timeoutCts.IsCancellationRequested, ElapsedMs = sw.ElapsedMilliseconds }));

            return await tcs.Task;

            async Task Evaluate()
            {
                if (tcs.Task.IsCompleted)
                    return;
                try
                {
                    var result = await dispatcher.RunAsync(uia =>
                    {
                        // root may have died; re-resolve every time
                        if (!Win32.IsWindow(hwnd))
                            return (matched: condition.Type == "notExists", elementId: (string?)null);

                        var hr = uia.ElementFromHandle(hwnd, out var root);
                        if (hr < 0 || root == null)
                            return (matched: false, elementId: (string?)null);

                        return condition.Type switch
                        {
                            "exists" => EvalExists(uia, root, condition),
                            "notExists" => EvalNotExists(uia, root, condition),
                            "property" => EvalProperty(uia, root, condition),
                            // input injection counts as activity: without it, settled matches in the false
                            // silence while keystrokes are still queued in the target, unprocessed
                            "settled" => (Environment.TickCount64 - Math.Max(clock.Read(), Input.LastInjectionTickCount64) >= quietMs, null),
                            _ => throw new ArgumentException($"unknown wait condition type '{condition.Type}'"),
                        };
                    }, ct);

                    if (result.matched)
                    {
                        tcs.TrySetResult(new WaitResult
                        {
                            Matched = true,
                            ElapsedMs = sw.ElapsedMilliseconds,
                            ElementId = result.elementId,
                        });
                    }
                }
                catch
                {
                    // transient UIA failures during evaluation must not kill the wait
                }
            }
        }
        finally
        {
            try { await dispatcher.RunAsync(_ => registration.Dispose()); }
            catch { }
        }
    }

    private (bool matched, string? elementId) EvalExists(IUIAutomation uia, IUIAutomationElement root, WaitCondition condition)
    {
        var found = Find(uia, root, condition);
        if (found == null)
            return (false, null);
        var generation = store.CurrentGeneration == 0 ? store.BeginGeneration() : store.CurrentGeneration;
        var id = store.Add(found, generation);
        return (true, id);
    }

    private (bool matched, string? elementId) EvalNotExists(IUIAutomation uia, IUIAutomationElement root, WaitCondition condition)
    {
        return (Find(uia, root, condition) == null, null);
    }

    private (bool matched, string? elementId) EvalProperty(IUIAutomation uia, IUIAutomationElement root, WaitCondition condition)
    {
        if (condition.Property == null)
            throw new ArgumentException("property wait requires 'property'");
        var element = Find(uia, root, condition);
        if (element == null)
            return (false, null);

        if (!UiaIds.PropertyIdsByName.TryGetValue(condition.Property, out var propId))
            throw new ArgumentException($"unknown property '{condition.Property}'. Known: {string.Join(", ", UiaIds.PropertyIdsByName.Keys)}");

        element.GetCurrentPropertyValue(propId, out var value);
        var matches = CompareValue(value, condition.Op ?? "equals", condition.Value);
        string? id = null;
        if (matches)
        {
            var generation = store.CurrentGeneration == 0 ? store.BeginGeneration() : store.CurrentGeneration;
            id = store.Add(element, generation);
        }
        return (matches, id);
    }

    private static bool CompareValue(object? value, string op, string? expected)
    {
        var actual = value switch
        {
            null => "",
            bool b => b ? "true" : "false",
            double[] arr => string.Join(",", arr),
            _ => value.ToString() ?? "",
        };
        return op switch
        {
            "equals" => actual.Equals(expected ?? "", StringComparison.OrdinalIgnoreCase),
            "ne" or "notEquals" => !actual.Equals(expected ?? "", StringComparison.OrdinalIgnoreCase),
            "contains" => actual.Contains(expected ?? "", StringComparison.OrdinalIgnoreCase),
            _ => throw new ArgumentException($"unknown op '{op}'. Valid: equals, ne, contains"),
        };
    }

    private IUIAutomationElement? Find(IUIAutomation uia, IUIAutomationElement root, WaitCondition condition)
    {
        if (condition.Selector != null)
            return ElementFinder.Find(uia, root, condition.Selector, maxResults: 1).FirstOrDefault();
        if (condition.Id != null)
        {
            // id-based waits re-resolve through the store without generation enforcement:
            // the whole point of the wait is that the tree may be mutating
            if (store.TryGet(condition.Id, out var el, out _) && el != null)
                return el;
            throw new ElementNotFoundException(condition.Id);
        }
        throw new ArgumentException("wait condition requires 'selector' or 'id'");
    }

    private static async Task<WaitResult> WaitWindowClosed(IntPtr hwnd, Stopwatch sw, CancellationToken ct)
    {
        while (Win32.IsWindow(hwnd))
        {
            try { await Task.Delay(100, ct); }
            catch (TaskCanceledException) { return new WaitResult { TimedOut = true, ElapsedMs = sw.ElapsedMilliseconds }; }
        }
        return new WaitResult { Matched = true, ElapsedMs = sw.ElapsedMilliseconds };
    }

    private static async Task<WaitResult> WaitWindowOpened(WaitCondition condition, Stopwatch sw, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(condition.TitleContains))
            throw new ArgumentException("windowOpened wait requires 'titleContains'");
        while (true)
        {
            var match = WindowManager.ListWindows().FirstOrDefault(w =>
                w.Title.Contains(condition.TitleContains, StringComparison.OrdinalIgnoreCase));
            if (match != null)
                return new WaitResult { Matched = true, ElapsedMs = sw.ElapsedMilliseconds };
            try { await Task.Delay(150, ct); }
            catch (TaskCanceledException) { return new WaitResult { TimedOut = true, ElapsedMs = sw.ElapsedMilliseconds }; }
        }
    }
}

internal sealed class MutationClock
{
    // starts "long ago": a UI that has been quiet all along should match settled immediately,
    // not only after paying a full quiet period
    private long _lastMutation = 0;
    public void Touch() => Interlocked.Exchange(ref _lastMutation, Environment.TickCount64);
    public long Read() => Interlocked.Read(ref _lastMutation);
}

/// <summary>
/// Holds UIA event subscriptions for one wait scope. Events are raised by UIA on its own
/// worker threads; the sinks forward signals and release sender references immediately —
/// cross-process COM objects must never be retained off the dispatcher thread.
/// </summary>
internal sealed class EventScope : IDisposable
{
    private readonly IUIAutomation _uia;
    private readonly IUIAutomationElement _root;
    private readonly UiaDispatcher _dispatcher;
    private StructureSink? _structureSink;
    private PropertySink? _propertySink;
    private int _disposed;

    public event Action? Changed;
    public event Action? Mutated;

    public EventScope(IUIAutomation uia, IUIAutomationElement root, UiaDispatcher dispatcher)
    {
        _uia = uia;
        _root = root;
        _dispatcher = dispatcher;
    }

    public void SubscribeStructureChanged()
    {
        _structureSink = new StructureSink(this);
        var hr = _uia.AddStructureChangedEventHandler(_root, TreeScope.Subtree, null, _structureSink);
        if (hr < 0)
            throw new UiaComException(hr, "AddStructureChangedEventHandler");
    }

    public void SubscribePropertyChanged()
    {
        _propertySink = new PropertySink(this);
        var props = UiaIds.PropertyIdsByName.Values.Distinct().ToArray();
        var hr = _uia.AddPropertyChangedEventHandlerNativeArray(_root, TreeScope.Subtree, null, _propertySink, props, props.Length);
        if (hr < 0)
            throw new UiaComException(hr, "AddPropertyChangedEventHandler");
    }

    internal void SignalChanged()
    {
        Mutated?.Invoke();
        Changed?.Invoke();
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;
        // unsubscription must happen on the UIA thread; the wait engine disposes us there.
        // if the root element is dead, removals fail — harmless.
        try { if (_structureSink != null) _uia.RemoveStructureChangedEventHandler(_root, _structureSink); } catch { }
        try { if (_propertySink != null) _uia.RemovePropertyChangedEventHandler(_root, _propertySink); } catch { }
    }

    private sealed class StructureSink(EventScope scope) : IUIAutomationStructureChangedEventHandler
    {
        public int HandleStructureChangedEvent(IUIAutomationElement sender, StructureChangeType changeType, IntPtr runtimeId)
        {
            scope.SignalChanged();
            return 0;
        }
    }

    private sealed class PropertySink(EventScope scope) : IUIAutomationPropertyChangedEventHandler
    {
        public int HandlePropertyChangedEvent(IUIAutomationElement sender, int propertyId, object newValue)
        {
            scope.SignalChanged();
            return 0;
        }
    }
}
