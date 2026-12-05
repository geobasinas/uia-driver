using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace UiaDriver.Protocol;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    WriteIndented = false)]
[JsonSerializable(typeof(RpcRequest))]
[JsonSerializable(typeof(TargetSpec))]
[JsonSerializable(typeof(WindowInfo))]
[JsonSerializable(typeof(WindowInfo[]))]
[JsonSerializable(typeof(List<WindowInfo>))]
[JsonSerializable(typeof(UiaNode))]
[JsonSerializable(typeof(SnapshotRequest))]
[JsonSerializable(typeof(SnapshotResult))]
[JsonSerializable(typeof(ElementSelector))]
[JsonSerializable(typeof(ActionRequest))]
[JsonSerializable(typeof(ActionResult))]
[JsonSerializable(typeof(TypeTextRequest))]
[JsonSerializable(typeof(KeyChordRequest))]
[JsonSerializable(typeof(ScrollRequest))]
[JsonSerializable(typeof(WaitCondition))]
[JsonSerializable(typeof(WaitRequest))]
[JsonSerializable(typeof(WaitResult))]
[JsonSerializable(typeof(OcrReadRequest))]
[JsonSerializable(typeof(OcrReadResult))]
[JsonSerializable(typeof(OcrBlock))]
[JsonSerializable(typeof(OcrClickRequest))]
[JsonSerializable(typeof(PingResult))]
[JsonSerializable(typeof(SessionInfo))]
[JsonSerializable(typeof(Dictionary<string, object>))]
public partial class WireJsonContext : JsonSerializerContext;

public static class WireJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false,
        // source-gen fast paths first, reflection fallback for anonymous types
        TypeInfoResolver = JsonTypeInfoResolver.Combine(WireJsonContext.Default, new DefaultJsonTypeInfoResolver()),
    };
}
