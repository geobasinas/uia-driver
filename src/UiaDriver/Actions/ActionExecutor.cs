using System.Runtime.InteropServices;
using UiaDriver.Interop;
using UiaDriver.Protocol;
using UiaDriver.Uia;

namespace UiaDriver.Actions;

/// <summary>
/// Executes actions on elements. Prefers semantic UIA patterns (they work on minimized and
/// occluded windows — the core value proposition); falls back to raw input only for actions
/// that are inherently spatial (click at point, OCR hits).
/// All UIA access runs on the dispatcher thread.
/// </summary>
public sealed class ActionExecutor(UiaDispatcher dispatcher)
{
    public Task<ActionResult> ExecuteAsync(IUIAutomationElement element, ActionRequest req, CancellationToken ct = default)
    {
        return dispatcher.RunAsync(uia => ExecuteCore(element, req), ct);
    }

    private ActionResult ExecuteCore(IUIAutomationElement element, ActionRequest req)
    {
        var action = req.Action.ToLowerInvariant();
        try
        {
            return action switch
            {
                "invoke" => Invoke(element),
                "toggle" => Simple(element, UiaIds.TogglePattern, (IUIAutomationTogglePattern p) => p.Toggle(), "toggle"),
                "setvalue" => SetValue(element, req.Value ?? ""),
                "select" => Simple(element, UiaIds.SelectionItemPattern, (IUIAutomationSelectionItemPattern p) => p.Select(), "select"),
                "expand" => Simple(element, UiaIds.ExpandCollapsePattern, (IUIAutomationExpandCollapsePattern p) => p.Expand(), "expand"),
                "collapse" => Simple(element, UiaIds.ExpandCollapsePattern, (IUIAutomationExpandCollapsePattern p) => p.Collapse(), "collapse"),
                "scrollintoview" => Simple(element, UiaIds.ScrollItemPattern, (IUIAutomationScrollItemPattern p) => p.ScrollIntoView(), "scrollIntoView"),
                "focus" => Focus(element),
                "setrange" => SetRange(element, req),
                "click" => ClickCenter(element, req),
                "closewindow" => Simple(element, UiaIds.WindowPattern, (IUIAutomationWindowPattern p) => p.Close(), "closeWindow"),
                "legacyinvoke" => Simple(element, UiaIds.LegacyIAccessiblePattern, (IUIAutomationLegacyIAccessiblePattern p) => p.DoDefaultAction(), "legacyInvoke"),
                _ => throw new ArgumentException($"unknown action '{req.Action}'. Valid: invoke, toggle, setValue, select, expand, collapse, scrollIntoView, focus, setRange, click, closeWindow, legacyInvoke"),
            };
        }
        catch (COMException ex)
        {
            throw new ActionFailedException(req.Action, ex);
        }
    }

    private ActionResult Invoke(IUIAutomationElement element)
    {
        if (TryGetPattern(element, UiaIds.InvokePattern, out IUIAutomationInvokePattern? invoke) && invoke != null)
        {
            Hr(invoke.Invoke(), "Invoke");
            return Ok("invoke");
        }
        // no invoke pattern: legacy default action, then fall back to center click
        if (TryGetPattern(element, UiaIds.LegacyIAccessiblePattern, out IUIAutomationLegacyIAccessiblePattern? legacy) && legacy != null)
        {
            if (legacy.DoDefaultAction() >= 0)
                return Ok("legacyInvoke");
        }
        return ClickCenter(element, new ActionRequest { Action = "click" });
    }

    private ActionResult SetValue(IUIAutomationElement element, string value)
    {
        if (!TryGetPattern(element, UiaIds.ValuePattern, out IUIAutomationValuePattern? vp) || vp == null)
            throw new ActionFailedException("setValue", "element has no ValuePattern; use input.type with focus instead");
        Hr(vp.SetValue(value), "ValuePattern.SetValue");
        return Ok("setValue");
    }

    private ActionResult SetRange(IUIAutomationElement element, ActionRequest req)
    {
        if (!TryGetPattern(element, UiaIds.RangeValuePattern, out IUIAutomationRangeValuePattern? rp) || rp == null)
            throw new ActionFailedException("setRange", "element has no RangeValuePattern");
        if (!double.TryParse(req.Value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var v))
            throw new ArgumentException("setRange requires numeric 'value'");
        Hr(rp.SetValue(v), "RangeValue.SetValue");
        return Ok("setRange");
    }

    private ActionResult Focus(IUIAutomationElement element)
    {
        Hr(element.SetFocus(), "SetFocus");
        return Ok("focus");
    }

    private ActionResult ClickCenter(IUIAutomationElement element, ActionRequest req)
    {
        int x, y;
        if (req.X != null && req.Y != null)
        {
            x = req.X.Value;
            y = req.Y.Value;
        }
        else
        {
            // clickable point first, rect center as fallback
            var hr = element.GetClickablePoint(out var pt, out var got);
            if (hr >= 0 && got != 0)
            {
                x = pt.X;
                y = pt.Y;
            }
            else
            {
                Hr(element.get_CurrentBoundingRectangle(out var r), "BoundingRectangle");
                if (r.Right - r.Left <= 0 || r.Bottom - r.Top <= 0)
                    throw new ActionFailedException("click", "element has no clickable point and an empty bounding rectangle");
                x = r.Left + (r.Right - r.Left) / 2;
                y = r.Top + (r.Bottom - r.Top) / 2;
            }
        }
        Input.Click(x, y);
        return Ok("mouseClick");
    }

    private ActionResult Simple<TPattern>(IUIAutomationElement element, int patternId, Func<TPattern, int> call, string via)
        where TPattern : class
    {
        if (!TryGetPattern(element, patternId, out TPattern? pattern) || pattern == null)
            throw new ActionFailedException(via, $"element does not support the required pattern ({via})");
        Hr(call(pattern), via);
        return Ok(via);
    }

    private static bool TryGetPattern<T>(IUIAutomationElement element, int patternId, out T? pattern) where T : class
    {
        pattern = null;
        var hr = element.GetCurrentPattern(patternId, out var obj);
        if (hr < 0 || obj == null)
            return false;
        pattern = obj as T;
        return pattern != null;
    }

    private static ActionResult Ok(string via) => new() { Ok = true, Via = via };

    private static void Hr(int hr, string what)
    {
        if (hr < 0)
            throw new UiaComException(hr, what);
    }
}

public sealed class ActionFailedException(string action, string detail)
    : Exception($"action '{action}' failed: {detail}")
{
    public ActionFailedException(string action, COMException inner)
        : this(action, $"0x{inner.HResult:X8} ({UiaComException.Describe(inner.HResult)})")
    {
    }
}
