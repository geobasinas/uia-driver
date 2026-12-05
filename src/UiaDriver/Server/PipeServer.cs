using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using UiaDriver.Protocol;
using UiaDriver.Security;

namespace UiaDriver.Server;

/// <summary>
/// Newline-delimited JSON-RPC 2.0 over a named pipe. One message per line, UTF-8, responses
/// ordered per-connection. Pipe is ACL'd to the owning user; clients must additionally
/// authenticate with the token file before any method besides session.hello is accepted.
/// </summary>
public sealed class PipeServer(MethodRouter router, string token)
{
    public const string PipeName = "uia-driver";

    public async Task RunAsync(CancellationToken ct)
    {
        var tasks = new List<Task>();
        while (!ct.IsCancellationRequested)
        {
            var pipe = CreatePipe();
            try
            {
                await pipe.WaitForConnectionAsync(ct);
            }
            catch (OperationCanceledException)
            {
                await pipe.DisposeAsync();
                break;
            }

            var task = HandleClientAsync(pipe, ct);
            tasks.Add(task);
            // reap finished client tasks occasionally so the list doesn't grow forever
            if (tasks.Count > 32)
                tasks.RemoveAll(t => t.IsCompleted);
        }
    }

    private static NamedPipeServerStream CreatePipe()
    {
        return NamedPipeServerStreamAcl.Create(
            PipeName,
            PipeDirection.InOut,
            NamedPipeServerStream.MaxAllowedServerInstances,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous,
            inBufferSize: 64 * 1024,
            outBufferSize: 64 * 1024,
            Auth.BuildPipeSecurity());
    }

    private async Task HandleClientAsync(NamedPipeServerStream pipe, CancellationToken ct)
    {
        var clientId = Guid.NewGuid().ToString("n")[..8];
        try
        {
            using (pipe)
            {
                var reader = new StreamReader(pipe, new UTF8Encoding(false), leaveOpen: true);
                var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };
                var authState = new AuthState();

                while (!ct.IsCancellationRequested && pipe.IsConnected)
                {
                    string? line;
                    try
                    {
                        line = await reader.ReadLineAsync(ct);
                    }
                    catch (Exception)
                    {
                        break;
                    }
                    if (line == null)
                        break;
                    if (line.Length == 0)
                        continue;
                    if (line.Length > 4 * 1024 * 1024)
                    {
                        await WriteError(writer, null, RpcErrorCodes.InvalidRequest, "message too large");
                        continue;
                    }

                    var response = await ProcessLine(line, authState, clientId, ct);
                    if (response != null)
                    {
                        try { await writer.WriteLineAsync(response); }
                        catch (Exception) { break; }
                    }
                }
            }
        }
        catch (Exception)
        {
            // client died mid-conversation — normal, nothing to do
        }
    }

    private async Task<string?> ProcessLine(string line, AuthState authState, string clientId, CancellationToken ct)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(line);
        }
        catch (JsonException)
        {
            return SerializeError(null, RpcErrorCodes.ParseError, "invalid JSON");
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (!root.TryGetProperty("method", out var methodEl) || methodEl.ValueKind != JsonValueKind.String)
                return SerializeError(GetId(root), RpcErrorCodes.InvalidRequest, "missing 'method'");

            var method = methodEl.GetString()!;
            var id = GetId(root);
            JsonElement paramsEl = default;
            var hasParams = root.TryGetProperty("params", out paramsEl);

            // auth gate
            if (!authState.Authenticated)
            {
                if (method != "session.hello")
                    return SerializeError(id, RpcErrorCodes.Unauthorized, "authenticate first: session.hello with {token}");
                var helloToken = hasParams && paramsEl.TryGetProperty("token", out var t) ? t.GetString() : null;
                if (!Auth.Validate(helloToken, token))
                    return SerializeError(id, RpcErrorCodes.Unauthorized, "invalid token");
                authState.Authenticated = true;
                return SerializeResult(id, new { ok = true, version = VersionInfo.Version });
            }

            try
            {
                var result = await router.DispatchAsync(method, hasParams ? paramsEl : null, ct);
                return SerializeResult(id, result);
            }
            catch (RpcException ex)
            {
                return SerializeError(id, ex.Code, ex.Message);
            }
            catch (OperationCanceledException)
            {
                return SerializeError(id, RpcErrorCodes.InternalError, "cancelled");
            }
            catch (Exception ex)
            {
                return SerializeError(id, RpcErrorCodes.InternalError, ex.Message);
            }
        }
    }

    private static object? GetId(JsonElement root)
    {
        if (!root.TryGetProperty("id", out var idEl))
            return null;
        return idEl.ValueKind switch
        {
            JsonValueKind.Number => idEl.GetInt64(),
            JsonValueKind.String => idEl.GetString(),
            _ => null,
        };
    }

    private static string SerializeResult(object? id, object result)
    {
        using var ms = new MemoryStream();
        using (var writer = new Utf8JsonWriter(ms))
        {
            writer.WriteStartObject();
            writer.WriteString("jsonrpc", "2.0");
            WriteId(writer, id);
            writer.WritePropertyName("result");
            JsonSerializer.Serialize(writer, result, result.GetType(), WireJson.Options);
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    private static string SerializeError(object? id, int code, string message)
    {
        using var ms = new MemoryStream();
        using (var writer = new Utf8JsonWriter(ms))
        {
            writer.WriteStartObject();
            writer.WriteString("jsonrpc", "2.0");
            WriteId(writer, id);
            writer.WritePropertyName("error");
            writer.WriteStartObject();
            writer.WriteNumber("code", code);
            writer.WriteString("message", message);
            writer.WriteEndObject();
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    private static void WriteId(Utf8JsonWriter writer, object? id)
    {
        switch (id)
        {
            case long l: writer.WriteNumber("id", l); break;
            case string s: writer.WriteString("id", s); break;
            default: writer.WriteNull("id"); break;
        }
    }

    private static Task WriteError(StreamWriter writer, object? id, int code, string message) =>
        writer.WriteLineAsync(SerializeError(id, code, message));
}

internal sealed class AuthState
{
    public bool Authenticated;
}

public sealed class RpcException(int code, string message) : Exception(message)
{
    public int Code { get; } = code;
}

public static class VersionInfo
{
    public const string Version = "0.1.0";
}
