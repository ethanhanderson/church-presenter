using System.Security.Cryptography;
using System.Text;
using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Pipeline.Commands;

namespace ChurchPresenter.Services.Automation;

/// <summary>Where the HTTP and TCP API listens (REQ-AUT-041).</summary>
public enum ApiBindMode
{
    /// <summary>Loopback only. The default.</summary>
    Localhost,

    /// <summary>LAN. A Settings choice with a warning.</summary>
    Lan,
}

/// <summary>API listener options, machine-local (DAT-AUT-002, INF-AUT-002).</summary>
public sealed record ApiHostOptions
{
    /// <summary>Whether the listener starts with the app. Off by default.</summary>
    public bool Enabled { get; init; }

    /// <summary>Bind mode. Default is <see cref="ApiBindMode.Localhost"/> (See I120).</summary>
    public ApiBindMode BindMode { get; init; } = ApiBindMode.Localhost;

    /// <summary>HTTP port.</summary>
    public int HttpPort { get; init; } = 50001;

    /// <summary>TCP port.</summary>
    public int TcpPort { get; init; } = 50002;

    /// <summary>
    /// Machine-local secret that every state-changing route requires in the <see cref="RemoteApiAuth.TokenHeader"/> header (I170).
    /// Null until generated. Ensures: <see cref="IApiHostService.StartAsync"/> calls <see cref="IControlSettingsStore.GetOrCreateApiTokenAsync"/>, which
    /// generates at least 32 random characters when null and stores it machine-local; the value never goes into a portable package, <c>Show.json</c>,
    /// a log, or an error text.
    /// </summary>
    public string? RemoteApiToken { get; init; }

    // The record ToString must never print the token (a log line or an exception text could hold it).
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Enabled = ").Append(Enabled)
            .Append(", BindMode = ").Append(BindMode)
            .Append(", HttpPort = ").Append(HttpPort)
            .Append(", TcpPort = ").Append(TcpPort)
            .Append(", RemoteApiToken = ").Append(RemoteApiToken is null ? "null" : "<redacted>");
        return true;
    }
}

/// <summary>Remote API token rule (I170).</summary>
public static class RemoteApiAuth
{
    /// <summary>
    /// Request header that carries <see cref="ApiHostOptions.RemoteApiToken"/>. Over TCP, the same name is a field of the request object.
    /// Ensures: every route that changes live state (macro trigger by GET or POST, macro cancel, set macro variable, and any later one) answers 401
    /// and changes nothing when the header is missing or wrong; the check compares in constant time. Read-only GET routes (queries) need no token in
    /// <see cref="ApiBindMode.Localhost"/> mode; in any other bind mode every route needs it, reads included, so other computers on the network
    /// cannot read macros, variables, or timers.
    /// <c>GET /v1/macro/{id}/trigger</c> stays for ProPresenter compatibility and needs the token like the rest.
    /// </summary>
    public const string TokenHeader = "X-ChurchPresenter-Token";

    /// <summary>
    /// Compares a sent token with the expected one (I170). Ensures: false when either is null or empty, or when they differ; the time does not depend
    /// on where they differ (<c>CryptographicOperations.FixedTimeEquals</c> over UTF-8 bytes); ordinal and case-sensitive. Never throws.
    /// </summary>
    public static bool TokenMatches(string? expected, string? sent)
    {
        if (string.IsNullOrEmpty(expected) || string.IsNullOrEmpty(sent))
            return false;

        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(sent));
    }
}

/// <summary>
/// HTTP + TCP API host (REQ-AUT-040, REQ-AUT-066). The host implements it (<c>Adapters/Control/RemoteApiHostService.cs</c>, ASP.NET Core Kestrel, C634)
/// as a thin transport: every request becomes one <see cref="RemoteApiRequest"/> for <see cref="IRemoteApiRouter"/>, and the listener holds no route,
/// token, or macro rule (I170). Gap: C634 (no TCP listener, no OpenAPI route table).
/// </summary>
public interface IApiHostService
{
    /// <summary>
    /// Starts the listeners. Requires: <c>options.Enabled</c> (else it returns at once and listens on nothing, I120). Requires: <paramref name="options"/>
    /// is <see cref="IControlSettingsStore.Current"/>.<c>RemoteApi</c>; a later <see cref="IControlSettingsStore.Changed"/> event plans from the store.
    /// Ensures: the bind follows <see cref="RemoteApiListenPlan.For"/>: <see cref="ApiBindMode.Localhost"/> binds 127.0.0.1 and ::1 only;
    /// <see cref="ApiBindMode.Lan"/> binds every IPv4 and IPv6 address of the PC (no admin right is needed with Kestrel; C634).
    /// Ensures: never throws to the caller; any failure (a port in use, a token that cannot be made because the settings file did not read)
    /// leaves the API off with a diagnostic that holds the exception type only, and the app runs on. Ensures: the token exists before the first
    /// request (<see cref="IControlSettingsStore.GetOrCreateApiTokenAsync"/>); a later settings change restarts the listener only when
    /// <see cref="RemoteApiListenPlan.NeedsRestart"/> says so for the store's settings at the time of the restart.
    /// Ensures, per request and in this order: a Host header that <see cref="RemoteApiHostHeader.IsAllowed"/> refuses gives 400;
    /// <see cref="IRemoteApiRouter.Precheck"/> (404, 405, 401) before any body read; then a body above <see cref="RemoteApiRoutes.MaxBodyBytes"/>
    /// gives 413; then <see cref="IRemoteApiRouter.HandleAsync"/>. A client that goes away gets no response and no log line.
    /// Ensures: with no network the local show continues. No licensing auth. Gap: C634 (TCP listener and OpenAPI route table not built).
    /// </summary>
    Task StartAsync(ApiHostOptions options, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stops the listeners. Ensures: open requests end within the shutdown timeout, or at once when <paramref name="cancellationToken"/> is cancelled;
    /// no task leaks; settings changes no longer restart it.
    /// </summary>
    Task StopAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// What the HTTP listener binds, decided from <see cref="ApiHostOptions"/> (I120). Transport-neutral, so the decision is tested without a socket.
/// </summary>
/// <param name="HttpPort">The HTTP port, 1 to 65535.</param>
/// <param name="LoopbackOnly">True: 127.0.0.1 and ::1 only. False: every address of the PC.</param>
public sealed record RemoteApiListenPlan(int HttpPort, bool LoopbackOnly)
{
    /// <summary>
    /// Ensures: null when the API is off or the port is out of range (nothing listens); else loopback only unless the bind mode is
    /// <see cref="ApiBindMode.Lan"/> (an unknown bind mode value is loopback). The token takes no part: a token change never restarts the listener.
    /// </summary>
    public static RemoteApiListenPlan? For(ApiHostOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!options.Enabled || options.HttpPort is < 1 or > 65535)
            return null;

        return new RemoteApiListenPlan(options.HttpPort, options.BindMode != ApiBindMode.Lan);
    }

    /// <summary>Ensures: true when the running plan and the next plan differ (start, stop, port change, or bind change).</summary>
    public static bool NeedsRestart(RemoteApiListenPlan? running, RemoteApiListenPlan? next) => running != next;
}

/// <summary>The listener states that <see cref="IRemoteApiStatus"/> reports.</summary>
public enum RemoteApiState
{
    /// <summary>Nothing listens: the API is off, stopped, or not started yet.</summary>
    Off,

    /// <summary>A listener is starting.</summary>
    Starting,

    /// <summary>A listener is open on <see cref="RemoteApiStatusSnapshot.Address"/>.</summary>
    Listening,

    /// <summary>The last start failed; nothing listens. <see cref="RemoteApiStatusSnapshot.FailureKind"/> says why.</summary>
    Failed,
}

/// <summary>One listener status.</summary>
/// <param name="State">The state.</param>
/// <param name="Address">The bind address and port (<c>127.0.0.1:PORT</c> for loopback, <c>0.0.0.0:PORT</c> for LAN); null when Off.</param>
/// <param name="FailureKind"><c>PortInUse</c>, or the exception type name; null unless Failed. Never an exception message.</param>
public sealed record RemoteApiStatusSnapshot(RemoteApiState State, string? Address = null, string? FailureKind = null)
{
    /// <summary>The value before any start.</summary>
    public static readonly RemoteApiStatusSnapshot Off = new(RemoteApiState.Off);

    /// <summary>The fixed <see cref="FailureKind"/> for a port that another program holds.</summary>
    public const string PortInUse = "PortInUse";

    /// <summary>Ensures: <c>127.0.0.1:PORT</c> for a loopback plan, else <c>0.0.0.0:PORT</c>.</summary>
    public static string AddressOf(RemoteApiListenPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        string host = plan.LoopbackOnly ? "127.0.0.1" : "0.0.0.0";
        return host + ":" + plan.HttpPort.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Ensures: <see cref="PortInUse"/> when the exception or any inner exception is a <see cref="System.Net.Sockets.SocketException"/> with
    /// <see cref="System.Net.Sockets.SocketError.AddressAlreadyInUse"/> or a type named <c>AddressInUseException</c> (Kestrel); else the outer type name.
    /// </summary>
    public static string FailureKindOf(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (IsAddressInUse(current))
                return PortInUse;
        }

        return exception.GetType().Name;
    }

    private static bool IsAddressInUse(Exception exception) =>
        exception is System.Net.Sockets.SocketException { SocketErrorCode: System.Net.Sockets.SocketError.AddressAlreadyInUse }
        || string.Equals(exception.GetType().Name, "AddressInUseException", StringComparison.Ordinal);
}

/// <summary>
/// The remote API listener status, for Settings › Control (C822). Implemented by the host transport (<c>Adapters/Control/RemoteApiHostService.cs</c>),
/// in DI as the same instance as <see cref="IApiHostService"/>.
/// Ensures: <see cref="Current"/> is Starting before a listener starts, then Listening or Failed; Off after a stop, a dispose, or a settings change
/// that turns the API off; <see cref="Changed"/> is raised once for each change of value, on the thread that changed it (not the UI thread).
/// </summary>
public interface IRemoteApiStatus
{
    /// <summary>The current status.</summary>
    RemoteApiStatusSnapshot Current { get; }

    /// <summary>Raised after <see cref="Current"/> changes, with the new value.</summary>
    event EventHandler<RemoteApiStatusSnapshot>? Changed;
}

/// <summary>A thread-safe <see cref="IRemoteApiStatus"/> value that a transport sets. Ensures: <see cref="Set"/> raises <see cref="Changed"/> only when the value changes.</summary>
public sealed class RemoteApiStatusTracker : IRemoteApiStatus
{
    private readonly Lock _gate = new();
    private RemoteApiStatusSnapshot _current = RemoteApiStatusSnapshot.Off;

    /// <inheritdoc />
    public RemoteApiStatusSnapshot Current
    {
        get
        {
            lock (_gate)
                return _current;
        }
    }

    /// <inheritdoc />
    public event EventHandler<RemoteApiStatusSnapshot>? Changed;

    /// <summary>Sets the status. Ensures: no event when <paramref name="next"/> equals <see cref="Current"/>; a handler that throws does not reach the caller.</summary>
    public void Set(RemoteApiStatusSnapshot next)
    {
        ArgumentNullException.ThrowIfNull(next);
        lock (_gate)
        {
            if (_current == next)
                return;

            _current = next;
        }

        try
        {
            Changed?.Invoke(this, next);
        }
        catch (Exception)
        {
            // A status reader must never stop the listener.
        }
    }
}

/// <summary>
/// The Host header rule against DNS rebinding (a web page whose name resolves to this PC). The transport checks it before routing and answers 400.
/// </summary>
public static class RemoteApiHostHeader
{
    /// <summary>
    /// Ensures: false for a missing or blank header. With <paramref name="loopbackOnly"/>: true only for <c>localhost</c>, <c>127.0.0.1</c>, or
    /// <c>[::1]</c> (any port, names case-insensitive). Otherwise: also true for any IPv4 literal, any bracketed IPv6 literal, any name that ends in
    /// <c>.local</c> (mDNS, which a public DNS server cannot answer), and any of <paramref name="machineNames"/> (case-insensitive; the machine name,
    /// the DNS host name, and the FQDN). Never throws.
    /// </summary>
    /// <param name="host">The Host header value, with or without a port.</param>
    /// <param name="loopbackOnly">The running plan's <see cref="RemoteApiListenPlan.LoopbackOnly"/>.</param>
    /// <param name="machineNames">This PC's names; null or blank entries are ignored.</param>
    public static bool IsAllowed(string? host, bool loopbackOnly, params IReadOnlyList<string?> machineNames)
    {
        string? name = HostName(host);
        if (name is null)
            return false;

        if (IsLoopbackName(name))
            return true;

        return !loopbackOnly && (IsAddressLiteral(name) || IsMdnsName(name) || IsOwnName(name, machineNames));
    }

    private static bool IsMdnsName(string name) =>
        name.Length > ".local".Length && name.EndsWith(".local", StringComparison.OrdinalIgnoreCase);

    private static bool IsOwnName(string name, IReadOnlyList<string?>? machineNames) =>
        machineNames is not null
        && machineNames.Any(own => !string.IsNullOrWhiteSpace(own) && string.Equals(name.TrimEnd('.'), own, StringComparison.OrdinalIgnoreCase));

    /// <summary>The host part without the port, with IPv6 brackets kept; null when it does not parse.</summary>
    private static string? HostName(string? host)
    {
        if (string.IsNullOrWhiteSpace(host))
            return null;

        if (host.StartsWith('['))
        {
            int close = host.IndexOf(']', StringComparison.Ordinal);
            return close < 0 ? null : host[..(close + 1)];
        }

        int colon = host.IndexOf(':', StringComparison.Ordinal);
        return colon < 0 ? host : host[..colon];
    }

    private static bool IsLoopbackName(string name) =>
        name.Equals("localhost", StringComparison.OrdinalIgnoreCase) || name == "127.0.0.1" || name == "[::1]";

    private static bool IsAddressLiteral(string name)
    {
        if (name.StartsWith('['))
            return System.Net.IPAddress.TryParse(name[1..^1], out System.Net.IPAddress? v6) && v6.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6;

        return System.Net.IPAddress.TryParse(name, out System.Net.IPAddress? v4)
            && v4.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork
            && name.Count(c => c == '.') == 3;
    }
}

/// <summary>One TCP request line: one JSON object terminated by CRLF.</summary>
/// <param name="Url">Route, for example <c>/v1/looks</c>.</param>
/// <param name="Method">HTTP method. Missing means GET.</param>
/// <param name="Body">JSON body, or null.</param>
/// <param name="Chunked">Whether the client wants a stream.</param>
public sealed record TcpRequest(string Url, string Method, string? Body, bool Chunked);

/// <summary>TCP line framing (REQ-AUT-040, AUT §4 TCP).</summary>
public static class TcpLineProtocol
{
    /// <summary>
    /// Reads one request from a receive buffer.
    /// Ensures: returns false and consumes nothing until a CRLF arrives; never parses a partial line;
    /// a missing <c>method</c> becomes GET; on true, <paramref name="consumed"/> is the line length including CRLF. Gap: C634 (no TCP listener).
    /// </summary>
    public static bool TryReadLine(ReadOnlySpan<byte> buffer, out TcpRequest? request, out int consumed) =>
        throw new NotImplementedException("Skeleton stub: TCP CRLF line framing.");
}

/// <summary>
/// Read models for Control, Remote, and HTTP (REQ-AUT-042, REQ-AUT-043, PAT-AUT-002). Returns JSON trees (<see cref="System.Text.Json.Nodes.JsonNode"/>), never XAML, so the router writes them without reflection (Release publishes trimmed). <see cref="RemoteQueryService"/> covers the macro and timer routes; Gap: C634 (Look, stage, and instance routes).
/// </summary>
public interface IRemoteQueryService
{
    /// <summary>
    /// Returns the read model at a route such as <c>/v1/looks</c>, <c>/v1/macros</c>, <c>/v1/macro_collections</c>,
    /// <c>/v1/macro_runs</c> (active runs), <c>/v1/macro_runs/{runId}</c> (an active run, else the result kept in <see cref="IRemoteMacroRunLog"/>),
    /// <c>/v1/macro_variables</c>, <c>/v1/timers</c>, or <c>/v1/stage</c>. Ensures: null for an unknown route or an unknown run id.
    /// Macro records carry <c>{id, name, color, icon, collectionIds, actionCount}</c>, not the action list; <c>actionCount</c> counts
    /// top-level actions only (If branches and nested macros are not expanded). The router writes the tree as it is; property names are camelCase.
    /// </summary>
    Task<System.Text.Json.Nodes.JsonNode?> QueryAsync(string route, CancellationToken cancellationToken = default);
}

/// <summary>Result of a remote command that does not dispatch a live command.</summary>
/// <param name="Succeeded">Whether the command was applied.</param>
/// <param name="Error">Plain words for the client when it failed; else null.</param>
public sealed record RemoteCommandResult(bool Succeeded, string? Error = null);

/// <summary>
/// Remote and Control commands (REQ-AUT-043, REQ-AUT-044). Every member changes live state, so every route over it needs the token
/// (<see cref="RemoteApiAuth.TokenHeader"/>; the router checks it before it calls a member). Follow Presentation, lock, and tabs are client prefs;
/// the server stores no per-client state (REQ-AUT-069).
/// </summary>
public interface IRemoteCommandService
{
    /// <summary>
    /// Starts a macro (<c>GET|POST /v1/macro/{id}/trigger</c>; GET kept for ProPresenter compatibility; it needs the token like POST, I170).
    /// Requires: the caller sent a valid <see cref="RemoteApiAuth.TokenHeader"/> (else the route answers 401 before this member is called).
    /// Requires: <paramref name="macroId"/> is a stable id (I119).
    /// Ensures: calls <c>IMacroAutomationService.Start</c> with trigger Remote and the remote address as detail, never with the request's
    /// cancellation token (a client that disconnects does not cancel the run, I163); returns at once with the handle; an unknown id gives a
    /// Rejected completion and dispatches nothing.
    /// </summary>
    Task<Macros.MacroRunHandle> RunMacroAsync(string macroId, string? remoteAddress, CancellationToken cancellationToken = default);

    /// <summary>
    /// Cancels active runs of a macro (<c>POST /v1/macro/{id}/cancel</c>). Returns the number cancelled. Requires: a valid token.
    /// Ensures: a blank id cancels nothing and returns 0 (it never becomes a cancel of every run).
    /// </summary>
    Task<int> CancelMacroAsync(string macroId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Cancels every active run (<c>POST /v1/macro_runs/cancel</c>). Returns the number cancelled. Requires: a valid token.
    /// Ensures: cancels each active run by id; pending deferred effects stay (cancelling those is an operator Clear All, I163).
    /// </summary>
    Task<int> CancelAllMacroRunsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Sets a macro session variable (<c>PUT /v1/macro_variables/{name}</c>), so a remote can steer macro conditions.
    /// Requires: a valid token.
    /// Ensures: applies <c>MacroVariableOperation.Set</c> with <paramref name="value"/>. A blank or white-space name returns a failed
    /// result with an error text and changes nothing; never throws for bad input.
    /// </summary>
    Task<RemoteCommandResult> SetMacroVariableAsync(string name, Macros.MacroValue value, CancellationToken cancellationToken = default);

    /// <summary>Makes a Look live by stable id. Ensures: calls <c>ICueDispatcher.SetLookAsync</c> once. Gap: C105 (the source is not carried).</summary>
    Task<DispatchReceipt> MakeLookLiveAsync(string lookId, LiveCommandSource source, CancellationToken cancellationToken = default);

    /// <summary>Takes a playlist occurrence (and optional slide) by stable ids. Gap: C634 (stub, no route).</summary>
    Task<DispatchReceipt> TakePlaylistItemAsync(string playlistId, string itemId, string? slideId, LiveCommandSource source, CancellationToken cancellationToken = default);

    /// <summary>
    /// Toggles a local graphics output.
    /// Ensures: affects local display outputs only; never changes NDI or SDI enablement. Gap: C634 (stub, no route).
    /// </summary>
    Task<DispatchReceipt> SetScreenEnabledAsync(string screenId, bool enabled, LiveCommandSource source, CancellationToken cancellationToken = default);
}

/// <summary>
/// One HTTP request as the transport hands it over. Transport-neutral: no ASP.NET Core or HttpListener type, so routing and the token rule are
/// tested without a socket (C634).
/// </summary>
/// <param name="Method">HTTP method, upper case.</param>
/// <param name="Path">Path without query, for example <c>/v1/macro/abc/trigger</c>. Percent-decoded once by the transport.</param>
/// <param name="Headers">Request headers; names case-insensitive.</param>
/// <param name="Body">UTF-8 body, or null. The transport reads it only after <see cref="IRemoteApiRouter.Precheck"/> passes, and refuses a body over <see cref="RemoteApiRoutes.MaxBodyBytes"/> with 413.</param>
/// <param name="RemoteAddress">Client address text for the run actor (<c>trigger:Remote:{address}</c>); never logged with the token.</param>
/// <param name="Listener">The bind mode of the listener that received the request (from its <see cref="RemoteApiListenPlan"/>), so a listener that is
/// still open during a restart keeps its own token rule. Null when the transport has no plan: the router then reads the current settings.</param>
public sealed record RemoteApiRequest(
    string Method,
    string Path,
    IReadOnlyDictionary<string, string> Headers,
    string? Body,
    string? RemoteAddress,
    ApiBindMode? Listener = null);

/// <summary>A response: a status code and an optional JSON body (camelCase).</summary>
/// <param name="StatusCode">HTTP status code.</param>
/// <param name="JsonBody">JSON text, or null for no body.</param>
public sealed record RemoteApiResponse(int StatusCode, string? JsonBody = null);

/// <summary>
/// The route table (version 1). Every route that changes live state needs <see cref="RemoteApiAuth.TokenHeader"/>. A route marked Read needs no token
/// only while the bind mode is <see cref="ApiBindMode.Localhost"/>; in LAN mode (and any unknown mode) it needs the token too (I170).
/// </summary>
public static class RemoteApiRoutes
{
    /// <summary>Largest request body the transport accepts.</summary>
    public const int MaxBodyBytes = 64 * 1024;

    /// <summary><c>GET /v1/macros</c>: the macro list (<c>{id, name, color, icon, collectionIds, actionCount}</c>). Read.</summary>
    public const string Macros = "/v1/macros";

    /// <summary><c>GET /v1/macro_collections</c>. Read.</summary>
    public const string MacroCollections = "/v1/macro_collections";

    /// <summary>
    /// <c>POST /v1/macro/{id}/trigger</c>, and <c>GET</c> for ProPresenter compatibility. Token. 202 with <c>{runId, correlationId}</c>;
    /// 404 for an unknown id; 409 with <c>{runId, correlationId, outcome, reason}</c> when the engine rejected the run at once for another reason.
    /// </summary>
    public const string TriggerMacro = "/v1/macro/{id}/trigger";

    /// <summary><c>POST /v1/macro/{id}/cancel</c>: cancels the active runs of a macro. Token. 200 with <c>{cancelled}</c>.</summary>
    public const string CancelMacro = "/v1/macro/{id}/cancel";

    /// <summary><c>POST /v1/macro_runs/cancel</c>: cancels every active run (not deferred effects; that is an operator Clear All). Token. 200 with <c>{cancelled}</c>.</summary>
    public const string CancelAllRuns = "/v1/macro_runs/cancel";

    /// <summary><c>GET /v1/macro_runs</c>: the active runs. Read.</summary>
    public const string MacroRuns = "/v1/macro_runs";

    /// <summary>
    /// <c>GET /v1/macro_runs/{runId}</c>: an active run's status, or the result of one of the last <see cref="IRemoteMacroRunLog.Capacity"/> runs that ended
    /// (any trigger). 404 when neither has it. Read.
    /// </summary>
    public const string MacroRun = "/v1/macro_runs/{runId}";

    /// <summary><c>GET /v1/macro_variables</c>. Read. <c>PUT /v1/macro_variables/{name}</c> with <c>{value}</c>: token; 204, or 400 with <c>{error}</c>.</summary>
    public const string MacroVariables = "/v1/macro_variables";

    /// <summary><c>PUT /v1/macro_variables/{name}</c> with body <c>{"value": null | string | number | boolean}</c>. Token.</summary>
    public const string MacroVariable = "/v1/macro_variables/{name}";

    /// <summary>
    /// <c>GET /v1/timers</c>: every configured timer, then any live timer with no configuration, each as
    /// <c>{id, name, kind, state, remaining, endsAt, allowOverrun, shown}</c>. Read.
    /// </summary>
    public const string Timers = "/v1/timers";

    /// <summary><c>GET /v1/timers/{id}</c>: one timer in the <see cref="Timers"/> shape (id case-insensitive); 404 for an unknown id. Read.</summary>
    public const string Timer = "/v1/timers/{id}";
}

/// <summary>
/// Routes one request (I170). Registered by the host (<c>Hosting/ControlServiceRegistration.cs</c>).
/// </summary>
public interface IRemoteApiRouter
{
    /// <summary>
    /// The checks that need no body, for the transport to call before it reads the body (so a client without the token never gets a body read
    /// or a 413). Ensures, in this order: a path that does not match the table exactly (an empty segment, a trailing slash, another case, a
    /// parameter with <c>%</c> or a control character) gives 404; a method the path does not take gives 405; a route that needs the token
    /// (every state-changing route, including <c>GET /v1/macro/{id}/trigger</c>; and every read route unless the bind mode is
    /// <see cref="ApiBindMode.Localhost"/>: <see cref="RemoteApiRequest.Listener"/> when set, else the current <see cref="ControlSettings.RemoteApi"/>) whose <see cref="RemoteApiAuth.TokenHeader"/> is
    /// missing or does not match the current token (<see cref="RemoteApiAuth.TokenMatches"/>) gives 401. Null when every check passes.
    /// Ignores <see cref="RemoteApiRequest.Body"/>. Never throws for request content.
    /// </summary>
    RemoteApiResponse? Precheck(RemoteApiRequest request);

    /// <summary>
    /// Ensures: first the <see cref="Precheck"/> result, when there is one, and then no service is called; then a body that does not read gives 400;
    /// then the route calls <see cref="IRemoteQueryService"/> or <see cref="IRemoteCommandService"/> once. A read that returns null gives 404.
    /// Ensures: a cancel of <paramref name="cancellationToken"/> (the client went away) ends with <see cref="OperationCanceledException"/> and logs
    /// nothing, so the transport writes no response; any other exception of a service gives 500 with no detail and logs the exception type and the
    /// route template only. Ensures: no response body and no log line holds the token.
    /// </summary>
    Task<RemoteApiResponse> HandleAsync(RemoteApiRequest request, CancellationToken cancellationToken = default);
}

/// <summary>The route-table implementation of <see cref="IRemoteApiRouter"/>. In DI (host <c>ControlServiceRegistration</c>).</summary>
/// <param name="queries">Read models.</param>
/// <param name="commands">State-changing commands.</param>
/// <param name="settings">The current token (<see cref="ControlSettings.RemoteApi"/>), read on each request.</param>
/// <param name="logger">Diagnostics for a service failure (type and route template only); null means no log.</param>
public sealed class RemoteApiRouter(
    IRemoteQueryService queries,
    IRemoteCommandService commands,
    IControlSettingsStore settings,
    Microsoft.Extensions.Logging.ILogger<RemoteApiRouter>? logger = null) : IRemoteApiRouter
{
    private readonly IRemoteQueryService _queries = queries;
    private readonly IRemoteCommandService _commands = commands;
    private readonly IControlSettingsStore _settings = settings;
    private readonly Microsoft.Extensions.Logging.ILogger _logger = logger ?? (Microsoft.Extensions.Logging.ILogger)Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;

    /// <inheritdoc />
    public RemoteApiResponse? Precheck(RemoteApiRequest request) => Resolve(request, out _, out _);

    /// <inheritdoc />
    public async Task<RemoteApiResponse> HandleAsync(RemoteApiRequest request, CancellationToken cancellationToken = default)
    {
        RemoteApiResponse? refused = Resolve(request, out RemoteApiRouteTable.Route? route, out string[] segments);
        if (refused is not null)
            return refused;

        return await InvokeAsync(route!, new RemoteApiCall(request, segments, _queries, _commands), cancellationToken).ConfigureAwait(false);
    }

    private RemoteApiResponse? Resolve(RemoteApiRequest request, out RemoteApiRouteTable.Route? route, out string[] segments)
    {
        ArgumentNullException.ThrowIfNull(request);
        route = null;
        segments = RemoteApiRouteTable.Split(request.Path) ?? [];
        IReadOnlyList<RemoteApiRouteTable.Route> onPath = RemoteApiRouteTable.MatchPath(segments);
        if (onPath.Count == 0)
            return RemoteApiJson.Error(404, "Not found.");

        route = onPath.FirstOrDefault(r => string.Equals(r.Method, request.Method, StringComparison.Ordinal));
        if (route is null)
            return RemoteApiJson.Error(405, "Method not allowed.");

        return NeedsToken(route, request) && !TokenAccepted(request) ? RemoteApiJson.Error(401, "Missing or wrong token.") : null;
    }

    // Fail closed: only an explicit Localhost bind mode lets a read route go without the token. The receiving listener decides, so an old LAN
    // listener that is still open during a LAN to Localhost restart never serves a token-free read.
    private bool NeedsToken(RemoteApiRouteTable.Route route, RemoteApiRequest request) =>
        route.NeedsToken || (request.Listener ?? _settings.Current.RemoteApi.BindMode) != ApiBindMode.Localhost;

    private bool TokenAccepted(RemoteApiRequest request)
    {
        request.Headers.TryGetValue(RemoteApiAuth.TokenHeader, out string? sent);
        return RemoteApiAuth.TokenMatches(_settings.Current.RemoteApi.RemoteApiToken, sent);
    }

    private async Task<RemoteApiResponse> InvokeAsync(RemoteApiRouteTable.Route route, RemoteApiCall call, CancellationToken cancellationToken)
    {
        try
        {
            return await route.Handler(call, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // The client gets no exception detail, and the log gets the type and the template only: a message could hold request data.
            Microsoft.Extensions.Logging.LoggerExtensions.LogWarning(
                _logger, "Remote API route {Method} {Route} failed ({ErrorType}).", route.Method, route.Template, ex.GetType().Name);
            return RemoteApiJson.Error(500, "Internal error.");
        }
    }
}

/// <summary>One matched request, handed to a route handler.</summary>
internal sealed record RemoteApiCall(RemoteApiRequest Request, string[] Segments, IRemoteQueryService Queries, IRemoteCommandService Commands)
{
    /// <summary>The path segment at <paramref name="index"/> (a template parameter).</summary>
    public string Segment(int index) => Segments[index];
}

/// <summary>The route table: templates, methods, the token rule, and handlers. Literal segments win only by table order. Matching is exact.</summary>
internal static class RemoteApiRouteTable
{
    /// <summary>One route. A template segment in braces matches one segment with no <c>%</c> and no control character.</summary>
    internal sealed record Route(string Template, string Method, bool NeedsToken, Func<RemoteApiCall, CancellationToken, Task<RemoteApiResponse>> Handler)
    {
        public string[] Segments { get; } = Split(Template)!;
    }

    private static readonly Route[] Routes =
    [
        new(RemoteApiRoutes.Macros, "GET", false, Read),
        new(RemoteApiRoutes.MacroCollections, "GET", false, Read),
        new(RemoteApiRoutes.MacroRuns, "GET", false, Read),
        new(RemoteApiRoutes.CancelAllRuns, "POST", true, RemoteApiHandlers.CancelAllAsync),
        new(RemoteApiRoutes.MacroRun, "GET", false, Read),
        new(RemoteApiRoutes.MacroVariables, "GET", false, Read),
        new(RemoteApiRoutes.MacroVariable, "PUT", true, RemoteApiHandlers.SetVariableAsync),
        new(RemoteApiRoutes.TriggerMacro, "POST", true, RemoteApiHandlers.TriggerAsync),
        new(RemoteApiRoutes.TriggerMacro, "GET", true, RemoteApiHandlers.TriggerAsync),
        new(RemoteApiRoutes.CancelMacro, "POST", true, RemoteApiHandlers.CancelAsync),
        new(RemoteApiRoutes.Timers, "GET", false, Read),
        new(RemoteApiRoutes.Timer, "GET", false, Read),
    ];

    /// <summary>
    /// Splits an absolute path into its segments. Ensures: null for a path that does not start with <c>/</c> or that has an empty segment
    /// (<c>//</c> or a trailing slash), so it matches no route.
    /// </summary>
    public static string[]? Split(string? path)
    {
        if (path is null || !path.StartsWith('/'))
            return null;

        string[] segments = path[1..].Split('/');
        return segments.Any(segment => segment.Length == 0) ? null : segments;
    }

    /// <summary>Every route whose template matches the path, in table order.</summary>
    public static IReadOnlyList<Route> MatchPath(string[] segments) =>
        Routes.Where(route => Matches(route.Segments, segments)).ToList();

    private static bool Matches(string[] template, string[] segments)
    {
        if (template.Length != segments.Length)
            return false;

        for (int i = 0; i < template.Length; i++)
        {
            if (!SegmentMatches(template[i], segments[i]))
                return false;
        }

        return true;
    }

    private static bool SegmentMatches(string template, string segment) =>
        IsParameter(template) ? IsCleanParameter(segment) : string.Equals(template, segment, StringComparison.Ordinal);

    private static bool IsParameter(string segment) => segment.StartsWith('{') && segment.EndsWith('}');

    private static bool IsCleanParameter(string segment) => !segment.Any(c => c == '%' || char.IsControl(c));

    private static Task<RemoteApiResponse> Read(RemoteApiCall call, CancellationToken cancellationToken) =>
        RemoteApiHandlers.ReadAsync(call, cancellationToken);
}

/// <summary>Route handlers. Each calls one query or command member.</summary>
internal static class RemoteApiHandlers
{
    /// <summary>A read route: the query service result as JSON, or 404 for null.</summary>
    public static async Task<RemoteApiResponse> ReadAsync(RemoteApiCall call, CancellationToken cancellationToken)
    {
        string route = "/" + string.Join('/', call.Segments);
        System.Text.Json.Nodes.JsonNode? model = await call.Queries.QueryAsync(route, cancellationToken).ConfigureAwait(false);
        return model is null ? RemoteApiJson.Error(404, "Not found.") : RemoteApiJson.Ok(200, model);
    }

    /// <summary><c>/v1/macro/{id}/trigger</c>.</summary>
    public static async Task<RemoteApiResponse> TriggerAsync(RemoteApiCall call, CancellationToken cancellationToken)
    {
        Macros.MacroRunHandle handle = await call.Commands.RunMacroAsync(call.Segment(2), call.Request.RemoteAddress, cancellationToken).ConfigureAwait(false);
        return TriggerResponse(handle);
    }

    /// <summary>202 for a started run; 404 for an unknown id; 409 for another run that the engine refused at once.</summary>
    internal static RemoteApiResponse TriggerResponse(Macros.MacroRunHandle handle)
    {
        Macros.MacroRunResult? ended = handle.Completion.IsCompletedSuccessfully ? handle.Completion.Result : null;
        if (ended is not { Outcome: Macros.MacroRunOutcome.Rejected })
            return RemoteApiJson.Fields(202, w => RunFields(w, handle));

        if (ended.Validation?.Error == Macros.MacroValidationError.UnknownMacroId)
            return RemoteApiJson.Error(404, "Unknown macro.");

        string reason = RemoteApiJson.Camel((ended.Validation?.Error ?? Macros.MacroValidationError.None).ToString());
        return RemoteApiJson.Fields(409, w =>
        {
            RunFields(w, handle);
            w.WriteString("outcome", "rejected");
            w.WriteString("reason", reason);
        });
    }

    private static void RunFields(System.Text.Json.Utf8JsonWriter writer, Macros.MacroRunHandle handle)
    {
        writer.WriteString("runId", handle.RunId);
        writer.WriteString("correlationId", handle.CorrelationId);
    }

    /// <summary><c>/v1/macro/{id}/cancel</c>.</summary>
    public static async Task<RemoteApiResponse> CancelAsync(RemoteApiCall call, CancellationToken cancellationToken)
    {
        int cancelled = await call.Commands.CancelMacroAsync(call.Segment(2), cancellationToken).ConfigureAwait(false);
        return RemoteApiJson.Fields(200, w => w.WriteNumber("cancelled", cancelled));
    }

    /// <summary><c>/v1/macro_runs/cancel</c>.</summary>
    public static async Task<RemoteApiResponse> CancelAllAsync(RemoteApiCall call, CancellationToken cancellationToken)
    {
        int cancelled = await call.Commands.CancelAllMacroRunsAsync(cancellationToken).ConfigureAwait(false);
        return RemoteApiJson.Fields(200, w => w.WriteNumber("cancelled", cancelled));
    }

    /// <summary><c>PUT /v1/macro_variables/{name}</c> with <c>{"value": ...}</c>.</summary>
    public static async Task<RemoteApiResponse> SetVariableAsync(RemoteApiCall call, CancellationToken cancellationToken)
    {
        if (!RemoteApiJson.TryReadValueBody(call.Request.Body, out Macros.MacroValue value))
            return RemoteApiJson.Error(400, "The body must be a JSON object with a value that is null, a string, a number, or a boolean.");

        RemoteCommandResult result = await call.Commands.SetMacroVariableAsync(call.Segment(2), value, cancellationToken).ConfigureAwait(false);
        return result.Succeeded ? new RemoteApiResponse(204) : RemoteApiJson.Error(400, result.Error ?? "The variable was not set.");
    }
}

/// <summary>JSON for the remote API: camelCase bodies and the <c>{value}</c> body reader.</summary>
internal static class RemoteApiJson
{
    /// <summary>
    /// A query read model, written as it is with no reflection, so it is safe when trimmed. No body in this API uses reflection.
    /// </summary>
    public static RemoteApiResponse Ok(int statusCode, System.Text.Json.Nodes.JsonNode body)
    {
        ArgumentNullException.ThrowIfNull(body);
        return new(statusCode, body.ToJsonString());
    }

    /// <summary>A response with one JSON object whose properties <paramref name="fields"/> writes. No reflection, so it is safe when trimmed.</summary>
    public static RemoteApiResponse Fields(int statusCode, Action<System.Text.Json.Utf8JsonWriter> fields)
    {
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        using (var writer = new System.Text.Json.Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            fields(writer);
            writer.WriteEndObject();
        }

        return new RemoteApiResponse(statusCode, Encoding.UTF8.GetString(buffer.WrittenSpan));
    }

    /// <summary>A response with <c>{"error": message}</c>. The message is fixed text, never request data.</summary>
    public static RemoteApiResponse Error(int statusCode, string message) => Fields(statusCode, w => w.WriteString("error", message));

    /// <summary>The camelCase form of an enum member name.</summary>
    public static string Camel(string name) => System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(name);

    /// <summary>Reads <c>{"value": scalar}</c>. Ensures: false for a missing, non-object, or malformed body, a missing value, or a non-scalar value.</summary>
    public static bool TryReadValueBody(string? body, out Macros.MacroValue value)
    {
        value = Macros.MacroValue.None;
        if (string.IsNullOrWhiteSpace(body))
            return false;

        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(body);
            if (document.RootElement.ValueKind != System.Text.Json.JsonValueKind.Object
                || !document.RootElement.TryGetProperty("value", out System.Text.Json.JsonElement element))
                return false;

            value = Macros.MacroJson.ReadValue(element);
            return true;
        }
        catch (System.Text.Json.JsonException)
        {
            return false;
        }
    }
}

/// <summary>
/// Keeps the results of recently ended macro runs, so a remote client can read the outcome of a run it started (active runs alone forget it).
/// Fed from <c>IMacroAutomationService.RunStatusChanged</c> (events with a result). <see cref="RemoteMacroRunLogFeed"/> records; <see cref="RemoteQueryService"/> reads.
/// </summary>
public interface IRemoteMacroRunLog
{
    /// <summary>How many ended runs are kept; the oldest drops first.</summary>
    const int Capacity = 50;

    /// <summary>Ensures: thread-safe; a second result for the same run id replaces the first and counts as the newest.</summary>
    void Record(Macros.MacroRunResult result);

    /// <summary>Ensures: the kept result, or false.</summary>
    bool TryGet(Guid runId, out Macros.MacroRunResult? result);
}

/// <summary>In-memory <see cref="IRemoteMacroRunLog"/>, newest last. In DI (host <c>ControlServiceRegistration</c>).</summary>
public sealed class RemoteMacroRunLog : IRemoteMacroRunLog
{
    private readonly Lock _gate = new();
    private readonly List<Macros.MacroRunResult> _results = [];

    /// <inheritdoc />
    public void Record(Macros.MacroRunResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        lock (_gate)
        {
            _results.RemoveAll(kept => kept.RunId == result.RunId);
            _results.Add(result);
            if (_results.Count > IRemoteMacroRunLog.Capacity)
                _results.RemoveAt(0);
        }
    }

    /// <inheritdoc />
    public bool TryGet(Guid runId, out Macros.MacroRunResult? result)
    {
        lock (_gate)
        {
            result = _results.Find(kept => kept.RunId == runId);
            return result is not null;
        }
    }
}

/// <summary>
/// <see cref="IRemoteCommandService"/> over the macro engine and the dispatcher. Macro members go to <see cref="Macros.IMacroAutomationService"/> and
/// <see cref="Macros.IMacroVariableStore"/> only (I161); Look, playlist, and screen members go through <see cref="ICueDispatcher"/> (I118).
/// In DI (host <c>ControlServiceRegistration</c>); Gap: C634 (playlist take and screen enable are stubs).
/// </summary>
public sealed class RemoteCommandService(
    Macros.IMacroAutomationService macros,
    Macros.IMacroVariableStore variables,
    ICueDispatcher dispatcher) : IRemoteCommandService
{
    private readonly Macros.IMacroAutomationService _macros = macros;
    private readonly Macros.IMacroVariableStore _variables = variables;
    private readonly ICueDispatcher _dispatcher = dispatcher;

    /// <inheritdoc />
    public Task<Macros.MacroRunHandle> RunMacroAsync(string macroId, string? remoteAddress, CancellationToken cancellationToken = default)
    {
        string? detail = string.IsNullOrWhiteSpace(remoteAddress) ? null : remoteAddress;
        var request = new Macros.MacroRunRequest(macroId ?? string.Empty, Macros.MacroTriggerKind.Remote, detail);
        return Task.FromResult(_macros.Start(request, CancellationToken.None));
    }

    /// <inheritdoc />
    public Task<int> CancelMacroAsync(string macroId, CancellationToken cancellationToken = default) =>
        Task.FromResult(string.IsNullOrWhiteSpace(macroId) ? 0 : _macros.CancelAll(macroId));

    /// <inheritdoc />
    public Task<int> CancelAllMacroRunsAsync(CancellationToken cancellationToken = default)
    {
        // Copy first: a cancelled run leaves ActiveRuns while this loop runs.
        Macros.MacroRunStatus[] runs = [.. _macros.ActiveRuns];
        int cancelled = 0;
        foreach (Macros.MacroRunStatus run in runs)
        {
            if (_macros.Cancel(run.RunId))
                cancelled++;
        }

        return Task.FromResult(cancelled);
    }

    /// <inheritdoc />
    public Task<RemoteCommandResult> SetMacroVariableAsync(string name, Macros.MacroValue value, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(name))
            return Task.FromResult(new RemoteCommandResult(false, "The variable name is blank."));

        _variables.Apply(name, Macros.MacroVariableOperation.Set, value);
        return Task.FromResult(new RemoteCommandResult(true));
    }

    /// <inheritdoc />
    public Task<DispatchReceipt> MakeLookLiveAsync(string lookId, LiveCommandSource source, CancellationToken cancellationToken = default) =>
        _dispatcher.SetLookAsync(lookId, cancellationToken);

    /// <inheritdoc />
    public Task<DispatchReceipt> TakePlaylistItemAsync(string playlistId, string itemId, string? slideId, LiveCommandSource source, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException("Skeleton stub: remote playlist take (C634).");

    /// <inheritdoc />
    public Task<DispatchReceipt> SetScreenEnabledAsync(string screenId, bool enabled, LiveCommandSource source, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException("Skeleton stub: remote screen enable (C634).");
}
