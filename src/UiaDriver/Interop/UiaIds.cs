// UIA constants, verified against uiautomationclient.h / uiautomationcoreapi.h.

namespace UiaDriver.Interop;

public static class UiaIds
{
    public static readonly Guid CLSID_CUIAutomation = new("ff48dba4-60ef-4201-aa87-54103eef594e");

    // pattern ids
    public const int InvokePattern = 10000;
    public const int SelectionPattern = 10001;
    public const int ValuePattern = 10002;
    public const int RangeValuePattern = 10003;
    public const int ScrollPattern = 10004;
    public const int ExpandCollapsePattern = 10005;
    public const int WindowPattern = 10009;
    public const int SelectionItemPattern = 10010;
    public const int TextPattern = 10014;
    public const int TogglePattern = 10015;
    public const int TransformPattern = 10016;
    public const int ScrollItemPattern = 10017;
    public const int LegacyIAccessiblePattern = 10018;

    // event ids
    public const int StructureChangedEvent = 20002;
    public const int MenuOpenedEvent = 20003;
    public const int AutomationPropertyChangedEvent = 20004;
    public const int AutomationFocusChangedEvent = 20005;
    public const int MenuClosedEvent = 20007;
    public const int InvokeInvokedEvent = 20009;
    public const int WindowOpenedEvent = 20016;
    public const int WindowClosedEvent = 20017;

    // property ids
    public const int RuntimeIdProperty = 30000;
    public const int BoundingRectangleProperty = 30001;
    public const int ProcessIdProperty = 30002;
    public const int ControlTypeProperty = 30003;
    public const int LocalizedControlTypeProperty = 30004;
    public const int NameProperty = 30005;
    public const int AcceleratorKeyProperty = 30006;
    public const int AccessKeyProperty = 30007;
    public const int HasKeyboardFocusProperty = 30008;
    public const int IsKeyboardFocusableProperty = 30009;
    public const int IsEnabledProperty = 30010;
    public const int AutomationIdProperty = 30011;
    public const int ClassNameProperty = 30012;
    public const int HelpTextProperty = 30013;
    public const int IsControlElementProperty = 30016;
    public const int IsContentElementProperty = 30017;
    public const int IsPasswordProperty = 30019;
    public const int NativeWindowHandleProperty = 30020;
    public const int ItemTypeProperty = 30021;
    public const int IsOffscreenProperty = 30022;
    public const int FrameworkIdProperty = 30024;

    // pattern-availability property ids
    public const int IsInvokePatternAvailableProperty = 30031;
    public const int IsRangeValuePatternAvailableProperty = 30033;
    public const int IsScrollPatternAvailableProperty = 30034;
    public const int IsScrollItemPatternAvailableProperty = 30035;
    public const int IsSelectionItemPatternAvailableProperty = 30036;
    public const int IsExpandCollapsePatternAvailableProperty = 30028;
    public const int IsTextPatternAvailableProperty = 30040;
    public const int IsTogglePatternAvailableProperty = 30041;
    public const int IsValuePatternAvailableProperty = 30043;
    public const int IsWindowPatternAvailableProperty = 30044;
    public const int IsLegacyIAccessiblePatternAvailableProperty = 30090;

    // pattern-specific property ids (for property-change waits)
    public const int ValueValueProperty = 30045;
    public const int ValueIsReadOnlyProperty = 30046;
    public const int RangeValueValueProperty = 30047;
    public const int ToggleToggleStateProperty = 30086;
    public const int ExpandCollapseExpandCollapseStateProperty = 30070;
    public const int WindowWindowVisualStateProperty = 30076;
    public const int WindowWindowInteractionStateProperty = 30077;
    public const int SelectionItemIsSelectedProperty = 30079;

    // error hresults
    public const int UIA_E_ELEMENTNOTAVAILABLE = unchecked((int)0x80040201);
    public const int UIA_E_ELEMENTNOTENABLED = unchecked((int)0x80040200);
    public const int UIA_E_NOCLICKABLEPOINT = unchecked((int)0x80040202);
    public const int UIA_E_NOTSUPPORTED = unchecked((int)0x80040204);
    public const int UIA_E_TIMEOUT = unchecked((int)0x80131505);

    public static readonly IReadOnlyDictionary<int, string> ControlTypeNames = new Dictionary<int, string>
    {
        [50000] = "button",
        [50001] = "calendar",
        [50002] = "checkBox",
        [50003] = "comboBox",
        [50004] = "edit",
        [50005] = "hyperlink",
        [50006] = "image",
        [50007] = "listItem",
        [50008] = "list",
        [50009] = "menu",
        [50010] = "menuBar",
        [50011] = "menuItem",
        [50012] = "progressBar",
        [50013] = "radioButton",
        [50014] = "scrollBar",
        [50015] = "slider",
        [50016] = "spinner",
        [50017] = "statusBar",
        [50018] = "tab",
        [50019] = "tabItem",
        [50020] = "text",
        [50021] = "toolBar",
        [50022] = "toolTip",
        [50023] = "tree",
        [50024] = "treeItem",
        [50025] = "custom",
        [50026] = "group",
        [50027] = "thumb",
        [50028] = "dataGrid",
        [50029] = "dataItem",
        [50030] = "document",
        [50031] = "splitButton",
        [50032] = "window",
        [50033] = "pane",
        [50034] = "header",
        [50035] = "headerItem",
        [50036] = "table",
        [50037] = "titleBar",
        [50038] = "separator",
        [50039] = "semanticZoom",
        [50040] = "appBar",
    };

    public static readonly IReadOnlyDictionary<string, int> PropertyIdsByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
    {
        ["name"] = NameProperty,
        ["controlType"] = ControlTypeProperty,
        ["automationId"] = AutomationIdProperty,
        ["className"] = ClassNameProperty,
        ["isEnabled"] = IsEnabledProperty,
        ["isOffscreen"] = IsOffscreenProperty,
        ["hasKeyboardFocus"] = HasKeyboardFocusProperty,
        ["isKeyboardFocusable"] = IsKeyboardFocusableProperty,
        ["value"] = ValueValueProperty,
        ["toggleState"] = ToggleToggleStateProperty,
        ["expandCollapseState"] = ExpandCollapseExpandCollapseStateProperty,
        ["windowVisualState"] = WindowWindowVisualStateProperty,
        ["isSelected"] = SelectionItemIsSelectedProperty,
        ["boundingRectangle"] = BoundingRectangleProperty,
        ["helpText"] = HelpTextProperty,
        ["itemType"] = ItemTypeProperty,
    };
}
