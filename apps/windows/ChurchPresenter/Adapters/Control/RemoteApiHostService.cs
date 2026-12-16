using System.Text;
using ChurchPresenter.Services.Automation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ChurchPresenter.Adapters.Control;

/// <summary>
/// Host transport for the remote API on ASP.NET Core Kestrel (decided: Kestrel, C634). A thin adapter: it turns each HTTP request into a
/// <see cref="RemoteApiRequest"/>, asks <see cref="IRemoteApiRouter"/>, and writes the <see cref="RemoteApiResponse"/> back. It holds no route, token,
/// Host, or macro rule (I170): the Host rule is <see cref="RemoteApiHostHeader"/>, the route and token rules are the router's.
/// One catch-all request delegate, no MVC, no endpoint routing, no reflection binding (Release publishes trimmed).
/// Requires: <paramref name="router"/> is the only path to state. Ensures: the bind follows <see cref="RemoteApiListenPlan"/> (Localhost:
/// <c>ListenLocalhost</c>, 127.0.0.1 and ::1; Lan: <c>ListenAnyIP</c>); at most <see cref="MaxConnections"/> connections; per request the order
/// of <see cref="IApiHostService.StartAsync"/>; a settings change restarts the listener only when the plan of the store's current settings changes;
/// StopAsync ends open requests within <see cref="ShutdownTimeout"/>; DisposeAsync takes at most <see cref="DisposeTimeout"/>.
/// Ensures: each request carries the bind mode of the listener that received it (<see cref="RemoteApiRequest.Listener"/>), so the token rule follows
/// that listener during a restart; <see cref="IRemoteApiStatus"/> reports Starting, Listening, Failed (with <see cref="RemoteApiStatusSnapshot.PortInUse"/>
/// or the exception type), and Off after a stop or when the settings turn the API off.
/// Gap: C634 (no TCP listener).
/// </summary>
public sealed class RemoteApiHostService(
    IRemoteApiRouter router,
    IControlSettingsStore settings,
    ILogger<RemoteApiHostService> logger) : IApiHostService, IRemoteApiStatus, IAsyncDisposable
{
    /// <summary>How long a stop waits for open requests.</summary>
    public static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(5);

    /// <summary>How long a dispose waits before it gives up on a clean stop.</summary>
    public static readonly TimeSpan DisposeTimeout = TimeSpan.FromSeconds(2);

    /// <summary>The most open connections; a remote API for a few control surfaces needs no more.</summary>
    public const int MaxConnections = 32;

    private readonly IRemoteApiRouter _router = router;
    private readonly IControlSettingsStore _settings = settings;
    private readonly ILogger<RemoteApiHostService> _logger = logger;
    private readonly RemoteApiStatusTracker _status = new();

    // Read once, with no DNS query: the NetBIOS name, the DNS host name, and the host name with the primary DNS suffix (the FQDN).
    private static readonly Lazy<string[]> LocalNames = new(ReadLocalNames);

    // Not disposed: a restart queued by a settings event can still wait on it after DisposeAsync, and must exit quietly.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private WebApplication? _app;
    private RemoteApiListenPlan? _running;
    private volatile bool _following;
    private volatile bool _disposed;

    // The plan whose last start failed. A settings save with the same plan does not retry it, so the status does not flicker on unrelated saves.
    private RemoteApiListenPlan? _failedPlan;

    /// <inheritdoc />
    public RemoteApiStatusSnapshot Current => _status.Current;

    /// <inheritdoc />
    public event EventHandler<RemoteApiStatusSnapshot>? Changed
    {
        add => _status.Changed += value;
        remove => _status.Changed -= value;
    }

    /// <inheritdoc />
    public async Task StartAsync(ApiHostOptions options, CancellationToken cancellationToken = default)
    {
        if (_disposed)
            return;

        Follow(true);
        try
        {
            await ApplyAsync(RemoteApiListenPlan.For(options), fromSettings: false, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            LogFailure("start", ex);
        }
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        Follow(false);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await StopCoreAsync(cancellationToken).ConfigureAwait(false);
            _failedPlan = null;
            _status.Set(RemoteApiStatusSnapshot.Off);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;

        _disposed = true;
        using var bounded = new CancellationTokenSource(DisposeTimeout);
        try
        {
            await StopAsync(bounded.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The bound passed; a start that still holds the gate sees _disposed and stops its own listener.
        }
    }

    private void Follow(bool follow)
    {
        if (follow == _following)
            return;

        _following = follow;
        if (follow)
            _settings.Changed += OnSettingsChanged;
        else
            _settings.Changed -= OnSettingsChanged;
    }

    private void OnSettingsChanged(object? sender, ControlSettings changed) => _ = RestartAsync();

    private async Task RestartAsync()
    {
        try
        {
            await ApplyAsync(null, fromSettings: true, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            if (!_disposed)
                LogFailure("restart", ex);
        }
    }

    private async Task ApplyAsync(RemoteApiListenPlan? requested, bool fromSettings, CancellationToken cancellationToken)
    {
        // The token save below raises Changed again; RestartAsync then waits here and finds the plan unchanged.
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // A restart queued before StopAsync or DisposeAsync must not start the listener again.
            if (_disposed || (fromSettings && !_following))
                return;

            // A restart reads the store now, inside the gate, so a later event never loses to an earlier one.
            RemoteApiListenPlan? plan = fromSettings ? RemoteApiListenPlan.For(_settings.Current.RemoteApi) : requested;
            if (!NeedsApply(plan, fromSettings))
                return;

            await StopCoreAsync(cancellationToken).ConfigureAwait(false);
            if (plan is not null)
                await StartCoreAsync(plan, cancellationToken).ConfigureAwait(false);

            if (_disposed)
                await StopCoreAsync(CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Ensures: a null plan clears the failed plan and reports Off; false when the plan is already running, or when a settings save repeats the plan
    /// whose start failed (an explicit <see cref="StartAsync"/>, a port or bind change, or turning the API off and on retries it). Runs inside the gate.
    /// </summary>
    private bool NeedsApply(RemoteApiListenPlan? plan, bool fromSettings)
    {
        if (plan is null)
        {
            _failedPlan = null;
            _status.Set(RemoteApiStatusSnapshot.Off);
        }

        bool repeatsFailure = fromSettings && plan is not null && plan == _failedPlan;
        return RemoteApiListenPlan.NeedsRestart(_running, plan) && !repeatsFailure;
    }

    private async Task StartCoreAsync(RemoteApiListenPlan plan, CancellationToken cancellationToken)
    {
        WebApplication? app = null;
        string address = RemoteApiStatusSnapshot.AddressOf(plan);
        _status.Set(new RemoteApiStatusSnapshot(RemoteApiState.Starting, address));
        try
        {
            // Throws when the settings file did not read: the API then stays off (C822).
            await _settings.GetOrCreateApiTokenAsync(cancellationToken).ConfigureAwait(false);
            app = Build(plan);
            await app.StartAsync(cancellationToken).ConfigureAwait(false);
            _app = app;
            _running = plan;
            _failedPlan = null;
            _status.Set(new RemoteApiStatusSnapshot(RemoteApiState.Listening, address));
            _logger.LogInformation("Remote API listening on port {Port} ({Scope}).", plan.HttpPort, plan.LoopbackOnly ? "loopback" : "LAN");
        }
        catch (Exception ex)
        {
            // Any failure (a port in use, no token) leaves the API off; the app and the local show run on.
            LogFailure("start on port " + plan.HttpPort.ToString(System.Globalization.CultureInfo.InvariantCulture), ex);
            _failedPlan = plan;
            _status.Set(new RemoteApiStatusSnapshot(RemoteApiState.Failed, address, RemoteApiStatusSnapshot.FailureKindOf(ex)));
            if (app is not null)
                await DisposeQuietlyAsync(app).ConfigureAwait(false);
        }
    }

    private async Task StopCoreAsync(CancellationToken cancellationToken)
    {
        WebApplication? app = _app;
        _app = null;
        _running = null;
        if (app is null)
            return;

        // Off only when a listener closes, so a retry after a failure goes Failed, Starting, then its result, with no Off between.
        _status.Set(RemoteApiStatusSnapshot.Off);

        try
        {
            await app.StopAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await DisposeQuietlyAsync(app).ConfigureAwait(false);
        }
    }

    private static string[] ReadLocalNames()
    {
        var names = new List<string> { Environment.MachineName };
        try
        {
            string host = System.Net.Dns.GetHostName();
            string domain = System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().DomainName;
            names.Add(host);
            if (!string.IsNullOrWhiteSpace(domain))
                names.Add(host + "." + domain.TrimStart('.'));
        }
        catch (Exception ex) when (ex is System.Net.Sockets.SocketException or System.Net.NetworkInformation.NetworkInformationException)
        {
            // The machine name alone still works.
        }

        return [.. names.Where(name => !string.IsNullOrWhiteSpace(name)).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    private async Task DisposeQuietlyAsync(WebApplication app)
    {
        try
        {
            await app.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogDebug("Remote API listener dispose failed ({ErrorType}).", ex.GetType().Name);
        }
    }

    // The exception type only: a message can hold a path or request data.
    private void LogFailure(string action, Exception ex) =>
        _logger.LogWarning("Remote API {Action} failed ({ErrorType}); the API stays off.", action, ex.GetType().Name);

    private WebApplication Build(RemoteApiListenPlan plan)
    {
        // CreateEmptyBuilder reads no ASPNETCORE_URLS, appsettings, or command line, so only the plan decides the bind.
        WebApplicationBuilder builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.WebHost.UseKestrelCore();
        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            kestrel.AddServerHeader = false;
            kestrel.Limits.MaxRequestBodySize = RemoteApiRoutes.MaxBodyBytes;
            kestrel.Limits.MaxConcurrentConnections = MaxConnections;
            if (plan.LoopbackOnly)
                kestrel.ListenLocalhost(plan.HttpPort);
            else
                kestrel.ListenAnyIP(plan.HttpPort);
        });
        builder.Services.Configure<HostOptions>(host => host.ShutdownTimeout = ShutdownTimeout);

        WebApplication app = builder.Build();
        app.Run(context => HandleAsync(context, plan.LoopbackOnly));
        return app;
    }

    private async Task HandleAsync(HttpContext context, bool loopbackOnly)
    {
        try
        {
            await HandleCoreAsync(context, loopbackOnly).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // The client went away: no response and no log line.
        }
    }

    private async Task HandleCoreAsync(HttpContext context, bool loopbackOnly)
    {
        if (!RemoteApiHostHeader.IsAllowed(context.Request.Host.Value, loopbackOnly, LocalNames.Value))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        // Route and token first, so a client without the token never gets a body read or a 413.
        // The request carries this listener's bind mode, so its token rule never follows a later settings change.
        RemoteApiRequest head = RemoteApiHttp.ToRequest(context, loopbackOnly ? ApiBindMode.Localhost : ApiBindMode.Lan);
        RemoteApiResponse? refused = _router.Precheck(head);
        if (refused is not null)
        {
            await RemoteApiHttp.WriteAsync(context.Response, refused, context.RequestAborted).ConfigureAwait(false);
            return;
        }

        (bool read, string? body) = await RemoteApiHttp.TryReadBodyAsync(context).ConfigureAwait(false);
        if (!read)
            return;

        RemoteApiResponse response = await _router.HandleAsync(head with { Body = body }, context.RequestAborted).ConfigureAwait(false);
        await RemoteApiHttp.WriteAsync(context.Response, response, context.RequestAborted).ConfigureAwait(false);
    }
}

/// <summary>Request and response conversion between Kestrel and <see cref="RemoteApiRequest"/> / <see cref="RemoteApiResponse"/>. No route logic.</summary>
internal static class RemoteApiHttp
{
    /// <summary>
    /// The UTF-8 body, or null when there is none. Ensures: a declared or streamed body above <see cref="RemoteApiRoutes.MaxBodyBytes"/> sets the
    /// status to 413 (Kestrel's <see cref="BadHttpRequestException"/> for a chunked body) and returns false.
    /// </summary>
    public static async Task<(bool Read, string? Body)> TryReadBodyAsync(HttpContext context)
    {
        if (context.Request.ContentLength > RemoteApiRoutes.MaxBodyBytes)
        {
            context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
            return (false, null);
        }

        try
        {
            using var reader = new StreamReader(context.Request.Body, Encoding.UTF8);
            string text = await reader.ReadToEndAsync(context.RequestAborted).ConfigureAwait(false);
            return (true, text.Length == 0 ? null : text);
        }
        catch (BadHttpRequestException ex)
        {
            context.Response.StatusCode = ex.StatusCode;
            return (false, null);
        }
    }

    /// <summary>
    /// The transport-neutral request without its body, tagged with the receiving listener's <paramref name="listener"/> bind mode.
    /// Kestrel has already percent-decoded the path once (it keeps <c>%2F</c>).
    /// </summary>
    public static RemoteApiRequest ToRequest(HttpContext context, ApiBindMode listener)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, Microsoft.Extensions.Primitives.StringValues> header in context.Request.Headers)
            headers[header.Key] = header.Value.ToString();

        return new RemoteApiRequest(
            context.Request.Method.ToUpperInvariant(),
            context.Request.Path.Value ?? "/",
            headers,
            null,
            context.Connection.RemoteIpAddress?.ToString(),
            listener);
    }

    /// <summary>Writes the status and the JSON body, when any.</summary>
    public static async Task WriteAsync(HttpResponse response, RemoteApiResponse result, CancellationToken cancellationToken)
    {
        response.StatusCode = result.StatusCode;
        if (result.JsonBody is null)
            return;

        response.ContentType = "application/json; charset=utf-8";
        await response.WriteAsync(result.JsonBody, Encoding.UTF8, cancellationToken).ConfigureAwait(false);
    }
}
