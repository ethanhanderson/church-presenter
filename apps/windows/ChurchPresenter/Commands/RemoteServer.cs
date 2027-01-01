using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using ChurchPresenter.Data;

namespace ChurchPresenter.Commands;

/// <summary>
/// The door for the network: a small web server that runs only while the remote control is on and the app has its window. It gives a page for
/// phones, and the commands of cpres under /api. Ensures: without a key of <see cref="Remote.Devices"/> nobody reads or changes anything, and
/// only addresses of the local network get an answer. The connection is not encrypted, and the settings say so.
/// </summary>
static class RemoteServer
{
    const int MostConnections = 64, MostOfOne = 16;
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
    /// <summary>How long a phone waits for a change before it asks again.</summary>
    internal static TimeSpan LongestWait = TimeSpan.FromSeconds(25);

    /// <summary>What a command needs. A command that is not here works on this computer only: it names files, or opens and ends the app.</summary>
    static readonly Dictionary<string, RemoteRole> Needs = new()
    {
        ["status"] = RemoteRole.See, ["kinds"] = RemoteRole.See, ["describe"] = RemoteRole.See, ["list"] = RemoteRole.See, ["get"] = RemoteRole.See, ["text"] = RemoteRole.See, ["render"] = RemoteRole.See,
        ["live"] = RemoteRole.Show, ["pattern"] = RemoteRole.Show, ["open"] = RemoteRole.Show,
        ["apply"] = RemoteRole.Edit, ["set"] = RemoteRole.Edit, ["delete"] = RemoteRole.Edit, ["restore"] = RemoteRole.Edit, ["undo"] = RemoteRole.Edit, ["set-text"] = RemoteRole.Edit, ["apply-theme"] = RemoteRole.Edit, ["resize"] = RemoteRole.Edit,
    };
    static readonly Dictionary<string, (string File, string Type)> Files = new()
    {
        [""] = ("index.html", "text/html; charset=utf-8"), ["remote.js"] = ("remote.js", "text/javascript; charset=utf-8"), ["remote.css"] = ("remote.css", "text/css; charset=utf-8"),
    };

    static Func<Func<Task<HttpReply>>, Task<HttpReply>>? _ui;
    static TcpListener? _listener;
    static CancellationTokenSource? _stop;
    static (bool Network, int Port)? _at;
    static readonly ConcurrentDictionary<IPAddress, int> _open = new();
    static int _all;

    /// <summary>The port that is open; 0 when none is.</summary>
    internal static int Port { get; private set; }

    /// <summary>Follows the settings from now on. The work with the app goes through ui, which runs it on the UI thread.</summary>
    public static void Start(Func<Func<Task<HttpReply>>, Task<HttpReply>> ui)
    {
        _ui = ui;
        Remote.Changed += Follow;
        Follow();
    }

    public static void Start(Microsoft.UI.Dispatching.DispatcherQueue queue) => Start(work =>
    {
        // "Next" for a service must not go live in the service of another workspace.
        var root = AppLibrary.Folder;
        var done = new TaskCompletionSource<HttpReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!queue.Post(async () => { try { if (root != AppLibrary.Folder) throw AgentCommands.Left(); done.SetResult(await work()); } catch (Exception e) { done.SetException(e); } })) done.SetException(new CommandException("not-open", "The app is closing."));
        return done.Task;
    });

    public static void Stop() { Remote.Changed -= Follow; Close(); }

    static void Close()
    {
        _stop?.Cancel();
        _listener?.Dispose();
        (_stop, _listener, _at, Port) = (null, null, null, 0);
    }

    static void Follow()
    {
        (bool, int)? want = Remote.IsOn ? (Remote.IsOnNetwork, Remote.Port) : null;
        if (want == _at) return;
        Close();
        // The try counts as done also when it fails, or each change of a setting would try again.
        _at = want;
        if (want is not var (network, port)) return;
        var listener = new TcpListener(network ? IPAddress.Any : IPAddress.Loopback, port) { ExclusiveAddressUse = true };
        try { listener.Start(); }
        catch (SocketException e)
        {
            listener.Dispose();
            Remote.Report(e.SocketErrorCode is SocketError.AddressAlreadyInUse or SocketError.AccessDenied ? $"Another program uses the port {port}. Choose another one." : $"Windows did not open the port {port}: {e.Message}");
            return;
        }
        (_listener, _stop, Port) = (listener, new(), ((IPEndPoint)listener.LocalEndpoint).Port);
        Remote.Report("");
        Listen(listener, _stop.Token).Watch();
    }

    /// <summary>The addresses of this computer in the local network, the one that phones can most likely reach first.</summary>
    public static List<string> Addresses()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
                .Select(n => (Has: n.GetIPProperties(), n.NetworkInterfaceType)).OrderByDescending(n => n.Has.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork))
                .SelectMany(n => n.Has.UnicastAddresses).Select(a => a.Address).Where(a => a.AddressFamily == AddressFamily.InterNetwork && IsNear(a) && !(a.GetAddressBytes() is [169, 254, ..])).Select(a => a.ToString()).Distinct().ToList();
        }
        catch (NetworkInformationException) { return []; }
    }

    /// <summary>True for this computer and for the addresses that only a local network has.</summary>
    internal static bool IsNear(IPAddress address) => IPAddress.IsLoopback(address) || address.GetAddressBytes() is [10, _, _, _] or [172, >= 16 and < 32, _, _] or [192, 168, _, _] or [169, 254, _, _];

    // ---- Connections ----

    static async Task Listen(TcpListener listener, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await listener.AcceptTcpClientAsync(stop).ConfigureAwait(false); }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException) { return; }
            // This one connection failed. The next one can be good.
            catch (SocketException) { continue; }
            Task.Run(() => Serve(client, stop), CancellationToken.None).Watch();
        }
    }

    static async Task Serve(TcpClient client, CancellationToken stop)
    {
        using var _ = client;
        if (client.Client.RemoteEndPoint is not IPEndPoint { Address: var from } || !IsNear(from)) return;
        // Somebody who opens many connections must not keep the others out.
        bool room = _open.AddOrUpdate(from, 1, (_, n) => n + 1) <= MostOfOne & Interlocked.Increment(ref _all) <= MostConnections;
        try
        {
            if (!room) return;
            client.NoDelay = true;
            var stream = client.GetStream();
            HttpReply reply;
            try
            {
                using var patience = CancellationTokenSource.CreateLinkedTokenSource(stop);
                patience.CancelAfter(Patience);
                if (await HttpCall.Read(stream, patience.Token).ConfigureAwait(false) is not { } call) return;
                reply = await Answer(call, from, stop, patience.Token).ConfigureAwait(false);
            }
            catch (HttpProblem e) { reply = Error(e.Status, e.Code, e.Message); }
            catch (CommandException e) { reply = Error(StatusOf(e.Code), e.Code, e.Message); }
            catch (Exception e) when (e is not (IOException or OperationCanceledException or ObjectDisposedException))
            {
                App.LogCrash("Remote control", e);
                reply = Error(500, "internal", "The app has a mistake. The details are in crash.log beside the app.");
            }
            using var last = CancellationTokenSource.CreateLinkedTokenSource(stop);
            last.CancelAfter(Patience);
            await stream.WriteAsync(reply.ToBytes(), last.Token).ConfigureAwait(false);
            // A body that nobody read would make Windows end the connection before the other side has the answer.
            client.Client.Shutdown(SocketShutdown.Send);
            last.CancelAfter(TimeSpan.FromSeconds(1));
            var rest = new byte[4096];
            while (await stream.ReadAsync(rest, last.Token).ConfigureAwait(false) > 0) { }
        }
        // The other side went, or it was too slow. What a command did stays done.
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException or SocketException) { }
        finally
        {
            Interlocked.Decrement(ref _all);
            if (_open.AddOrUpdate(from, 0, (_, n) => n - 1) <= 0) _open.TryRemove(KeyValuePair.Create(from, 0));
        }
    }

    // ---- Requests ----

    static HttpReply Json(JsonNode node, int status = 200) => new(status, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(node.ToJsonString(Commands.Json.Text)));
    static HttpReply Error(int status, string code, string message) => Json(new JsonObject { ["error"] = new JsonObject { ["code"] = code, ["message"] = message } }, status);
    static int StatusOf(string code) => code switch { "usage" or "invalid" => 400, "denied" => 403, "not-found" => 404, "conflict" or "in-use" => 409, "not-open" or "not-saved" => 503, _ => 500 };
    static void Need(HttpCall call, string method) { if (call.Method != method) throw new HttpProblem(405, "usage", $"Use {method} for this address."); }

    static async Task<HttpReply> Answer(HttpCall call, IPAddress from, CancellationToken stop, CancellationToken patience)
    {
        // A page of another site must not talk to the app through the browser of somebody here.
        if (call.Headers.TryGetValue("Origin", out var origin) && origin != $"http://{call.Headers.GetValueOrDefault("Host")}") throw new HttpProblem(403, "denied", "Another site cannot use this address.");
        if (call.Path is not ["api", ..])
        {
            Need(call, "GET");
            if (call.Path.Length > 1 || !Files.TryGetValue(string.Concat(call.Path), out var file)) throw new HttpProblem(404, "not-found", "There is nothing at this address.");
            return new(200, file.Type, await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Assets", "Remote", file.File), patience).ConfigureAwait(false));
        }
        var name = call.Path.ElementAtOrDefault(1) ?? "";
        var args = call.Path.Skip(2).ToArray();
        if (name == "pair") return await (call.Method == "POST" ? Ask(call, from, patience) : Wait(call, stop)).ConfigureAwait(false);

        if (Remote.Find(call.Key) is not { } device)
        {
            await Task.Delay(300, stop).ConfigureAwait(false);
            throw NoKey();
        }
        if (name == "now") { Need(call, "GET"); return await Now(call, stop).ConfigureAwait(false); }
        if (name == "service") { Need(call, "GET"); return await _ui!(() => Task.FromResult(Json(RemoteShow.Service()))).ConfigureAwait(false); }
        if (RemoteShow.Commands.Contains(name))
        {
            Need(call, "POST");
            Check(device, RemoteRole.Show);
            return await _ui!(() => Task.FromResult(Json(RemoteShow.Run(name, args, call.Query.GetValueOrDefault("id"), Caller.Of(device))))).ConfigureAwait(false);
        }
        if (!Needs.TryGetValue(name, out var needs))
            throw AgentProtocol.Commands.Any(c => c.Name == name) ? new HttpProblem(403, "denied", $"{name} works only on the computer of the app.")
                : new HttpProblem(404, "not-found", $"There is no command \"{name}\". The commands are now, service, {string.Join(", ", RemoteShow.Commands)}, {string.Join(", ", Needs.Keys)}.");
        Need(call, needs == RemoteRole.See ? "GET" : "POST");
        Check(device, needs);
        var body = await call.Body(patience).ConfigureAwait(false);
        var request = new Request(name, args, call.Query, body.Length > 0 ? [("body", body)] : []) { By = Caller.Of(device) };
        return await _ui!(async () =>
        {
            var result = await AgentCommands.Run(request);
            return name == "render" && result["file"]?.GetValue<string>() is { } picture ? new(200, "image/png", Convert.FromBase64String(picture)) : Json(result);
        }).ConfigureAwait(false);
    }

    static readonly HttpReply Nothing = new(200, "", []);
    static HttpProblem NoKey() => new(401, "key", $"This device has no key that the app knows. Connect it in {Remote.Page}.");

    static void Check(RemoteDevice device, RemoteRole needs)
    {
        if (device.May < needs) throw new HttpProblem(403, "denied", $"{device.Name} may not {(needs == RemoteRole.Show ? "control the show" : "edit the library")}. Change that in {Remote.Page}.");
    }

    /// <summary>The show now, or after its next change when the device names the one that it has: now?after=12Show.</summary>
    static async Task<HttpReply> Now(HttpCall call, CancellationToken stop)
    {
        var seen = call.Query.GetValueOrDefault("after");
        var until = Environment.TickCount64 + (long)LongestWait.TotalMilliseconds;
        while (true)
        {
            // The user can take the key away, or change what the device may do, while it waits.
            if (Remote.Find(call.Key) is not { } device) throw NoKey();
            bool wait = Environment.TickCount64 < until;
            var reply = await _ui!(() => Task.FromResult(wait && RemoteShow.Change(device.May) == seen ? Nothing : Json(RemoteShow.Look(device.May)))).ConfigureAwait(false);
            if (reply != Nothing) return reply;
            await Task.Delay(200, stop).ConfigureAwait(false);
        }
    }

    // ---- A phone that has no key yet ----

    static async Task<HttpReply> Ask(HttpCall call, IPAddress from, CancellationToken patience)
    {
        if (!Remote.IsWaiting) throw new HttpProblem(403, "closed", $"On the computer, open {Remote.Page} and choose \"Connect a phone or tablet\". Then try again.");
        var name = await call.Body(patience).ConfigureAwait(false);
        return await _ui!(() => Task.FromResult(!Remote.IsWaiting || Remote.Ask(name, from.ToString()) is not { } asked
            ? Error(409, "in-use", "Another device asks now. Try again in a moment.") : Json(new JsonObject { ["code"] = asked.Code, ["ticket"] = asked.Ticket }))).ConfigureAwait(false);
    }

    static async Task<HttpReply> Wait(HttpCall call, CancellationToken stop)
    {
        Need(call, "GET");
        var until = Environment.TickCount64 + (long)LongestWait.TotalMilliseconds;
        while (true)
        {
            var reply = await _ui!(() =>
            {
                var asked = Remote.RequestOf(call.Key);
                if (asked is { IsAnswered: false }) return Task.FromResult(Json(new JsonObject { ["waiting"] = true }));
                if (asked is not null) Remote.Forget(asked);
                return Task.FromResult(asked?.Key is { } key ? Json(new JsonObject { ["key"] = key }) : Error(403, "refused", "The computer did not let this device connect."));
            }).ConfigureAwait(false);
            if (Remote.RequestOf(call.Key) is not { IsAnswered: false } || Environment.TickCount64 >= until) return reply;
            await Task.Delay(300, stop).ConfigureAwait(false);
        }
    }
}
