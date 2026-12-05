using UiaDriver.Interop;
using UiaDriver.Protocol;

namespace UiaDriver.Uia;

/// <summary>
/// Resolves ElementSelectors against the live tree. Used by the selector escape hatch,
/// the wait engine, and disambiguation. Runs on the UIA thread.
/// </summary>
public static class ElementFinder
{
    /// <summary>
    /// Find elements matching a selector under root. Returns up to maxResults.
    /// Name matching: exact on 'name', substring on 'nameContains'; ordinal ignore-case for convenience.
    /// UIA's own condition system only supports exact match — contains-matching requires walking,
    /// which we do with a lightweight cache request for speed.
    /// </summary>
    public static List<IUIAutomationElement> Find(
        IUIAutomation uia, IUIAutomationElement root, ElementSelector sel, int maxResults = 10)
    {
        var results = new List<IUIAutomationElement>();

        // fast path: exact UIA conditions when we don't need substring matching
        if (sel.NameContains == null)
        {
            var condition = BuildExactCondition(uia, sel);
            if (condition != null)
            {
                root.FindAll(TreeScope.Descendants, condition, out var arr);
                if (arr != null)
                {
                    arr.get_Length(out int len);
                    for (int i = 0; i < len && results.Count < maxResults; i++)
                    {
                        if (arr.GetElement(i, out var el) >= 0 && el != null)
                            results.Add(el);
                    }
                }
                return ApplyIndex(results, sel);
            }
        }

        // slow path: walk with a shallow cache and evaluate managed-side
        uia.CreateCacheRequest(out var req);
        req.AddProperty(UiaIds.NameProperty);
        req.AddProperty(UiaIds.ControlTypeProperty);
        req.AddProperty(UiaIds.AutomationIdProperty);
        req.AddProperty(UiaIds.ClassNameProperty);
        req.put_TreeScope(TreeScope.Subtree);

        var rootHr = root.BuildUpdatedCache(req, out var cached);
        if (rootHr < 0 || cached == null)
            return results;

        WalkMatch(cached, sel, results, maxResults);
        return ApplyIndex(results, sel);
    }

    private static List<IUIAutomationElement> ApplyIndex(List<IUIAutomationElement> results, ElementSelector sel)
    {
        if (sel.Index is { } idx)
        {
            if (idx < 0 || idx >= results.Count)
                return [];
            return [results[idx]];
        }
        return results;
    }

    private static void WalkMatch(IUIAutomationElement el, ElementSelector sel, List<IUIAutomationElement> results, int max)
    {
        if (results.Count >= max)
            return;
        if (MatchesCached(el, sel))
            results.Add(el);

        el.GetCachedChildren(out var kids);
        if (kids == null)
            return;
        kids.get_Length(out int len);
        for (int i = 0; i < len && results.Count < max; i++)
        {
            if (kids.GetElement(i, out var child) >= 0 && child != null)
                WalkMatch(child, sel, results, max);
        }
    }

    private static bool MatchesCached(IUIAutomationElement el, ElementSelector sel)
    {
        if (sel.Name != null && !(GetCachedString(el, UiaIds.NameProperty)?.Equals(sel.Name, StringComparison.OrdinalIgnoreCase) ?? false))
            return false;
        if (sel.NameContains != null && !(GetCachedString(el, UiaIds.NameProperty)?.Contains(sel.NameContains, StringComparison.OrdinalIgnoreCase) ?? false))
            return false;
        if (sel.AutomationId != null && !(GetCachedString(el, UiaIds.AutomationIdProperty)?.Equals(sel.AutomationId, StringComparison.Ordinal) ?? false))
            return false;
        if (sel.ClassName != null && !(GetCachedString(el, UiaIds.ClassNameProperty)?.Equals(sel.ClassName, StringComparison.Ordinal) ?? false))
            return false;
        if (sel.Role != null)
        {
            el.GetCachedPropertyValue(UiaIds.ControlTypeProperty, out var ct);
            if (ct is not int cti || !UiaIds.ControlTypeNames.TryGetValue(cti, out var roleName) ||
                !roleName.Equals(sel.Role, StringComparison.OrdinalIgnoreCase))
                return false;
        }
        // a selector with only 'index' matches anything — but require at least one criterion
        return sel.Name != null || sel.NameContains != null || sel.AutomationId != null ||
               sel.ClassName != null || sel.Role != null;
    }

    private static string? GetCachedString(IUIAutomationElement el, int prop)
    {
        try
        {
            return el.GetCachedPropertyValue(prop, out var v) >= 0 ? v as string : null;
        }
        catch
        {
            return null;
        }
    }

    private static IUIAutomationCondition? BuildExactCondition(IUIAutomation uia, ElementSelector sel)
    {
        var conditions = new List<IUIAutomationCondition>();

        if (sel.Name != null)
        {
            if (uia.CreatePropertyCondition(UiaIds.NameProperty, sel.Name, out var c) >= 0)
                conditions.Add(c);
        }
        if (sel.AutomationId != null)
        {
            if (uia.CreatePropertyCondition(UiaIds.AutomationIdProperty, sel.AutomationId, out var c) >= 0)
                conditions.Add(c);
        }
        if (sel.ClassName != null)
        {
            if (uia.CreatePropertyCondition(UiaIds.ClassNameProperty, sel.ClassName, out var c) >= 0)
                conditions.Add(c);
        }
        if (sel.Role != null)
        {
            var ct = UiaIds.ControlTypeNames.FirstOrDefault(kv => kv.Value.Equals(sel.Role, StringComparison.OrdinalIgnoreCase)).Key;
            if (ct != 0 && uia.CreatePropertyCondition(UiaIds.ControlTypeProperty, ct, out var c) >= 0)
                conditions.Add(c);
        }

        if (conditions.Count == 0)
            return null;
        if (conditions.Count == 1)
            return conditions[0];
        if (uia.CreateAndConditionFromNativeArray(conditions.ToArray(), conditions.Count, out var and) >= 0)
            return and;
        return null;
    }
}
