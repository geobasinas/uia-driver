using System.Diagnostics;
using UiaDriver.Interop;
using UiaDriver.Protocol;

namespace UiaDriver.Uia;

/// <summary>
/// Tree snapshot engine. The performance core: instead of one cross-process COM call per
/// node (hundreds of round trips, seconds for big apps), we use a CacheRequest with
/// TreeScope.Subtree â€” UIA bulk-fetches the entire tree, all properties included, in a
/// small number of cross-process transfers. Everything after that is local memory reads.
///
/// Compaction targets LLM context budgets: container chains with no semantic payload are
/// collapsed (children hoisted), long values truncated, offscreen subtrees pruned by default.
/// </summary>
public sealed class SnapshotEngine(UiaDispatcher dispatcher, ElementStore store)
{
    private const int MaxValueLength = 200;
    private const int MaxNameLength = 150;

    private static readonly int[] CachedProperties =
    [
        UiaIds.NameProperty,
        UiaIds.ControlTypeProperty,
        UiaIds.AutomationIdProperty,
        UiaIds.ClassNameProperty,
        UiaIds.BoundingRectangleProperty,
        UiaIds.IsEnabledProperty,
        UiaIds.IsOffscreenProperty,
        UiaIds.IsKeyboardFocusableProperty,
        UiaIds.ValueValueProperty,
        UiaIds.IsInvokePatternAvailableProperty,
        UiaIds.IsValuePatternAvailableProperty,
        UiaIds.IsTogglePatternAvailableProperty,
        UiaIds.IsSelectionItemPatternAvailableProperty,
        UiaIds.IsExpandCollapsePatternAvailableProperty,
        UiaIds.IsScrollItemPatternAvailableProperty,
        UiaIds.IsScrollPatternAvailableProperty,
        UiaIds.IsWindowPatternAvailableProperty,
        UiaIds.IsRangeValuePatternAvailableProperty,
        UiaIds.IsLegacyIAccessiblePatternAvailableProperty,
        UiaIds.IsTextPatternAvailableProperty,
    ];

    public Task<SnapshotResult> SnapshotAsync(IntPtr hwnd, SnapshotOptions options, CancellationToken ct = default)
    {
        return dispatcher.RunAsync(uia => SnapshotCore(uia, hwnd, options), ct);
    }

    /// <summary>Snapshot with an existing element as root (used for scoped snapshots).</summary>
    public Task<SnapshotResult> SnapshotElementAsync(IUIAutomationElement root, SnapshotOptions options, CancellationToken ct = default)
    {
        return dispatcher.RunAsync(uia => SnapshotCore(uia, root, options), ct);
    }

    private SnapshotResult SnapshotCore(IUIAutomation uia, IntPtr hwnd, SnapshotOptions options)
    {
        var sw = Stopwatch.StartNew();
        var cacheRequest = BuildCacheRequest(uia, options);

        var hr = uia.ElementFromHandleBuildCache(hwnd, cacheRequest, out var root);
        Hr(hr, "ElementFromHandleBuildCache");
        if (root == null)
            throw new InvalidOperationException($"no UIA element for hwnd 0x{hwnd:x}");

        return Materialize(root, options, sw);
    }

    private SnapshotResult SnapshotCore(IUIAutomation uia, IUIAutomationElement element, SnapshotOptions options)
    {
        var sw = Stopwatch.StartNew();
        var cacheRequest = BuildCacheRequest(uia, options);

        var hr = element.BuildUpdatedCache(cacheRequest, out var updated);
        Hr(hr, "BuildUpdatedCache");
        return Materialize(updated, options, sw);
    }

    private IUIAutomationCacheRequest BuildCacheRequest(IUIAutomation uia, SnapshotOptions options)
    {
        uia.CreateCacheRequest(out var req);
        foreach (var prop in CachedProperties)
            Hr(req.AddProperty(prop), "AddProperty");

        // subtree caching: the whole tree comes across in bulk
        Hr(req.put_TreeScope(TreeScope.Subtree), "put_TreeScope");
        Hr(req.put_AutomationElementMode(AutomationElementMode.Full), "put_AutomationElementMode");

        if (!options.FullFidelity)
        {
            // control view prunes non-semantic noise at the source
            uia.get_ControlViewCondition(out var controlView);
            Hr(req.put_TreeFilter(controlView), "put_TreeFilter");
        }
        return req;
    }

    private SnapshotResult Materialize(IUIAutomationElement root, SnapshotOptions options, Stopwatch sw)
    {
        var generation = store.BeginGeneration();
        var budget = new Budget(options.MaxNodes);
        var node = MaterializeNode(root, options, budget, depth: 0);
        var nodeCount = options.MaxNodes - budget.Remaining;

        var result = new SnapshotResult
        {
            Generation = generation,
            Tree = node,
            Truncated = budget.Exhausted,
            NodeCount = nodeCount,
        };
        sw.Stop();
        result.ElapsedMs = sw.ElapsedMilliseconds;
        return result;
    }

    private sealed class Budget(int max)
    {
        public int Remaining = max;
        public bool Exhausted => Remaining <= 0;
        public bool Consume()
        {
            if (Remaining <= 0) return false;
            Remaining--;
            return true;
        }
    }

    private UiaNode? MaterializeNode(IUIAutomationElement el, SnapshotOptions options, Budget budget, int depth)
    {
        if (depth > options.Depth || !budget.Consume())
            return null;

        var props = ReadCachedProps(el);

        // prune offscreen subtrees unless asked for
        if (!options.IncludeOffscreen && props.Offscreen && depth > 0)
            return null;

        var node = new UiaNode
        {
            Role = props.Role,
            Name = Truncate(props.Name, MaxNameLength),
            AutomationId = EmptyToNull(props.AutomationId),
            Enabled = props.Enabled ? null : (bool?)false, // omission means enabled; only false is written
            Offscreen = props.Offscreen ? true : null,
            Actions = props.Actions.Count > 0 ? [.. props.Actions] : null,
            Value = Truncate(props.Value, MaxValueLength),
            ClassName = options.FullFidelity ? EmptyToNull(props.ClassName) : null,
        };

        node.Id = store.Add(el, store.CurrentGeneration);

        // rect: omit zero-sized (invisible/collapsed elements)
        if (props.Rect is { Length: 4 } r && r[2] > 0 && r[3] > 0)
            node.Rect = [r[0], r[1], r[2], r[3]];

        var children = ReadChildren(el);
        if (children.Count > 0)
        {
            var kids = new List<UiaNode>(children.Count);
            foreach (var child in children)
            {
                var childNode = MaterializeNode(child, options, budget, depth + 1);
                if (childNode == null)
                    continue;

                if (!options.FullFidelity && IsBoringContainer(childNode))
                {
                    // collapse: hoist grandchildren into this list, dropping the wrapper
                    if (childNode.Children != null)
                        kids.AddRange(childNode.Children);
                    continue;
                }
                kids.Add(childNode);
            }
            if (kids.Count > 0)
                node.Children = kids;
        }

        return node;
    }

    private static bool IsBoringContainer(UiaNode node)
    {
        if (node.Role is not ("pane" or "group"))
            return false;
        if (node.Name != null || node.AutomationId != null || node.Value != null)
            return false;
        // "legacy" (LegacyIAccessible is ubiquitous in Win32) and "click" (derived from having
        // any non-empty rect) are noise for collapse purposes — only semantic patterns count
        return node.Actions == null || node.Actions.All(a => a is "legacy" or "click");
    }

    private static List<IUIAutomationElement> ReadChildren(IUIAutomationElement el)
    {
        var result = new List<IUIAutomationElement>();
        var hr = el.GetCachedChildren(out var arr);
        if (hr < 0 || arr == null)
            return result;
        arr.get_Length(out int len);
        for (int i = 0; i < len; i++)
        {
            if (arr.GetElement(i, out var child) >= 0 && child != null)
                result.Add(child);
        }
        return result;
    }

    private struct CachedProps
    {
        public string? Name;
        public string? AutomationId;
        public string? ClassName;
        public string? Role;
        public int[]? Rect;
        public bool Enabled;
        public bool Offscreen;
        public string? Value;
        public List<string> Actions;
    }

    private static CachedProps ReadCachedProps(IUIAutomationElement el)
    {
        var props = new CachedProps { Actions = [], Enabled = true };

        if (TryGetCached(el, UiaIds.NameProperty, out var name) && name is string s)
            props.Name = s;
        if (TryGetCached(el, UiaIds.AutomationIdProperty, out var aid) && aid is string a)
            props.AutomationId = a;
        if (TryGetCached(el, UiaIds.ClassNameProperty, out var cls) && cls is string c)
            props.ClassName = c;
        if (TryGetCached(el, UiaIds.ControlTypeProperty, out var ct) && ct is int cti)
            props.Role = UiaIds.ControlTypeNames.TryGetValue(cti, out var roleName) ? roleName : "type" + cti;
        if (TryGetCached(el, UiaIds.IsEnabledProperty, out var en) && en is bool b)
            props.Enabled = b;
        if (TryGetCached(el, UiaIds.IsOffscreenProperty, out var off) && off is bool ob)
            props.Offscreen = ob;
        if (TryGetCached(el, UiaIds.BoundingRectangleProperty, out var rect))
            props.Rect = NormalizeRect(rect);
        if (TryGetCached(el, UiaIds.ValueValueProperty, out var val) && val is string v && v.Length > 0)
            props.Value = v;

        // pattern availability â†’ action verbs (read from cache: zero extra cross-process cost)
        if (HasPattern(el, UiaIds.IsInvokePatternAvailableProperty)) props.Actions.Add("invoke");
        if (HasPattern(el, UiaIds.IsValuePatternAvailableProperty)) props.Actions.Add("setValue");
        if (HasPattern(el, UiaIds.IsTogglePatternAvailableProperty)) props.Actions.Add("toggle");
        if (HasPattern(el, UiaIds.IsSelectionItemPatternAvailableProperty)) props.Actions.Add("select");
        if (HasPattern(el, UiaIds.IsExpandCollapsePatternAvailableProperty)) props.Actions.Add("expand");
        if (HasPattern(el, UiaIds.IsScrollItemPatternAvailableProperty)) props.Actions.Add("scrollIntoView");
        if (HasPattern(el, UiaIds.IsScrollPatternAvailableProperty)) props.Actions.Add("scroll");
        if (HasPattern(el, UiaIds.IsWindowPatternAvailableProperty)) props.Actions.Add("window");
        if (HasPattern(el, UiaIds.IsRangeValuePatternAvailableProperty)) props.Actions.Add("setRange");
        if (HasPattern(el, UiaIds.IsLegacyIAccessiblePatternAvailableProperty)) props.Actions.Add("legacy");
        if (props.Rect is { Length: 4 } rr && rr[2] > 0 && rr[3] > 0) props.Actions.Add("click");

        return props;
    }

    private static bool HasPattern(IUIAutomationElement el, int availabilityProp) =>
        TryGetCached(el, availabilityProp, out var v) && v is bool b && b;

    private static bool TryGetCached(IUIAutomationElement el, int propId, out object? value)
    {
        value = null;
        try
        {
            var hr = el.GetCachedPropertyValue(propId, out var v);
            if (hr < 0)
                return false;
            value = v;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static int[]? NormalizeRect(object? rectVariant)
    {
        // bounding rect comes back as a double[4] or object[] in a VARIANT
        switch (rectVariant)
        {
            case double[] d when d.Length == 4:
                return [(int)d[0], (int)d[1], (int)d[2], (int)d[3]];
            case object[] o when o.Length == 4:
                try { return [Convert.ToInt32(o[0]), Convert.ToInt32(o[1]), Convert.ToInt32(o[2]), Convert.ToInt32(o[3])]; }
                catch { return null; }
            default:
                return null;
        }
    }

    private static string? Truncate(string? s, int max)
    {
        if (string.IsNullOrEmpty(s)) return null;
        return s.Length <= max ? s : s[..max] + "â€¦";
    }

    private static string? EmptyToNull(string? s) => string.IsNullOrEmpty(s) ? null : s;

    internal static void Hr(int hr, string what)
    {
        if (hr < 0)
            throw new UiaComException(hr, what);
    }
}

public sealed class SnapshotOptions
{
    public int Depth { get; init; } = 50;
    public int MaxNodes { get; init; } = 800;
    public bool FullFidelity { get; init; }
    public bool IncludeOffscreen { get; init; }
}

public sealed class UiaComException(int hresult, string operation)
    : Exception($"{operation} failed: 0x{hresult:X8} ({Describe(hresult)})")
{
    public int HResult { get; } = hresult;

    public static string Describe(int hr) => hr switch
    {
        UiaIds.UIA_E_ELEMENTNOTAVAILABLE => "element no longer available",
        UiaIds.UIA_E_ELEMENTNOTENABLED => "element not enabled",
        UiaIds.UIA_E_NOCLICKABLEPOINT => "no clickable point",
        UiaIds.UIA_E_NOTSUPPORTED => "operation not supported",
        UiaIds.UIA_E_TIMEOUT => "operation timed out",
        _ => "COM error",
    };
}
