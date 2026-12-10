using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using UiaDriver.Actions;
using UiaDriver.Security;
using UiaDriver.Server;
using UiaDriver.Sessions;
using UiaDriver.Uia;
using UiaDriver.Waiting;

namespace UiaDriver;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine(Usage);
            return 2;
        }

        var verb = args[0].ToLowerInvariant();
        try
        {
            return verb switch
            {
                "serve" => await Serve(args),
                "install" => Install(),
                "uninstall" => Uninstall(),
                "token" => PrintToken(),
                "version" or "--version" => PrintVersion(),
                "help" or "--help" or "-h" => PrintUsage(),
                // one-shot client verbs talk to the running daemon over the pipe
                _ when ClientVerbs.IsVerb(verb) => await ClientVerbs.Run(verb, args[1..]),
                _ => UnknownVerb(verb),
            };
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 1;
        }
    }

    private static async Task<int> Serve(string[] args)
    {
        // single instance: two daemons on one pipe means clients connect to a random one.
        // a named mutex is the canonical answer — the pipe ACL doesn't stop a second listener.
        using var instanceMutex = new System.Threading.Mutex(initiallyOwned: true, @"Local\uia-driver-single-instance", out bool createdNew);
        if (!createdNew)
        {
            Console.Error.WriteLine("error: another uia-driver daemon is already running. Stop it first.");
            return 1;
        }

        var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };

        var token = Auth.LoadOrCreateToken();

        using var dispatcher = new UiaDispatcher();
        var store = new ElementStore();
        var snapshots = new SnapshotEngine(dispatcher, store);
        var actions = new ActionExecutor(dispatcher);
        var waits = new WaitEngine(dispatcher, store);
        var sessions = new SessionManager();
        var router = new MethodRouter(dispatcher, store, snapshots, actions, waits, sessions);
        var server = new PipeServer(router, token);

        var elevated = new System.Security.Principal.WindowsPrincipal(
            System.Security.Principal.WindowsIdentity.GetCurrent())
            .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);

        Console.WriteLine($"uia-driver {VersionInfo.Version} listening on \\\\.\\pipe\\{PipeServer.PipeName}" +
            (elevated ? " (elevated â€” admin app automation enabled)" : " (not elevated â€” admin apps will reject raw input)"));
        Console.WriteLine($"token file: {Auth.TokenPath}");

        // periodic dead-session sweep
        using var sweepTimer = new Timer(_ => sessions.SweepDead(), null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));

        await server.RunAsync(cts.Token);
        return 0;
    }

    private static int Install()
    {
        var exe = Environment.ProcessPath
            ?? throw new InvalidOperationException("cannot determine exe path");
        // Task Scheduler with highest privileges is the only prompt-free way to autostart elevated.
        // The task triggers at logon of the specific user, keeping the per-session GUI access model intact.
        var user = $"{Environment.UserDomainName}\\{Environment.UserName}";
        var args = new[]
        {
            "/create", "/f",
            "/tn", "uia-driver",
            "/tr", $"\"{exe}\" serve",
            "/sc", "onlogon",
            "/rl", "highest",
            "/ru", user,
        };
        var psi = new ProcessStartInfo("schtasks", string.Join(" ", args))
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        var proc = Process.Start(psi)!;
        proc.WaitForExit();
        Console.Write(proc.StandardOutput.ReadToEnd());
        if (proc.ExitCode != 0)
        {
            Console.Error.Write(proc.StandardError.ReadToEnd());
            throw new InvalidOperationException($"schtasks failed with exit code {proc.ExitCode}; run from an elevated shell");
        }
        Console.WriteLine("installed: uia-driver will start elevated at logon. Start it now with: schtasks /run /tn uia-driver");
        return 0;
    }

    private static int Uninstall()
    {
        var psi = new ProcessStartInfo("schtasks", "/delete /f /tn uia-driver")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        var proc = Process.Start(psi)!;
        proc.WaitForExit();
        Console.Write(proc.StandardOutput.ReadToEnd());
        return proc.ExitCode == 0 ? 0 : 1;
    }

    private static int PrintToken()
    {
        Console.WriteLine(Auth.LoadOrCreateToken());
        return 0;
    }

    private static int PrintVersion()
    {
        Console.WriteLine(VersionInfo.Version);
        return 0;
    }

    private static int PrintUsage()
    {
        Console.WriteLine(Usage);
        return 0;
    }

    private static int UnknownVerb(string verb)
    {
        Console.Error.WriteLine($"unknown verb '{verb}'\n\n{Usage}");
        return 2;
    }

    private const string Usage = """
        uia-driver â€” UIA semantics for AI agents

        daemon:
          serve                     run the daemon in the foreground
          install                   register elevated autostart via Task Scheduler
          uninstall                 remove the autostart task
          token                     print the pipe auth token

        client one-shots (talk to the running daemon):
          ping                      server info
          windows                   list visible top-level windows
          attach <target>           attach a session; target = --pid N | --hwnd 0xH | --process NAME | --title STR | --title-contains STR
          detach <session>
          snapshot <target|session> dump the compact UI tree (flags: --depth N --max-nodes N --full --offscreen --scope eNN)
          find <target> --name X | --name-contains X | --role button | --aid X [--index N]
          action <verb> --id eNN [--value V]     verbs: invoke toggle setValue select expand collapse scrollIntoView focus setRange click closeWindow legacyInvoke
          click <x> <y>
          type <text> [--id eNN] [--clear]
          key <chord>               e.g. ctrl+s, alt+f4
          scroll [--id eNN | x y] [--delta N] [--horizontal]
          wait <target> --type exists|notExists|property|windowClosed|settled [...condition flags] [--timeout MS]
          ocr-read <target>
          ocr-click <target> --text STR [--occurrence N]
          call <method> <json>      raw JSON-RPC escape hatch

        target flags: --pid N | --hwnd 0xH | --process NAME | --title STR | --title-contains STR | --session sN
        """;
}

/// <summary>One-shot CLI client: opens the pipe, authenticates, sends one call, prints the JSON result.</summary>
public static class ClientVerbs
{
    private static readonly HashSet<string> Verbs =
    [
        "ping", "windows", "attach", "detach", "snapshot", "find", "action", "click",
        "type", "key", "scroll", "wait", "ocr-read", "ocr-click", "call",
    ];

    public static bool IsVerb(string verb) => Verbs.Contains(verb);

    public static async Task<int> Run(string verb, string[] args)
    {
        var (method, paramsJson) = BuildCall(verb, args);
        var token = Auth.LoadOrCreateToken();

        using var pipe = new NamedPipeClientStream(".", PipeServer.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        try
        {
            await pipe.ConnectAsync(2000);
        }
        catch (TimeoutException)
        {
            throw new InvalidOperationException("no uia-driver daemon answering on the pipe; start one with 'uia-driver serve'");
        }

        using var reader = new StreamReader(pipe, new UTF8Encoding(false), leaveOpen: true);
        using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };

        // hello handshake
        await writer.WriteLineAsync($"{{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"session.hello\",\"params\":{{\"token\":\"{token}\"}}}}");
        var helloLine = await reader.ReadLineAsync();
        if (helloLine == null || helloLine.Contains("\"error\""))
            throw new InvalidOperationException("auth handshake failed: " + helloLine);

        // actual call
        var paramsPart = paramsJson != null ? $",\"params\":{paramsJson}" : "";
        await writer.WriteLineAsync($"{{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"{method}\"{paramsPart}}}");
        var line = await reader.ReadLineAsync();
        if (line == null)
            throw new InvalidOperationException("server closed the connection without answering");

        PrintPretty(line);
        return line.Contains("\"error\"") ? 1 : 0;
    }

    private static void PrintPretty(string json)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(doc, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            Console.WriteLine(json);
        }
    }

    private static (string method, string? paramsJson) BuildCall(string verb, string[] args)
    {
        if (verb == "call")
        {
            if (args.Length < 1)
                throw new ArgumentException("call requires a method name and optional JSON params");
            return (args[0], args.Length > 1 ? args[1] : null);
        }

        var flags = ParseFlags(args);
        var positional = flags.Positionals;
        var target = BuildTargetJson(flags);

        string P(string s) => System.Text.Json.JsonSerializer.Serialize(s);

        return verb switch
        {
            "ping" => ("system.ping", null),
            "windows" => ("system.listWindows", null),
            "attach" => ("session.attach", target),
            "detach" => ("session.detach", $"{{\"session\":{P(positional.Count > 0 ? positional[0] : throw new ArgumentException("detach requires a session id"))}}}"),
            "snapshot" => ("uia.snapshot", MergeTarget(target, new Dictionary<string, object?>
            {
                ["depth"] = flags.Int("depth"),
                ["maxNodes"] = flags.Int("max-nodes"),
                ["fidelity"] = flags.Has("full") ? "full" : null,
                ["includeOffscreen"] = flags.Has("offscreen") ? true : null,
                ["scope"] = flags.Str("scope"),
            })),
            "find" => ("uia.find", MergeTarget(target, new Dictionary<string, object?>
            {
                ["selector"] = BuildSelector(flags),
            })),
            "action" => ("uia.action", MergeTarget(target, new Dictionary<string, object?>
            {
                ["id"] = flags.Str("id"),
                ["action"] = positional.Count > 0 ? positional[0] : throw new ArgumentException("action requires a verb"),
                ["value"] = flags.Str("value"),
                ["selector"] = BuildSelector(flags),
            })),
            "click" => ("input.click", BuildXy(positional)),
            "type" => ("input.type", MergeTarget(target, new Dictionary<string, object?>
            {
                ["id"] = flags.Str("id"),
                ["text"] = positional.Count > 0 ? string.Join(' ', positional) : throw new ArgumentException("type requires text"),
                ["clearFirst"] = flags.Has("clear") ? true : null,
            })),
            "key" => ("input.key", $"{{\"chord\":{P(positional.Count > 0 ? positional[0] : throw new ArgumentException("key requires a chord"))}}}"),
            "scroll" => ("input.scroll", MergeTarget(target, new Dictionary<string, object?>
            {
                ["id"] = flags.Str("id"),
                ["delta"] = flags.Int("delta"),
                ["horizontal"] = flags.Has("horizontal") ? true : null,
            })),
            "wait" => ("wait.for", MergeTarget(target, new Dictionary<string, object?>
            {
                ["timeoutMs"] = flags.Int("timeout"),
                ["condition"] = BuildCondition(flags),
            })),
            "ocr-read" => ("ocr.read", MergeTarget(target, new Dictionary<string, object?>())),
            "ocr-click" => ("ocr.click", MergeTarget(target, new Dictionary<string, object?>
            {
                ["text"] = flags.Str("text") ?? throw new ArgumentException("ocr-click requires --text"),
                ["occurrence"] = flags.Int("occurrence"),
            })),
            _ => throw new ArgumentException("unknown verb " + verb),
        };
    }

    private static string BuildXy(List<string> positional)
    {
        if (positional.Count < 2)
            throw new ArgumentException("click requires x and y");
        return $"{{\"x\":{int.Parse(positional[0])},\"y\":{int.Parse(positional[1])}}}";
    }

    private static object? BuildCondition(Flags flags)
    {
        var type = flags.Str("type") ?? throw new ArgumentException("wait requires --type exists|notExists|property|windowClosed|settled");
        var cond = new Dictionary<string, object?> { ["type"] = type };
        if (flags.Str("property") is { } prop) cond["property"] = prop;
        if (flags.Str("op") is { } op) cond["op"] = op;
        if (flags.Str("value") is { } v) cond["value"] = v;
        if (flags.Str("id") is { } id) cond["id"] = id;
        if (flags.Int("quiet-ms") is { } q) cond["quietMs"] = q;
        if (BuildSelector(flags) is Dictionary<string, object?> sel && sel.Count > 0) cond["selector"] = sel;
        return cond;
    }

    private static object? BuildSelector(Flags flags)
    {
        var sel = new Dictionary<string, object?>();
        if (flags.Str("name") is { } n) sel["name"] = n;
        if (flags.Str("name-contains") is { } nc) sel["nameContains"] = nc;
        if (flags.Str("role") is { } r) sel["role"] = r;
        if (flags.Str("aid") is { } a) sel["automationId"] = a;
        if (flags.Str("class") is { } c) sel["className"] = c;
        if (flags.Int("index") is { } i) sel["index"] = i;
        return sel.Count > 0 ? sel : null;
    }

    private static string? BuildTargetJson(Flags flags)
    {
        var parts = new List<string>();
        string P(string s) => System.Text.Json.JsonSerializer.Serialize(s);
        if (flags.Int("pid") is { } pid) parts.Add($"\"pid\":{pid}");
        if (flags.Str("hwnd") is { } hw)
        {
            var v = hw.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? Convert.ToInt64(hw, 16) : long.Parse(hw);
            parts.Add($"\"hwnd\":{v}");
        }
        if (flags.Str("process") is { } proc) parts.Add($"\"processName\":{P(proc)}");
        if (flags.Str("title") is { } t) parts.Add($"\"title\":{P(t)}");
        if (flags.Str("title-contains") is { } tc) parts.Add($"\"titleContains\":{P(tc)}");
        if (flags.Str("session") is { } s) parts.Add($"\"session\":{P(s)}");
        return parts.Count > 0 ? "{" + string.Join(",", parts) + "}" : null;
    }

    private static string MergeTarget(string? targetJson, Dictionary<string, object?> extra)
    {
        var sb = new StringBuilder("{");
        var first = true;
        if (targetJson != null)
        {
            sb.Append("\"target\":").Append(targetJson);
            first = false;
        }
        foreach (var (k, v) in extra)
        {
            if (v == null)
                continue;
            if (!first) sb.Append(',');
            first = false;
            sb.Append(System.Text.Json.JsonSerializer.Serialize(k)).Append(':');
            sb.Append(System.Text.Json.JsonSerializer.Serialize(v, v.GetType()));
        }
        sb.Append('}');
        return sb.ToString();
    }

    private sealed class Flags
    {
        public Dictionary<string, string?> Map { get; } = new(StringComparer.OrdinalIgnoreCase);
        public List<string> Positionals { get; } = [];

        public bool Has(string name) => Map.ContainsKey(name);
        public string? Str(string name) => Map.TryGetValue(name, out var v) ? v : null;
        public int? Int(string name) => Map.TryGetValue(name, out var v) && v != null ? int.Parse(v) : null;
    }

    private static Flags ParseFlags(string[] args)
    {
        var flags = new Flags();
        for (int i = 0; i < args.Length; i++)
        {
            var a = args[i];
            if (a.StartsWith("--"))
            {
                var name = a[2..];
                // flag with value if next arg isn't a flag
                if (i + 1 < args.Length && !args[i + 1].StartsWith("--"))
                {
                    flags.Map[name] = args[i + 1];
                    i++;
                }
                else
                {
                    flags.Map[name] = null;
                }
            }
            else
            {
                flags.Positionals.Add(a);
            }
        }
        return flags;
    }
}
