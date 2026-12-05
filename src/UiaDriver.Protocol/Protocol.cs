using System.Text.Json.Serialization;

namespace UiaDriver.Protocol;

// ---- shared wire types for the uia-driver JSON-RPC API ----

public sealed class TargetSpec
{
    [JsonPropertyName("hwnd")] public long? Hwnd { get; set; }
    [JsonPropertyName("pid")] public int? Pid { get; set; }
    [JsonPropertyName("processName")] public string? ProcessName { get; set; }
    [JsonPropertyName("title")] public string? Title { get; set; }
    [JsonPropertyName("titleContains")] public string? TitleContains { get; set; }
    [JsonPropertyName("session")] public string? Session { get; set; }
}

public sealed class WindowInfo
{
    [JsonPropertyName("hwnd")] public long Hwnd { get; set; }
    [JsonPropertyName("pid")] public int Pid { get; set; }
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("processName")] public string ProcessName { get; set; } = "";
    [JsonPropertyName("rect")] public int[] Rect { get; set; } = [];
    [JsonPropertyName("minimized")] public bool Minimized { get; set; }
}

/// <summary>
/// Compact tree node. Keys are short but decipherable; null/default members are omitted.
/// rect = [x, y, width, height] in screen coordinates.
/// acts = action verbs available on this element (from cached pattern-availability properties).
/// </summary>
public sealed class UiaNode
{
    [JsonPropertyName("id")] public string? Id { get; set; }
    [JsonPropertyName("role")] public string? Role { get; set; }
    [JsonPropertyName("name")] public string? Name { get; set; }
    [JsonPropertyName("aid")] public string? AutomationId { get; set; }
    [JsonPropertyName("rect")] public int[]? Rect { get; set; }
    [JsonPropertyName("en")] public bool? Enabled { get; set; }
    [JsonPropertyName("off")] public bool? Offscreen { get; set; }
    [JsonPropertyName("acts")] public string[]? Actions { get; set; }
    [JsonPropertyName("val")] public string? Value { get; set; }
    [JsonPropertyName("cls")] public string? ClassName { get; set; }
    [JsonPropertyName("kids")] public List<UiaNode>? Children { get; set; }
}

public sealed class SnapshotRequest
{
    [JsonPropertyName("target")] public TargetSpec? Target { get; set; }
    [JsonPropertyName("depth")] public int? Depth { get; set; }
    [JsonPropertyName("maxNodes")] public int? MaxNodes { get; set; }
    [JsonPropertyName("fidelity")] public string? Fidelity { get; set; } // "compact" | "full"
    [JsonPropertyName("includeOffscreen")] public bool? IncludeOffscreen { get; set; }
    [JsonPropertyName("scope")] public string? Scope { get; set; } // element id to use as root
}

public sealed class SnapshotResult
{
    [JsonPropertyName("generation")] public long Generation { get; set; }
    [JsonPropertyName("tree")] public UiaNode? Tree { get; set; }
    [JsonPropertyName("truncated")] public bool Truncated { get; set; }
    [JsonPropertyName("nodeCount")] public int NodeCount { get; set; }
    [JsonPropertyName("elapsedMs")] public long ElapsedMs { get; set; }
}

public sealed class ElementSelector
{
    [JsonPropertyName("name")] public string? Name { get; set; }
    [JsonPropertyName("nameContains")] public string? NameContains { get; set; }
    [JsonPropertyName("role")] public string? Role { get; set; }
    [JsonPropertyName("automationId")] public string? AutomationId { get; set; }
    [JsonPropertyName("className")] public string? ClassName { get; set; }
    [JsonPropertyName("index")] public int? Index { get; set; }
}

public sealed class ActionRequest
{
    [JsonPropertyName("target")] public TargetSpec? Target { get; set; }
    [JsonPropertyName("id")] public string? Id { get; set; }
    [JsonPropertyName("selector")] public ElementSelector? Selector { get; set; }
    [JsonPropertyName("action")] public string Action { get; set; } = "";
    [JsonPropertyName("value")] public string? Value { get; set; }
    [JsonPropertyName("x")] public int? X { get; set; }
    [JsonPropertyName("y")] public int? Y { get; set; }
}

public sealed class ActionResult
{
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("via")] public string? Via { get; set; }
}

public sealed class TypeTextRequest
{
    [JsonPropertyName("target")] public TargetSpec? Target { get; set; }
    [JsonPropertyName("id")] public string? Id { get; set; }
    [JsonPropertyName("text")] public string Text { get; set; } = "";
    [JsonPropertyName("clearFirst")] public bool ClearFirst { get; set; }
}

public sealed class KeyChordRequest
{
    [JsonPropertyName("target")] public TargetSpec? Target { get; set; }
    [JsonPropertyName("chord")] public string Chord { get; set; } = ""; // e.g. "ctrl+s", "alt+f4"
}

public sealed class ScrollRequest
{
    [JsonPropertyName("target")] public TargetSpec? Target { get; set; }
    [JsonPropertyName("id")] public string? Id { get; set; }
    [JsonPropertyName("x")] public int? X { get; set; }
    [JsonPropertyName("y")] public int? Y { get; set; }
    [JsonPropertyName("delta")] public int Delta { get; set; } // wheel units, negative = down
    [JsonPropertyName("horizontal")] public bool Horizontal { get; set; }
}

public sealed class WaitCondition
{
    [JsonPropertyName("type")] public string Type { get; set; } = ""; // exists|notExists|property|windowOpened|windowClosed|settled
    [JsonPropertyName("selector")] public ElementSelector? Selector { get; set; }
    [JsonPropertyName("id")] public string? Id { get; set; }
    [JsonPropertyName("property")] public string? Property { get; set; }
    [JsonPropertyName("op")] public string? Op { get; set; } // equals|contains|ne
    [JsonPropertyName("value")] public string? Value { get; set; }
    [JsonPropertyName("quietMs")] public int? QuietMs { get; set; }
    [JsonPropertyName("titleContains")] public string? TitleContains { get; set; }
}

public sealed class WaitRequest
{
    [JsonPropertyName("target")] public TargetSpec? Target { get; set; }
    [JsonPropertyName("condition")] public WaitCondition Condition { get; set; } = new();
    [JsonPropertyName("timeoutMs")] public int TimeoutMs { get; set; } = 10000;
}

public sealed class WaitResult
{
    [JsonPropertyName("matched")] public bool Matched { get; set; }
    [JsonPropertyName("timedOut")] public bool TimedOut { get; set; }
    [JsonPropertyName("elapsedMs")] public long ElapsedMs { get; set; }
    [JsonPropertyName("elementId")] public string? ElementId { get; set; }
}

public sealed class OcrReadRequest
{
    [JsonPropertyName("target")] public TargetSpec? Target { get; set; }
    [JsonPropertyName("rect")] public int[]? Rect { get; set; } // optional sub-region [x,y,w,h] screen coords
    [JsonPropertyName("language")] public string? Language { get; set; }
}

public sealed class OcrBlock
{
    [JsonPropertyName("text")] public string Text { get; set; } = "";
    [JsonPropertyName("rect")] public int[] Rect { get; set; } = [];
    [JsonPropertyName("confidence")] public double Confidence { get; set; }
}

public sealed class OcrReadResult
{
    [JsonPropertyName("blocks")] public List<OcrBlock> Blocks { get; set; } = [];
    [JsonPropertyName("elapsedMs")] public long ElapsedMs { get; set; }
}

public sealed class OcrClickRequest
{
    [JsonPropertyName("target")] public TargetSpec? Target { get; set; }
    [JsonPropertyName("text")] public string Text { get; set; } = "";
    [JsonPropertyName("occurrence")] public int Occurrence { get; set; }
    [JsonPropertyName("language")] public string? Language { get; set; }
    [JsonPropertyName("fuzzy")] public bool Fuzzy { get; set; } = true;
}

public sealed class PingResult
{
    [JsonPropertyName("version")] public string Version { get; set; } = "";
    [JsonPropertyName("pid")] public int Pid { get; set; }
    [JsonPropertyName("elevated")] public bool Elevated { get; set; }
    [JsonPropertyName("uptime")] public double UptimeSeconds { get; set; }
}

public sealed class SessionInfo
{
    [JsonPropertyName("session")] public string Session { get; set; } = "";
    [JsonPropertyName("hwnd")] public long Hwnd { get; set; }
    [JsonPropertyName("pid")] public int Pid { get; set; }
    [JsonPropertyName("title")] public string Title { get; set; } = "";
}

// ---- JSON-RPC framing ----

public sealed class RpcRequest
{
    [JsonPropertyName("jsonrpc")] public string JsonRpc { get; set; } = "2.0";
    [JsonPropertyName("id")] public object? Id { get; set; }
    [JsonPropertyName("method")] public string Method { get; set; } = "";
    [JsonPropertyName("params")] public System.Text.Json.JsonElement? Params { get; set; }
}

public static class RpcErrorCodes
{
    public const int ParseError = -32700;
    public const int InvalidRequest = -32600;
    public const int MethodNotFound = -32601;
    public const int InvalidParams = -32602;
    public const int InternalError = -32603;
    // uia-driver specific, server error range
    public const int TargetNotFound = -32000;
    public const int StaleElement = -32001;
    public const int ElementNotFound = -32002;
    public const int ActionFailed = -32003;
    public const int Unauthorized = -32004;
    public const int OcrFailed = -32005;
    public const int SessionNotFound = -32006;
}
