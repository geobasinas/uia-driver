// UIA COM interop. Interface vtable order transcribed verbatim from the Windows SDK
// uiautomationclient.h (verified against the mingw-w64 mirror of the WIDL-generated header).
// Do NOT reorder, add, or remove methods: vtable slots are positional, and a wrong order
// means silent memory corruption, not a compile error.

using System.Runtime.InteropServices;

namespace UiaDriver.Interop;

[StructLayout(LayoutKind.Sequential)]
public struct RECT
{
    public int Left;
    public int Top;
    public int Right;
    public int Bottom;
}

[StructLayout(LayoutKind.Sequential)]
public struct POINT
{
    public int X;
    public int Y;
}

public enum TreeScope
{
    Element = 1,
    Children = 2,
    Descendants = 4,
    Parent = 8,
    Ancestors = 16,
    Subtree = Element | Children | Descendants,
}

public enum AutomationElementMode
{
    None = 0,
    Full = 1,
}

public enum ToggleState
{
    Off = 0,
    On = 1,
    Indeterminate = 2,
}

public enum ExpandCollapseState
{
    Collapsed = 0,
    Expanded = 1,
    PartiallyExpanded = 2,
    LeafNode = 3,
}

public enum StructureChangeType
{
    ChildAdded = 0,
    ChildRemoved = 1,
    ChildrenInvalidated = 2,
    ChildrenBulkAdded = 3,
    ChildrenBulkRemoved = 4,
    ChildrenReordered = 5,
}

public enum WindowVisualState
{
    Normal = 0,
    Maximized = 1,
    Minimized = 2,
}

public enum ScrollAmount
{
    LargeDecrement = 0,
    SmallDecrement = 1,
    NoAmount = 2,
    LargeIncrement = 3,
    SmallIncrement = 4,
}

[ComImport]
[Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IUIAutomation
{
    [PreserveSig] int CompareElements(IUIAutomationElement el1, IUIAutomationElement el2, out int areSame);
    [PreserveSig] int CompareRuntimeIds(IntPtr runtimeId1, IntPtr runtimeId2, out int areSame);
    [PreserveSig] int GetRootElement(out IUIAutomationElement root);
    [PreserveSig] int ElementFromHandle(IntPtr hwnd, out IUIAutomationElement element);
    [PreserveSig] int ElementFromPoint(POINT pt, out IUIAutomationElement element);
    [PreserveSig] int GetFocusedElement(out IUIAutomationElement element);
    [PreserveSig] int GetRootElementBuildCache(IUIAutomationCacheRequest cacheRequest, out IUIAutomationElement root);
    [PreserveSig] int ElementFromHandleBuildCache(IntPtr hwnd, IUIAutomationCacheRequest cacheRequest, out IUIAutomationElement element);
    [PreserveSig] int ElementFromPointBuildCache(POINT pt, IUIAutomationCacheRequest cacheRequest, out IUIAutomationElement element);
    [PreserveSig] int GetFocusedElementBuildCache(IUIAutomationCacheRequest cacheRequest, out IUIAutomationElement element);
    [PreserveSig] int CreateTreeWalker(out IUIAutomationTreeWalker walker);
    [PreserveSig] int get_ControlViewWalker(out IUIAutomationTreeWalker walker);
    [PreserveSig] int get_ContentViewWalker(out IUIAutomationTreeWalker walker);
    [PreserveSig] int get_RawViewWalker(out IUIAutomationTreeWalker walker);
    [PreserveSig] int get_RawViewCondition(out IUIAutomationCondition condition);
    [PreserveSig] int get_ControlViewCondition(out IUIAutomationCondition condition);
    [PreserveSig] int get_ContentViewCondition(out IUIAutomationCondition condition);
    [PreserveSig] int CreateCacheRequest(out IUIAutomationCacheRequest cacheRequest);
    [PreserveSig] int CreateTrueCondition(out IUIAutomationCondition newCondition);
    [PreserveSig] int CreateFalseCondition(out IUIAutomationCondition newCondition);
    [PreserveSig] int CreatePropertyCondition(int propertyId, [MarshalAs(UnmanagedType.Struct)] object value, out IUIAutomationCondition newCondition);
    [PreserveSig] int CreatePropertyConditionEx(int propertyId, [MarshalAs(UnmanagedType.Struct)] object value, int flags, out IUIAutomationCondition newCondition);
    [PreserveSig] int CreateAndCondition(IUIAutomationCondition condition1, IUIAutomationCondition condition2, out IUIAutomationCondition newCondition);
    [PreserveSig] int CreateAndConditionFromArray(IntPtr conditions, out IUIAutomationCondition newCondition);
    [PreserveSig] int CreateAndConditionFromNativeArray([In] IUIAutomationCondition[] conditions, int conditionCount, out IUIAutomationCondition newCondition);
    [PreserveSig] int CreateOrCondition(IUIAutomationCondition condition1, IUIAutomationCondition condition2, out IUIAutomationCondition newCondition);
    [PreserveSig] int CreateOrConditionFromArray(IntPtr conditions, out IUIAutomationCondition newCondition);
    [PreserveSig] int CreateOrConditionFromNativeArray([In] IUIAutomationCondition[] conditions, int conditionCount, out IUIAutomationCondition newCondition);
    [PreserveSig] int CreateNotCondition(IUIAutomationCondition condition, out IUIAutomationCondition newCondition);
    [PreserveSig] int AddAutomationEventHandler(int eventId, IUIAutomationElement element, TreeScope scope, IUIAutomationCacheRequest? cacheRequest, IUIAutomationEventHandler handler);
    [PreserveSig] int RemoveAutomationEventHandler(int eventId, IUIAutomationElement element, IUIAutomationEventHandler handler);
    [PreserveSig] int AddPropertyChangedEventHandlerNativeArray(IUIAutomationElement element, TreeScope scope, IUIAutomationCacheRequest? cacheRequest, IUIAutomationPropertyChangedEventHandler handler, [In] int[] propertyArray, int propertyCount);
    [PreserveSig] int AddPropertyChangedEventHandler(IUIAutomationElement element, TreeScope scope, IUIAutomationCacheRequest? cacheRequest, IUIAutomationPropertyChangedEventHandler handler, IntPtr propertyArray);
    [PreserveSig] int RemovePropertyChangedEventHandler(IUIAutomationElement element, IUIAutomationPropertyChangedEventHandler handler);
    [PreserveSig] int AddStructureChangedEventHandler(IUIAutomationElement element, TreeScope scope, IUIAutomationCacheRequest? cacheRequest, IUIAutomationStructureChangedEventHandler handler);
    [PreserveSig] int RemoveStructureChangedEventHandler(IUIAutomationElement element, IUIAutomationStructureChangedEventHandler handler);
    [PreserveSig] int AddFocusChangedEventHandler(IUIAutomationCacheRequest? cacheRequest, IUIAutomationFocusChangedEventHandler handler);
    [PreserveSig] int RemoveFocusChangedEventHandler(IUIAutomationFocusChangedEventHandler handler);
    [PreserveSig] int RemoveAllEventHandlers();
    [PreserveSig] int IntNativeArrayToSafeArray([In] int[] array, int arrayCount, out IntPtr safeArray);
    [PreserveSig] int IntSafeArrayToNativeArray(IntPtr intArray, out IntPtr array, out int arrayCount);
    [PreserveSig] int RectToVariant(RECT rc, [MarshalAs(UnmanagedType.Struct)] out object var);
    [PreserveSig] int VariantToRect([MarshalAs(UnmanagedType.Struct)] object var, out RECT rc);
    [PreserveSig] int SafeArrayToRectNativeArray(IntPtr rects, out IntPtr rectArray, out int rectArrayCount);
    [PreserveSig] int CreateProxyFactoryEntry(IntPtr factory, out IntPtr factoryEntry);
    [PreserveSig] int get_ProxyFactoryMapping(out IntPtr proxyFactoryMapping);
    [PreserveSig] int GetPropertyProgrammaticName(int property, [MarshalAs(UnmanagedType.BStr)] out string name);
    [PreserveSig] int GetPatternProgrammaticName(int pattern, [MarshalAs(UnmanagedType.BStr)] out string name);
    [PreserveSig] int PollForPotentialSupportedPatterns(IUIAutomationElement element, out IntPtr patternIds, out IntPtr patternNames);
    [PreserveSig] int PollForPotentialSupportedProperties(IUIAutomationElement element, out IntPtr propertyIds, out IntPtr propertyNames);
    [PreserveSig] int CheckNotSupported([MarshalAs(UnmanagedType.Struct)] object value, out int isNotSupported);
    [PreserveSig] int get_ReservedNotSupportedValue([MarshalAs(UnmanagedType.Struct)] out object notSupportedValue);
    [PreserveSig] int get_ReservedMixedAttributeValue([MarshalAs(UnmanagedType.Struct)] out object mixedAttributeValue);
    [PreserveSig] int ElementFromIAccessible(IntPtr accessible, int childId, out IUIAutomationElement element);
    [PreserveSig] int ElementFromIAccessibleBuildCache(IntPtr accessible, int childId, IUIAutomationCacheRequest cacheRequest, out IUIAutomationElement element);
}

[ComImport]
[Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IUIAutomationElement
{
    [PreserveSig] int SetFocus();
    [PreserveSig] int GetRuntimeId(out IntPtr runtimeId);
    [PreserveSig] int FindFirst(TreeScope scope, IUIAutomationCondition condition, out IUIAutomationElement? found);
    [PreserveSig] int FindAll(TreeScope scope, IUIAutomationCondition condition, out IUIAutomationElementArray? found);
    [PreserveSig] int FindFirstBuildCache(TreeScope scope, IUIAutomationCondition condition, IUIAutomationCacheRequest cacheRequest, out IUIAutomationElement? found);
    [PreserveSig] int FindAllBuildCache(TreeScope scope, IUIAutomationCondition condition, IUIAutomationCacheRequest cacheRequest, out IUIAutomationElementArray? found);
    [PreserveSig] int BuildUpdatedCache(IUIAutomationCacheRequest cacheRequest, out IUIAutomationElement updatedElement);
    [PreserveSig] int GetCurrentPropertyValue(int propertyId, [MarshalAs(UnmanagedType.Struct)] out object? retVal);
    [PreserveSig] int GetCurrentPropertyValueEx(int propertyId, int ignoreDefaultValue, [MarshalAs(UnmanagedType.Struct)] out object? retVal);
    [PreserveSig] int GetCachedPropertyValue(int propertyId, [MarshalAs(UnmanagedType.Struct)] out object? retVal);
    [PreserveSig] int GetCachedPropertyValueEx(int propertyId, int ignoreDefaultValue, [MarshalAs(UnmanagedType.Struct)] out object? retVal);
    [PreserveSig] int GetCurrentPatternAs(int patternId, ref Guid riid, out IntPtr patternObject);
    [PreserveSig] int GetCachedPatternAs(int patternId, ref Guid riid, out IntPtr patternObject);
    [PreserveSig] int GetCurrentPattern(int patternId, [MarshalAs(UnmanagedType.IUnknown)] out object? patternObject);
    [PreserveSig] int GetCachedPattern(int patternId, [MarshalAs(UnmanagedType.IUnknown)] out object? patternObject);
    [PreserveSig] int GetCachedParent(out IUIAutomationElement? parent);
    [PreserveSig] int GetCachedChildren(out IUIAutomationElementArray? children);
    [PreserveSig] int get_CurrentProcessId(out int retVal);
    [PreserveSig] int get_CurrentControlType(out int retVal);
    [PreserveSig] int get_CurrentLocalizedControlType([MarshalAs(UnmanagedType.BStr)] out string? retVal);
    [PreserveSig] int get_CurrentName([MarshalAs(UnmanagedType.BStr)] out string? retVal);
    [PreserveSig] int get_CurrentAcceleratorKey([MarshalAs(UnmanagedType.BStr)] out string? retVal);
    [PreserveSig] int get_CurrentAccessKey([MarshalAs(UnmanagedType.BStr)] out string? retVal);
    [PreserveSig] int get_CurrentHasKeyboardFocus(out int retVal);
    [PreserveSig] int get_CurrentIsKeyboardFocusable(out int retVal);
    [PreserveSig] int get_CurrentIsEnabled(out int retVal);
    [PreserveSig] int get_CurrentAutomationId([MarshalAs(UnmanagedType.BStr)] out string? retVal);
    [PreserveSig] int get_CurrentClassName([MarshalAs(UnmanagedType.BStr)] out string? retVal);
    [PreserveSig] int get_CurrentHelpText([MarshalAs(UnmanagedType.BStr)] out string? retVal);
    [PreserveSig] int get_CurrentCulture(out int retVal);
    [PreserveSig] int get_CurrentIsControlElement(out int retVal);
    [PreserveSig] int get_CurrentIsContentElement(out int retVal);
    [PreserveSig] int get_CurrentIsPassword(out int retVal);
    [PreserveSig] int get_CurrentNativeWindowHandle(out IntPtr retVal);
    [PreserveSig] int get_CurrentItemType([MarshalAs(UnmanagedType.BStr)] out string? retVal);
    [PreserveSig] int get_CurrentIsOffscreen(out int retVal);
    [PreserveSig] int get_CurrentOrientation(out int retVal);
    [PreserveSig] int get_CurrentFrameworkId([MarshalAs(UnmanagedType.BStr)] out string? retVal);
    [PreserveSig] int get_CurrentIsRequiredForForm(out int retVal);
    [PreserveSig] int get_CurrentItemStatus([MarshalAs(UnmanagedType.BStr)] out string? retVal);
    [PreserveSig] int get_CurrentBoundingRectangle(out RECT retVal);
    [PreserveSig] int get_CurrentLabeledBy(out IUIAutomationElement? retVal);
    [PreserveSig] int get_CurrentAriaRole([MarshalAs(UnmanagedType.BStr)] out string? retVal);
    [PreserveSig] int get_CurrentAriaProperties([MarshalAs(UnmanagedType.BStr)] out string? retVal);
    [PreserveSig] int get_CurrentIsDataValidForForm(out int retVal);
    [PreserveSig] int get_CurrentControllerFor(out IUIAutomationElementArray? retVal);
    [PreserveSig] int get_CurrentDescribedBy(out IUIAutomationElementArray? retVal);
    [PreserveSig] int get_CurrentFlowsTo(out IUIAutomationElementArray? retVal);
    [PreserveSig] int get_CurrentProviderDescription([MarshalAs(UnmanagedType.BStr)] out string? retVal);
    [PreserveSig] int get_CachedProcessId(out int retVal);
    [PreserveSig] int get_CachedControlType(out int retVal);
    [PreserveSig] int get_CachedLocalizedControlType([MarshalAs(UnmanagedType.BStr)] out string? retVal);
    [PreserveSig] int get_CachedName([MarshalAs(UnmanagedType.BStr)] out string? retVal);
    [PreserveSig] int get_CachedAcceleratorKey([MarshalAs(UnmanagedType.BStr)] out string? retVal);
    [PreserveSig] int get_CachedAccessKey([MarshalAs(UnmanagedType.BStr)] out string? retVal);
    [PreserveSig] int get_CachedHasKeyboardFocus(out int retVal);
    [PreserveSig] int get_CachedIsKeyboardFocusable(out int retVal);
    [PreserveSig] int get_CachedIsEnabled(out int retVal);
    [PreserveSig] int get_CachedAutomationId([MarshalAs(UnmanagedType.BStr)] out string? retVal);
    [PreserveSig] int get_CachedClassName([MarshalAs(UnmanagedType.BStr)] out string? retVal);
    [PreserveSig] int get_CachedHelpText([MarshalAs(UnmanagedType.BStr)] out string? retVal);
    [PreserveSig] int get_CachedCulture(out int retVal);
    [PreserveSig] int get_CachedIsControlElement(out int retVal);
    [PreserveSig] int get_CachedIsContentElement(out int retVal);
    [PreserveSig] int get_CachedIsPassword(out int retVal);
    [PreserveSig] int get_CachedNativeWindowHandle(out IntPtr retVal);
    [PreserveSig] int get_CachedItemType([MarshalAs(UnmanagedType.BStr)] out string? retVal);
    [PreserveSig] int get_CachedIsOffscreen(out int retVal);
    [PreserveSig] int get_CachedOrientation(out int retVal);
    [PreserveSig] int get_CachedFrameworkId([MarshalAs(UnmanagedType.BStr)] out string? retVal);
    [PreserveSig] int get_CachedIsRequiredForForm(out int retVal);
    [PreserveSig] int get_CachedItemStatus([MarshalAs(UnmanagedType.BStr)] out string? retVal);
    [PreserveSig] int get_CachedBoundingRectangle(out RECT retVal);
    [PreserveSig] int get_CachedLabeledBy(out IUIAutomationElement? retVal);
    [PreserveSig] int get_CachedAriaRole([MarshalAs(UnmanagedType.BStr)] out string? retVal);
    [PreserveSig] int get_CachedAriaProperties([MarshalAs(UnmanagedType.BStr)] out string? retVal);
    [PreserveSig] int get_CachedIsDataValidForForm(out int retVal);
    [PreserveSig] int get_CachedControllerFor(out IUIAutomationElementArray? retVal);
    [PreserveSig] int get_CachedDescribedBy(out IUIAutomationElementArray? retVal);
    [PreserveSig] int get_CachedFlowsTo(out IUIAutomationElementArray? retVal);
    [PreserveSig] int get_CachedProviderDescription([MarshalAs(UnmanagedType.BStr)] out string? retVal);
    [PreserveSig] int GetClickablePoint(out POINT clickable, out int gotClickable);
}

[ComImport]
[Guid("14314595-b4bc-4055-95f2-58f2e42c9855")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IUIAutomationElementArray
{
    [PreserveSig] int get_Length(out int length);
    [PreserveSig] int GetElement(int index, out IUIAutomationElement element);
}

[ComImport]
[Guid("352ffba8-0973-437c-a61f-f64cafd81df9")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IUIAutomationCondition
{
}

[ComImport]
[Guid("4042c624-389c-4afc-a630-9df854a541fc")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IUIAutomationTreeWalker
{
    [PreserveSig] int GetParentElement(IUIAutomationElement element, out IUIAutomationElement? parent);
    [PreserveSig] int GetFirstChildElement(IUIAutomationElement element, out IUIAutomationElement? first);
    [PreserveSig] int GetLastChildElement(IUIAutomationElement element, out IUIAutomationElement? last);
    [PreserveSig] int GetNextSiblingElement(IUIAutomationElement element, out IUIAutomationElement? next);
    [PreserveSig] int GetPreviousSiblingElement(IUIAutomationElement element, out IUIAutomationElement? previous);
    [PreserveSig] int NormalizeElement(IUIAutomationElement element, out IUIAutomationElement normalized);
    [PreserveSig] int GetParentElementBuildCache(IUIAutomationElement element, IUIAutomationCacheRequest cacheRequest, out IUIAutomationElement? parent);
    [PreserveSig] int GetFirstChildElementBuildCache(IUIAutomationElement element, IUIAutomationCacheRequest cacheRequest, out IUIAutomationElement? first);
    [PreserveSig] int GetLastChildElementBuildCache(IUIAutomationElement element, IUIAutomationCacheRequest cacheRequest, out IUIAutomationElement? last);
    [PreserveSig] int GetNextSiblingElementBuildCache(IUIAutomationElement element, IUIAutomationCacheRequest cacheRequest, out IUIAutomationElement? next);
    [PreserveSig] int GetPreviousSiblingElementBuildCache(IUIAutomationElement element, IUIAutomationCacheRequest cacheRequest, out IUIAutomationElement? previous);
    [PreserveSig] int NormalizeElementBuildCache(IUIAutomationElement element, IUIAutomationCacheRequest cacheRequest, out IUIAutomationElement normalized);
    [PreserveSig] int get_Condition(out IUIAutomationCondition condition);
}

[ComImport]
[Guid("b32a92b5-bc25-4078-9c08-d7ee95c48e03")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IUIAutomationCacheRequest
{
    [PreserveSig] int AddProperty(int propertyId);
    [PreserveSig] int AddPattern(int patternId);
    [PreserveSig] int Clone(out IUIAutomationCacheRequest clonedRequest);
    [PreserveSig] int get_TreeScope(out TreeScope scope);
    [PreserveSig] int put_TreeScope(TreeScope scope);
    [PreserveSig] int get_TreeFilter(out IUIAutomationCondition filter);
    [PreserveSig] int put_TreeFilter(IUIAutomationCondition filter);
    [PreserveSig] int get_AutomationElementMode(out AutomationElementMode mode);
    [PreserveSig] int put_AutomationElementMode(AutomationElementMode mode);
}

[ComImport]
[Guid("fb377fbe-8ea6-46d5-9c73-6499642d3059")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IUIAutomationInvokePattern
{
    [PreserveSig] int Invoke();
}

[ComImport]
[Guid("94cf8058-9b8d-4ab9-8bfd-4cd0a33c8c70")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IUIAutomationTogglePattern
{
    [PreserveSig] int Toggle();
    [PreserveSig] int get_CurrentToggleState(out ToggleState retVal);
    [PreserveSig] int get_CachedToggleState(out ToggleState retVal);
}

[ComImport]
[Guid("a94cd8b1-0844-4cd6-9d2d-640537ab39e9")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IUIAutomationValuePattern
{
    [PreserveSig] int SetValue([MarshalAs(UnmanagedType.BStr)] string val);
    [PreserveSig] int get_CurrentValue([MarshalAs(UnmanagedType.BStr)] out string? retVal);
    [PreserveSig] int get_CurrentIsReadOnly(out int retVal);
    [PreserveSig] int get_CachedValue([MarshalAs(UnmanagedType.BStr)] out string? retVal);
    [PreserveSig] int get_CachedIsReadOnly(out int retVal);
}

[ComImport]
[Guid("a8efa66a-0fda-421a-9194-38021f3578ea")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IUIAutomationSelectionItemPattern
{
    [PreserveSig] int Select();
    [PreserveSig] int AddToSelection();
    [PreserveSig] int RemoveFromSelection();
    [PreserveSig] int get_CurrentIsSelected(out int retVal);
    [PreserveSig] int get_CurrentSelectionContainer(out IUIAutomationElement? retVal);
    [PreserveSig] int get_CachedIsSelected(out int retVal);
    [PreserveSig] int get_CachedSelectionContainer(out IUIAutomationElement? retVal);
}

[ComImport]
[Guid("619be086-1f4e-4ee4-bafa-210128738730")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IUIAutomationExpandCollapsePattern
{
    [PreserveSig] int Expand();
    [PreserveSig] int Collapse();
    [PreserveSig] int get_CurrentExpandCollapseState(out ExpandCollapseState retVal);
    [PreserveSig] int get_CachedExpandCollapseState(out ExpandCollapseState retVal);
}

[ComImport]
[Guid("b488300f-d015-4f19-9c29-bb595e3645ef")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IUIAutomationScrollItemPattern
{
    [PreserveSig] int ScrollIntoView();
}

[ComImport]
[Guid("88f4d42a-e881-459d-a77c-73bbbb7e02dc")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IUIAutomationScrollPattern
{
    [PreserveSig] int Scroll(ScrollAmount horizontalAmount, ScrollAmount verticalAmount);
    [PreserveSig] int SetScrollPercent(double horizontalPercent, double verticalPercent);
    [PreserveSig] int get_CurrentHorizontalScrollPercent(out double retVal);
    [PreserveSig] int get_CurrentVerticalScrollPercent(out double retVal);
    [PreserveSig] int get_CurrentHorizontalViewSize(out double retVal);
    [PreserveSig] int get_CurrentVerticalViewSize(out double retVal);
    [PreserveSig] int get_CurrentHorizontallyScrollable(out int retVal);
    [PreserveSig] int get_CurrentVerticallyScrollable(out int retVal);
    [PreserveSig] int get_CachedHorizontalScrollPercent(out double retVal);
    [PreserveSig] int get_CachedVerticalScrollPercent(out double retVal);
    [PreserveSig] int get_CachedHorizontalViewSize(out double retVal);
    [PreserveSig] int get_CachedVerticalViewSize(out double retVal);
    [PreserveSig] int get_CachedHorizontallyScrollable(out int retVal);
    [PreserveSig] int get_CachedVerticallyScrollable(out int retVal);
}

[ComImport]
[Guid("59213f4f-7346-49e5-b120-80555987a148")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IUIAutomationRangeValuePattern
{
    [PreserveSig] int SetValue(double val);
    [PreserveSig] int get_CurrentValue(out double retVal);
    [PreserveSig] int get_CurrentIsReadOnly(out int retVal);
    [PreserveSig] int get_CurrentMaximum(out double retVal);
    [PreserveSig] int get_CurrentMinimum(out double retVal);
    [PreserveSig] int get_CurrentLargeChange(out double retVal);
    [PreserveSig] int get_CurrentSmallChange(out double retVal);
    [PreserveSig] int get_CachedValue(out double retVal);
    [PreserveSig] int get_CachedIsReadOnly(out int retVal);
    [PreserveSig] int get_CachedMaximum(out double retVal);
    [PreserveSig] int get_CachedMinimum(out double retVal);
    [PreserveSig] int get_CachedLargeChange(out double retVal);
    [PreserveSig] int get_CachedSmallChange(out double retVal);
}

[ComImport]
[Guid("0faef453-9208-43ef-bbb2-3b485177864f")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IUIAutomationWindowPattern
{
    [PreserveSig] int Close();
    [PreserveSig] int WaitForInputIdle(int milliseconds, out int success);
    [PreserveSig] int SetWindowVisualState(WindowVisualState state);
    [PreserveSig] int get_CurrentCanMaximize(out int retVal);
    [PreserveSig] int get_CurrentCanMinimize(out int retVal);
    [PreserveSig] int get_CurrentIsModal(out int retVal);
    [PreserveSig] int get_CurrentIsTopmost(out int retVal);
    [PreserveSig] int get_CurrentWindowVisualState(out WindowVisualState retVal);
    [PreserveSig] int get_CurrentWindowInteractionState(out int retVal);
    [PreserveSig] int get_CachedCanMaximize(out int retVal);
    [PreserveSig] int get_CachedCanMinimize(out int retVal);
    [PreserveSig] int get_CachedIsModal(out int retVal);
    [PreserveSig] int get_CachedIsTopmost(out int retVal);
    [PreserveSig] int get_CachedWindowVisualState(out WindowVisualState retVal);
    [PreserveSig] int get_CachedWindowInteractionState(out int retVal);
}

[ComImport]
[Guid("828055ad-355b-4435-86d5-3b51c14a9b1b")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IUIAutomationLegacyIAccessiblePattern
{
    [PreserveSig] int Select(int flagsSelect);
    [PreserveSig] int DoDefaultAction();
    [PreserveSig] int SetValue([MarshalAs(UnmanagedType.LPWStr)] string szValue);
    [PreserveSig] int get_CurrentChildId(out int pRetVal);
    [PreserveSig] int get_CurrentName([MarshalAs(UnmanagedType.BStr)] out string? pszName);
    [PreserveSig] int get_CurrentValue([MarshalAs(UnmanagedType.BStr)] out string? pszValue);
    [PreserveSig] int get_CurrentDescription([MarshalAs(UnmanagedType.BStr)] out string? pszDescription);
    [PreserveSig] int get_CurrentRole(out uint pdwRole);
    [PreserveSig] int get_CurrentState(out uint pdwState);
    [PreserveSig] int get_CurrentHelp([MarshalAs(UnmanagedType.BStr)] out string? pszHelp);
    [PreserveSig] int get_CurrentKeyboardShortcut([MarshalAs(UnmanagedType.BStr)] out string? pszKeyboardShortcut);
    [PreserveSig] int GetCurrentSelection(out IUIAutomationElementArray? pvarSelectedChildren);
    [PreserveSig] int get_CurrentDefaultAction([MarshalAs(UnmanagedType.BStr)] out string? pszDefaultAction);
    [PreserveSig] int get_CachedChildId(out int pRetVal);
    [PreserveSig] int get_CachedName([MarshalAs(UnmanagedType.BStr)] out string? pszName);
    [PreserveSig] int get_CachedValue([MarshalAs(UnmanagedType.BStr)] out string? pszValue);
    [PreserveSig] int get_CachedDescription([MarshalAs(UnmanagedType.BStr)] out string? pszDescription);
    [PreserveSig] int get_CachedRole(out uint pdwRole);
    [PreserveSig] int get_CachedState(out uint pdwState);
    [PreserveSig] int get_CachedHelp([MarshalAs(UnmanagedType.BStr)] out string? pszHelp);
    [PreserveSig] int get_CachedKeyboardShortcut([MarshalAs(UnmanagedType.BStr)] out string? pszKeyboardShortcut);
    [PreserveSig] int GetCachedSelection(out IUIAutomationElementArray? pvarSelectedChildren);
    [PreserveSig] int get_CachedDefaultAction([MarshalAs(UnmanagedType.BStr)] out string? pszDefaultAction);
    [PreserveSig] int GetIAccessible(out IntPtr ppAccessible);
}

// ---- event sink interfaces (implemented managed-side, passed to UIA as CCWs) ----

[ComImport]
[Guid("146c3c17-f12e-4e22-8c27-f894b9b79c69")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IUIAutomationEventHandler
{
    [PreserveSig] int HandleAutomationEvent(IUIAutomationElement sender, int eventId);
}

[ComImport]
[Guid("40cd37d4-c756-4b0c-8c6f-bddfeeb13b50")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IUIAutomationPropertyChangedEventHandler
{
    [PreserveSig] int HandlePropertyChangedEvent(IUIAutomationElement sender, int propertyId, [MarshalAs(UnmanagedType.Struct)] object newValue);
}

[ComImport]
[Guid("e81d1b4e-11c5-42f8-9754-e7036c79f054")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IUIAutomationStructureChangedEventHandler
{
    [PreserveSig] int HandleStructureChangedEvent(IUIAutomationElement sender, StructureChangeType changeType, IntPtr runtimeId);
}

[ComImport]
[Guid("c270f6b5-5c69-4290-9745-7a7f97169468")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IUIAutomationFocusChangedEventHandler
{
    [PreserveSig] int HandleFocusChangedEvent(IUIAutomationElement sender);
}
