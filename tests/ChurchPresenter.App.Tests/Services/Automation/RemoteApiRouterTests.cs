using System.Text.Json;
using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.App.Tests.Services.Automation;

/// <summary>The remote API router, token rule, and listener status (C634, C822). Enforces I170.</summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class RemoteApiRouterTests
{
    private const string Token = "0123456789abcdef0123456789abcdef";

    private static readonly Guid KnownRun = Guid.Parse("11111111-2222-3333-4444-555555555555");

    [TestMethod]
    [DataRow(Token, Token, true, DisplayName = "I170 equal tokens match")]
    [DataRow(Token, "0123456789ABCDEF0123456789abcdef", false, DisplayName = "I170 the compare is case-sensitive")]
    [DataRow(Token, "0123456789abcdef0123456789abcde", false, DisplayName = "I170 a shorter token fails")]
    [DataRow(Token, null, false, DisplayName = "I170 a missing token fails")]
    [DataRow(null, null, false, DisplayName = "I170 no expected token fails")]
    [DataRow(null, Token, false, DisplayName = "I170 no expected token fails for any sent token")]
    [DataRow("", "", false, DisplayName = "I170 empty tokens fail")]
    public void I170_token_matches(string? expected, string? sent, bool matches) =>
        Assert.AreEqual(matches, RemoteApiAuth.TokenMatches(expected, sent));

    [TestMethod]
    public void I170_the_token_compare_is_constant_time()
    {
        string source = File.ReadAllText(Path.Combine(
            Structure.RepoLocator.Root, "apps", "windows", "ChurchPresenter.Application", "Services", "Automation", "RemoteApi.cs"));

        StringAssert.Contains(source, "CryptographicOperations.FixedTimeEquals(");
    }

    [TestMethod]
    [DataRow("POST", DisplayName = "I170 POST trigger needs the token")]
    [DataRow("GET", DisplayName = "I170 the ProPresenter GET trigger needs the token")]
    public async Task I170_a_trigger_without_the_token_is_401_and_starts_nothing(string method)
    {
        var commands = new RecordingCommands();
        IRemoteApiRouter router = Router(commands);

        RemoteApiResponse missing = await router.HandleAsync(Request(method, "/v1/macro/m/trigger"));
        RemoteApiResponse wrong = await router.HandleAsync(Request(method, "/v1/macro/m/trigger", "wrong"));

        Assert.AreEqual(401, missing.StatusCode);
        Assert.AreEqual(401, wrong.StatusCode);
        Assert.IsEmpty(commands.Calls);
        Assert.IsFalse((missing.JsonBody ?? string.Empty).Contains(Token, StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow("POST", DisplayName = "I170 POST trigger with the token")]
    [DataRow("GET", DisplayName = "I170 GET trigger with the token")]
    public async Task I170_a_trigger_with_the_token_starts_the_macro_once_with_the_remote_address(string method)
    {
        var commands = new RecordingCommands();
        IRemoteApiRouter router = Router(commands);

        RemoteApiResponse response = await router.HandleAsync(Request(method, "/v1/macro/m/trigger", Token));

        Assert.AreEqual(202, response.StatusCode);
        Assert.AreEqual("run:m:10.0.0.5", Assert.ContainsSingle(commands.Calls));
        using JsonDocument body = JsonDocument.Parse(response.JsonBody!);
        Assert.AreEqual(commands.LastRunId, body.RootElement.GetProperty("runId").GetGuid());
        Assert.AreEqual("corr", body.RootElement.GetProperty("correlationId").GetString());
        Assert.IsFalse(response.JsonBody!.Contains(Token, StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task I170_the_token_header_name_is_case_insensitive()
    {
        var commands = new RecordingCommands();
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["x-churchpresenter-token"] = Token };

        RemoteApiResponse response = await Router(commands).HandleAsync(new RemoteApiRequest("POST", "/v1/macro/m/trigger", headers, null, null));

        Assert.AreEqual(202, response.StatusCode);
        Assert.AreEqual("run:m:", Assert.ContainsSingle(commands.Calls));
    }

    [TestMethod]
    public async Task I170_an_unknown_macro_id_is_404_after_the_engine_rejects_it()
    {
        var commands = new RecordingCommands { Outcome = MacroRunOutcome.Rejected, Rejection = MacroValidationError.UnknownMacroId };

        RemoteApiResponse response = await Router(commands).HandleAsync(Request("POST", "/v1/macro/nope/trigger", Token));

        Assert.AreEqual(404, response.StatusCode);
        Assert.AreEqual("run:nope:10.0.0.5", Assert.ContainsSingle(commands.Calls));
    }

    [TestMethod]
    public async Task I170_another_rejection_is_409_with_the_reason()
    {
        var commands = new RecordingCommands { Outcome = MacroRunOutcome.Rejected, Rejection = MacroValidationError.TooManyRuns };

        RemoteApiResponse response = await Router(commands).HandleAsync(Request("POST", "/v1/macro/m/trigger", Token));

        Assert.AreEqual(409, response.StatusCode);
        using JsonDocument body = JsonDocument.Parse(response.JsonBody!);
        Assert.AreEqual("tooManyRuns", body.RootElement.GetProperty("reason").GetString());
    }

    [TestMethod]
    public async Task I170_read_routes_need_no_token_and_unknown_paths_are_404_before_the_token_check()
    {
        IRemoteApiRouter router = Router(new RecordingCommands());

        Assert.AreEqual(200, (await router.HandleAsync(Request("GET", RemoteApiRoutes.Macros))).StatusCode);
        Assert.AreEqual(404, (await router.HandleAsync(Request("POST", "/v1/nothing"))).StatusCode);
        Assert.AreEqual(405, (await router.HandleAsync(Request("DELETE", RemoteApiRoutes.Macros))).StatusCode);
    }

    [TestMethod]
    [DataRow(RemoteApiRoutes.Macros, DisplayName = "I170 GET macros")]
    [DataRow(RemoteApiRoutes.MacroCollections, DisplayName = "I170 GET macro collections")]
    [DataRow(RemoteApiRoutes.MacroRuns, DisplayName = "I170 GET active runs")]
    [DataRow(RemoteApiRoutes.MacroVariables, DisplayName = "I170 GET macro variables")]
    [DataRow(RemoteApiRoutes.Timers, DisplayName = "I170 GET timers")]
    [DataRow("/v1/timers/t1", DisplayName = "I170 GET one timer")]
    public async Task I170_each_read_route_asks_the_query_service_once_without_a_token(string route)
    {
        var queries = new RecordingQueries();
        var commands = new RecordingCommands();

        RemoteApiResponse response = await Router(commands, queries).HandleAsync(Request("GET", route));

        Assert.AreEqual(200, response.StatusCode);
        Assert.AreEqual(route, Assert.ContainsSingle(queries.Routes));
        Assert.IsEmpty(commands.Calls);
        using JsonDocument body = JsonDocument.Parse(response.JsonBody!);
        Assert.AreEqual(route, body.RootElement.GetProperty("route").GetString());
    }

    [TestMethod]
    [DataRow(RemoteApiRoutes.Macros, DisplayName = "I170 LAN GET macros needs the token")]
    [DataRow(RemoteApiRoutes.MacroCollections, DisplayName = "I170 LAN GET macro collections needs the token")]
    [DataRow(RemoteApiRoutes.MacroRuns, DisplayName = "I170 LAN GET active runs needs the token")]
    [DataRow("/v1/macro_runs/11111111-2222-3333-4444-555555555555", DisplayName = "I170 LAN GET one run needs the token")]
    [DataRow(RemoteApiRoutes.MacroVariables, DisplayName = "I170 LAN GET macro variables needs the token")]
    [DataRow(RemoteApiRoutes.Timers, DisplayName = "I170 LAN GET timers needs the token")]
    [DataRow("/v1/timers/t1", DisplayName = "I170 LAN GET one timer needs the token")]
    public async Task I170_in_LAN_mode_a_read_without_the_token_is_401_and_reads_nothing(string route)
    {
        var queries = new RecordingQueries();
        RemoteApiRouter router = Router(new RecordingCommands(), queries, ApiBindMode.Lan);

        RemoteApiResponse? precheck = router.Precheck(Request("GET", route));
        RemoteApiResponse missing = await router.HandleAsync(Request("GET", route));
        RemoteApiResponse wrong = await router.HandleAsync(Request("GET", route, "wrong"));
        RemoteApiResponse accepted = await router.HandleAsync(Request("GET", route, Token));

        Assert.AreEqual(401, precheck?.StatusCode);
        Assert.AreEqual(401, missing.StatusCode);
        Assert.AreEqual(401, wrong.StatusCode);
        Assert.AreEqual(200, accepted.StatusCode);
        Assert.AreEqual(route, Assert.ContainsSingle(queries.Routes));
    }

    [TestMethod]
    public async Task I170_in_LAN_mode_the_check_order_stays_404_405_401()
    {
        RemoteApiRouter router = Router(new RecordingCommands(), bindMode: ApiBindMode.Lan);

        Assert.AreEqual(404, (await router.HandleAsync(Request("GET", "/v1/nothing"))).StatusCode);
        Assert.AreEqual(405, (await router.HandleAsync(Request("DELETE", RemoteApiRoutes.Timers))).StatusCode);
        Assert.AreEqual(401, (await router.HandleAsync(Request("GET", RemoteApiRoutes.Timers))).StatusCode);
    }

    [TestMethod]
    public async Task I170_a_LAN_listener_still_open_after_settings_moved_to_Localhost_needs_the_token_for_reads()
    {
        var queries = new RecordingQueries();
        RemoteApiRouter router = Router(new RecordingCommands(), queries, ApiBindMode.Localhost);

        RemoteApiRequest fromLan = Request("GET", RemoteApiRoutes.Timers) with { Listener = ApiBindMode.Lan };

        Assert.AreEqual(401, router.Precheck(fromLan)?.StatusCode);
        Assert.AreEqual(401, (await router.HandleAsync(fromLan)).StatusCode);
        Assert.IsEmpty(queries.Routes);
        Assert.AreEqual(200, (await router.HandleAsync(fromLan with { Headers = TokenHeaders() })).StatusCode);
    }

    [TestMethod]
    public async Task I170_a_Localhost_listener_serves_token_free_reads_while_settings_already_say_LAN()
    {
        var queries = new RecordingQueries();
        RemoteApiRouter router = Router(new RecordingCommands(), queries, ApiBindMode.Lan);

        RemoteApiResponse response = await router.HandleAsync(Request("GET", RemoteApiRoutes.Macros) with { Listener = ApiBindMode.Localhost });

        Assert.AreEqual(200, response.StatusCode);
        Assert.AreEqual(401, (await router.HandleAsync(Request("POST", "/v1/macro/m/trigger") with { Listener = ApiBindMode.Localhost })).StatusCode);
    }

    [TestMethod]
    [DataRow(true, 50001, "127.0.0.1:50001", DisplayName = "C822 status address for loopback")]
    [DataRow(false, 8080, "0.0.0.0:8080", DisplayName = "C822 status address for LAN")]
    public void C822_status_address_follows_the_plan(bool loopbackOnly, int port, string expected) =>
        Assert.AreEqual(expected, RemoteApiStatusSnapshot.AddressOf(new RemoteApiListenPlan(port, loopbackOnly)));

    [TestMethod]
    public void C822_a_port_in_use_is_named_and_any_other_failure_gives_its_type_only()
    {
        var inUse = new System.Net.Sockets.SocketException((int)System.Net.Sockets.SocketError.AddressAlreadyInUse);

        Assert.AreEqual(RemoteApiStatusSnapshot.PortInUse, RemoteApiStatusSnapshot.FailureKindOf(new IOException("Failed to bind", inUse)));
        Assert.AreEqual(RemoteApiStatusSnapshot.PortInUse, RemoteApiStatusSnapshot.FailureKindOf(new AddressInUseException()));
        Assert.AreEqual("InvalidOperationException", RemoteApiStatusSnapshot.FailureKindOf(new InvalidOperationException("C:\\secret\\path")));
    }

    [TestMethod]
    public void C822_the_status_tracker_raises_once_per_change_and_survives_a_throwing_handler()
    {
        var tracker = new RemoteApiStatusTracker();
        var seen = new List<RemoteApiStatusSnapshot>();
        tracker.Changed += (_, status) => seen.Add(status);
        tracker.Changed += (_, _) => throw new InvalidOperationException("reader is broken");
        var listening = new RemoteApiStatusSnapshot(RemoteApiState.Listening, "127.0.0.1:50001");

        Assert.AreEqual(RemoteApiStatusSnapshot.Off, tracker.Current);
        tracker.Set(listening);
        tracker.Set(listening with { });
        tracker.Set(RemoteApiStatusSnapshot.Off);

        CollectionAssert.AreEqual(new[] { listening, RemoteApiStatusSnapshot.Off }, seen);
        Assert.AreEqual(RemoteApiStatusSnapshot.Off, tracker.Current);
    }

    // Same type name as Kestrel's, which the test project cannot reference.
    private sealed class AddressInUseException : InvalidOperationException;

    private static Dictionary<string, string> TokenHeaders() =>
        new(StringComparer.OrdinalIgnoreCase) { [RemoteApiAuth.TokenHeader] = Token };

    [TestMethod]
    public async Task I170_an_unknown_bind_mode_fails_closed_and_needs_the_token_for_reads()
    {
        var queries = new RecordingQueries();
        RemoteApiRouter router = Router(new RecordingCommands(), queries, (ApiBindMode)99);

        RemoteApiResponse response = await router.HandleAsync(Request("GET", RemoteApiRoutes.Macros));

        Assert.AreEqual(401, response.StatusCode);
        Assert.IsEmpty(queries.Routes);
    }

    [TestMethod]
    public async Task I170_run_status_reads_a_known_run_and_404s_an_unknown_one()
    {
        var queries = new RecordingQueries();
        IRemoteApiRouter router = Router(new RecordingCommands(), queries);

        RemoteApiResponse known = await router.HandleAsync(Request("GET", $"/v1/macro_runs/{KnownRun}"));
        RemoteApiResponse unknown = await router.HandleAsync(Request("GET", $"/v1/macro_runs/{Guid.NewGuid()}"));

        Assert.AreEqual(200, known.StatusCode);
        Assert.AreEqual(404, unknown.StatusCode);
        Assert.AreEqual($"/v1/macro_runs/{KnownRun}", queries.Routes[0]);
    }

    [TestMethod]
    public async Task I170_cancel_with_the_token_cancels_the_macro_runs_and_reports_the_count()
    {
        var commands = new RecordingCommands { CancelCount = 2 };

        RemoteApiResponse response = await Router(commands).HandleAsync(Request("POST", "/v1/macro/m/cancel", Token));

        Assert.AreEqual(200, response.StatusCode);
        Assert.AreEqual("cancel:m", Assert.ContainsSingle(commands.Calls));
        using JsonDocument body = JsonDocument.Parse(response.JsonBody!);
        Assert.AreEqual(2, body.RootElement.GetProperty("cancelled").GetInt32());
    }

    [TestMethod]
    public async Task I170_cancel_all_runs_needs_the_token_and_is_not_read_as_a_run_id()
    {
        var commands = new RecordingCommands { CancelCount = 3 };
        IRemoteApiRouter router = Router(commands);

        RemoteApiResponse without = await router.HandleAsync(Request("POST", RemoteApiRoutes.CancelAllRuns));
        RemoteApiResponse with = await router.HandleAsync(Request("POST", RemoteApiRoutes.CancelAllRuns, Token));

        Assert.AreEqual(401, without.StatusCode);
        Assert.AreEqual(200, with.StatusCode);
        Assert.AreEqual("cancelAll", Assert.ContainsSingle(commands.Calls));
    }

    [TestMethod]
    public async Task I170_cancel_without_the_token_is_401_and_cancels_nothing()
    {
        var commands = new RecordingCommands();

        RemoteApiResponse response = await Router(commands).HandleAsync(Request("POST", "/v1/macro/m/cancel", "wrong"));

        Assert.AreEqual(401, response.StatusCode);
        Assert.IsEmpty(commands.Calls);
    }

    [TestMethod]
    [DataRow("{\"value\":\"blue\"}", DisplayName = "I170 a string value")]
    [DataRow("{\"value\":3}", DisplayName = "I170 a number value")]
    [DataRow("{\"value\":true}", DisplayName = "I170 a boolean value")]
    [DataRow("{\"value\":null}", DisplayName = "I170 a null value")]
    public async Task I170_set_variable_with_the_token_and_a_good_body_sets_it(string body)
    {
        var commands = new RecordingCommands();

        RemoteApiResponse response = await Router(commands).HandleAsync(Request("PUT", "/v1/macro_variables/mood", Token, body));

        Assert.AreEqual(204, response.StatusCode);
        Assert.AreEqual("set:mood", Assert.ContainsSingle(commands.Calls));
    }

    [TestMethod]
    public async Task I170_a_failed_set_variable_is_400_with_the_error()
    {
        var commands = new RecordingCommands { SetResult = new RemoteCommandResult(false, "The variable name is blank.") };

        RemoteApiResponse response = await Router(commands).HandleAsync(Request("PUT", "/v1/macro_variables/mood", Token, "{\"value\":1}"));

        Assert.AreEqual(400, response.StatusCode);
        StringAssert.Contains(response.JsonBody, "blank");
    }

    [TestMethod]
    [DataRow("GET", "/v1/nothing", null, null, 404, DisplayName = "I170 order: unknown path is 404 without a token")]
    [DataRow("POST", "/v1/macro/m", null, null, 404, DisplayName = "I170 order: a partial path is 404")]
    [DataRow("DELETE", "/v1/macro/m/trigger", null, null, 405, DisplayName = "I170 order: wrong method is 405 without a token")]
    [DataRow("POST", "/v1/macro_variables/x", null, "not json", 405, DisplayName = "I170 order: 405 comes before the body")]
    [DataRow("PUT", "/v1/macro_variables/x", null, "not json", 401, DisplayName = "I170 order: a bad body without a token is 401")]
    [DataRow("PUT", "/v1/macro_variables/x", "wrong", "not json", 401, DisplayName = "I170 order: a bad body with a wrong token is 401")]
    [DataRow("PUT", "/v1/macro_variables/x", Token, "not json", 400, DisplayName = "I170 order: a bad body with the token is 400")]
    [DataRow("PUT", "/v1/macro_variables/x", Token, null, 400, DisplayName = "I170 order: a missing body is 400")]
    [DataRow("PUT", "/v1/macro_variables/x", Token, "[1]", 400, DisplayName = "I170 order: a non-object body is 400")]
    [DataRow("PUT", "/v1/macro_variables/x", Token, "{\"other\":1}", 400, DisplayName = "I170 order: a body with no value is 400")]
    [DataRow("PUT", "/v1/macro_variables/x", Token, "{\"value\":[1]}", 400, DisplayName = "I170 order: a non-scalar value is 400")]
    public async Task I170_the_check_order_is_404_405_401_400_and_nothing_is_called(string method, string path, string? token, string? body, int status)
    {
        var commands = new RecordingCommands();
        var queries = new RecordingQueries();

        RemoteApiResponse response = await Router(commands, queries).HandleAsync(Request(method, path, token, body));

        Assert.AreEqual(status, response.StatusCode);
        Assert.IsEmpty(commands.Calls);
        Assert.IsEmpty(queries.Routes);
    }

    [TestMethod]
    public async Task I170_no_stored_token_refuses_every_state_change()
    {
        var commands = new RecordingCommands();
        var router = new RemoteApiRouter(new RecordingQueries(), commands, new TokenSettings(token: null));

        RemoteApiResponse response = await router.HandleAsync(Request("POST", "/v1/macro/m/trigger", Token));

        Assert.AreEqual(401, response.StatusCode);
        Assert.IsEmpty(commands.Calls);
    }

    [TestMethod]
    public async Task I170_the_router_reads_the_current_token_on_each_request()
    {
        var settings = new TokenSettings(Token);
        var commands = new RecordingCommands();
        var router = new RemoteApiRouter(new RecordingQueries(), commands, settings);

        settings.Token = "fedcba9876543210fedcba9876543210";
        RemoteApiResponse old = await router.HandleAsync(Request("POST", "/v1/macro/m/trigger", Token));

        Assert.AreEqual(401, old.StatusCode);
        Assert.IsEmpty(commands.Calls);
    }

    [TestMethod]
    public async Task I170_a_service_exception_is_500_with_no_detail()
    {
        var commands = new RecordingCommands { Throw = new InvalidOperationException("secret detail " + Token) };

        RemoteApiResponse response = await Router(commands).HandleAsync(Request("POST", "/v1/macro/m/trigger", Token));

        Assert.AreEqual(500, response.StatusCode);
        Assert.IsFalse(response.JsonBody!.Contains("secret", StringComparison.Ordinal));
        Assert.IsFalse(response.JsonBody!.Contains(Token, StringComparison.Ordinal));
    }

    [TestMethod]
    public void I120_the_listen_plan_is_off_by_default_and_loopback_unless_lan()
    {
        Assert.IsNull(RemoteApiListenPlan.For(new ApiHostOptions()));
        Assert.AreEqual(new RemoteApiListenPlan(50001, true), RemoteApiListenPlan.For(new ApiHostOptions { Enabled = true }));
        Assert.AreEqual(new RemoteApiListenPlan(8080, false), RemoteApiListenPlan.For(new ApiHostOptions { Enabled = true, BindMode = ApiBindMode.Lan, HttpPort = 8080 }));
        Assert.AreEqual(new RemoteApiListenPlan(50001, true), RemoteApiListenPlan.For(new ApiHostOptions { Enabled = true, BindMode = (ApiBindMode)99 }));
        Assert.IsNull(RemoteApiListenPlan.For(new ApiHostOptions { Enabled = true, HttpPort = 0 }));
    }

    [TestMethod]
    public void I120_a_restart_happens_only_when_the_plan_changes()
    {
        var running = RemoteApiListenPlan.For(new ApiHostOptions { Enabled = true, RemoteApiToken = Token });
        var newToken = RemoteApiListenPlan.For(new ApiHostOptions { Enabled = true, RemoteApiToken = "x" + Token });
        var lan = RemoteApiListenPlan.For(new ApiHostOptions { Enabled = true, BindMode = ApiBindMode.Lan });
        var port = RemoteApiListenPlan.For(new ApiHostOptions { Enabled = true, HttpPort = 50010 });
        var tcpPort = RemoteApiListenPlan.For(new ApiHostOptions { Enabled = true, TcpPort = 50020 });

        Assert.IsFalse(RemoteApiListenPlan.NeedsRestart(running, newToken));
        Assert.IsFalse(RemoteApiListenPlan.NeedsRestart(running, tcpPort));
        Assert.IsTrue(RemoteApiListenPlan.NeedsRestart(running, lan));
        Assert.IsTrue(RemoteApiListenPlan.NeedsRestart(running, port));
        Assert.IsTrue(RemoteApiListenPlan.NeedsRestart(running, null));
        Assert.IsTrue(RemoteApiListenPlan.NeedsRestart(null, running));
        Assert.IsFalse(RemoteApiListenPlan.NeedsRestart(null, null));
    }

    [TestMethod]
    [DataRow("POST", "/v1/macro/m/trigger/", 404, DisplayName = "I170 path: a trailing slash is 404")]
    [DataRow("POST", "/v1//macro/m/trigger", 404, DisplayName = "I170 path: an empty segment is 404")]
    [DataRow("POST", "//v1/macro/m/trigger", 404, DisplayName = "I170 path: a leading double slash is 404")]
    [DataRow("POST", "v1/macro/m/trigger", 404, DisplayName = "I170 path: a relative path is 404")]
    [DataRow("POST", "/V1/MACRO/m/TRIGGER", 404, DisplayName = "I170 path: upper case is 404")]
    [DataRow("POST", "/v1/macro/a%2Fb/trigger", 404, DisplayName = "I170 path: an encoded slash in an id is 404")]
    [DataRow("POST", "/v1/macro/a/b/trigger", 404, DisplayName = "I170 path: a decoded slash in an id is 404")]
    [DataRow("POST", "/v1/macro/a\u0001/trigger", 404, DisplayName = "I170 path: a control character in an id is 404")]
    [DataRow("POST", "/v1/macro/m/trigger?x=1", 404, DisplayName = "I170 path: a query in the path is not matched")]
    [DataRow("HEAD", "/v1/macro/m/trigger", 405, DisplayName = "I170 method: HEAD is 405")]
    [DataRow("OPTIONS", "/v1/macro/m/trigger", 405, DisplayName = "I170 method: OPTIONS is 405")]
    [DataRow("post", "/v1/macro/m/trigger", 405, DisplayName = "I170 method: a lower-case method is 405")]
    [DataRow("HEAD", "/v1/macros", 405, DisplayName = "I170 method: HEAD on a read route is 405")]
    [DataRow("PUT", "/v1/macro_runs/cancel", 405, DisplayName = "I170 method: PUT on cancel-all is 405")]
    public async Task I170_path_and_method_tricks_with_the_token_call_no_service(string method, string path, int status)
    {
        var commands = new RecordingCommands();
        var queries = new RecordingQueries();
        RemoteApiRouter router = Router(commands, queries);

        RemoteApiResponse response = await router.HandleAsync(Request(method, path, Token, "{\"value\":1}"));

        Assert.AreEqual(status, response.StatusCode);
        Assert.AreEqual(status, router.Precheck(Request(method, path, Token))!.StatusCode);
        Assert.IsEmpty(commands.Calls);
        Assert.IsEmpty(queries.Routes);
    }

    [TestMethod]
    public void I170_precheck_passes_a_good_request_and_refuses_without_reading_the_body()
    {
        RemoteApiRouter router = Router(new RecordingCommands());

        Assert.IsNull(router.Precheck(Request("PUT", "/v1/macro_variables/x", Token)));
        Assert.IsNull(router.Precheck(Request("GET", RemoteApiRoutes.Macros)));
        Assert.AreEqual(401, router.Precheck(Request("PUT", "/v1/macro_variables/x", null, "not json"))!.StatusCode);
    }

    [TestMethod]
    public async Task I170_a_client_that_goes_away_gets_no_response_and_no_500()
    {
        using var gone = new CancellationTokenSource();
        await gone.CancelAsync();
        var commands = new RecordingCommands { Throw = new OperationCanceledException(gone.Token) };

        await Assert.ThrowsAsync<OperationCanceledException>(() => Router(commands).HandleAsync(Request("POST", "/v1/macro/m/trigger", Token), gone.Token));
    }

    [TestMethod]
    public async Task I170_a_cancel_that_is_not_the_client_is_a_500()
    {
        var commands = new RecordingCommands { Throw = new OperationCanceledException() };

        RemoteApiResponse response = await Router(commands).HandleAsync(Request("POST", "/v1/macro/m/trigger", Token));

        Assert.AreEqual(500, response.StatusCode);
    }

    [TestMethod]
    [DataRow("localhost", true, true, DisplayName = "Host: localhost in loopback mode")]
    [DataRow("LOCALHOST:50001", true, true, DisplayName = "Host: localhost with a port, any case")]
    [DataRow("127.0.0.1:50001", true, true, DisplayName = "Host: 127.0.0.1 with a port")]
    [DataRow("[::1]:50001", true, true, DisplayName = "Host: [::1] with a port")]
    [DataRow("[::1]", true, true, DisplayName = "Host: [::1]")]
    [DataRow("evil.example:50001", true, false, DisplayName = "Host: a DNS name in loopback mode is refused")]
    [DataRow("localhost.evil.example", true, false, DisplayName = "Host: a name that starts with localhost is refused")]
    [DataRow("192.168.1.20:50001", true, false, DisplayName = "Host: a LAN address in loopback mode is refused")]
    [DataRow("STAGE-PC", true, false, DisplayName = "Host: the machine name in loopback mode is refused")]
    [DataRow("", true, false, DisplayName = "Host: blank is refused")]
    [DataRow(null, false, false, DisplayName = "Host: missing is refused in LAN mode")]
    [DataRow("192.168.1.20:50001", false, true, DisplayName = "Host: an IPv4 literal in LAN mode")]
    [DataRow("[fe80::1]:50001", false, true, DisplayName = "Host: an IPv6 literal in LAN mode")]
    [DataRow("stage-pc:50001", false, true, DisplayName = "Host: the machine name in LAN mode, any case")]
    [DataRow("evil.example", false, false, DisplayName = "Host: another DNS name in LAN mode is refused")]
    [DataRow("10.1", false, false, DisplayName = "Host: a short numeric name is not an address literal")]
    [DataRow("[::1", false, false, DisplayName = "Host: an open bracket is refused")]
    [DataRow("stage-pc.local:50001", false, true, DisplayName = "Host: an mDNS .local name in LAN mode")]
    [DataRow("other-pc.LOCAL", false, true, DisplayName = "Host: any .local name in LAN mode, any case")]
    [DataRow(".local", false, false, DisplayName = "Host: a bare .local is refused")]
    [DataRow("stage-pc.local", true, false, DisplayName = "Host: a .local name in loopback mode is refused")]
    [DataRow("stage-pc.church.lan:50001", false, true, DisplayName = "Host: the FQDN in LAN mode")]
    [DataRow("stage-pc.church.lan.", false, true, DisplayName = "Host: the FQDN with a trailing dot")]
    [DataRow("Stage-Dns", false, true, DisplayName = "Host: the DNS host name in LAN mode")]
    [DataRow("stage-pc.church.lan.evil.example", false, false, DisplayName = "Host: a name that starts with the FQDN is refused")]
    public void Host_header_rule_blocks_dns_rebinding(string? host, bool loopbackOnly, bool allowed) =>
        Assert.AreEqual(allowed, RemoteApiHostHeader.IsAllowed(host, loopbackOnly, "STAGE-PC", "stage-dns", "stage-pc.church.lan", null));

    [TestMethod]
    [DataRow("0123456789abcdef0123456789abcdef", true, DisplayName = "I170 token rule: 32 hex characters")]
    [DataRow("0123456789abcdef0123456789abcde", false, DisplayName = "I170 token rule: 31 characters")]
    [DataRow("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", false, DisplayName = "I170 token rule: one repeated character")]
    [DataRow("0123456789abcdef 123456789abcdef0", false, DisplayName = "I170 token rule: a space")]
    [DataRow("0123456789abcdef\u0007123456789abcdef0", false, DisplayName = "I170 token rule: a control character")]
    [DataRow(null, false, DisplayName = "I170 token rule: null")]
    public void I170_token_rule(string? token, bool strong) =>
        Assert.AreEqual(strong, ControlSettingsRules.IsStrongToken(token));

    private static RemoteApiRouter Router(RecordingCommands commands, RecordingQueries? queries = null, ApiBindMode bindMode = ApiBindMode.Localhost) =>
        new(queries ?? new RecordingQueries(), commands, new TokenSettings(Token) { BindMode = bindMode });

    private static RemoteApiRequest Request(string method, string path, string? token = null, string? body = null)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (token is not null)
            headers[RemoteApiAuth.TokenHeader] = token;

        return new RemoteApiRequest(method, path, headers, body, "10.0.0.5");
    }

    private sealed class RecordingQueries : IRemoteQueryService
    {
        public List<string> Routes { get; } = [];

        public Task<System.Text.Json.Nodes.JsonNode?> QueryAsync(string route, CancellationToken cancellationToken = default)
        {
            Routes.Add(route);
            bool unknownRun = route.StartsWith("/v1/macro_runs/", StringComparison.Ordinal) && !route.EndsWith(KnownRun.ToString(), StringComparison.Ordinal);
            return Task.FromResult<System.Text.Json.Nodes.JsonNode?>(unknownRun ? null : new System.Text.Json.Nodes.JsonObject { ["route"] = route });
        }
    }

    private sealed class RecordingCommands : IRemoteCommandService
    {
        public List<string> Calls { get; } = [];

        public MacroRunOutcome Outcome { get; init; } = MacroRunOutcome.Completed;

        public MacroValidationError Rejection { get; init; }

        public int CancelCount { get; init; }

        public RemoteCommandResult SetResult { get; init; } = new(true);

        public Exception? Throw { get; init; }

        public Guid LastRunId { get; private set; }

        public Task<MacroRunHandle> RunMacroAsync(string macroId, string? remoteAddress, CancellationToken cancellationToken = default)
        {
            if (Throw is not null)
                throw Throw;

            Calls.Add($"run:{macroId}:{remoteAddress}");
            LastRunId = Guid.NewGuid();
            var validation = Outcome == MacroRunOutcome.Rejected ? new MacroValidationResult(Rejection) : null;
            var result = new MacroRunResult(LastRunId, macroId, "corr", Outcome, [], validation);
            var completion = Outcome == MacroRunOutcome.Rejected ? Task.FromResult(result) : new TaskCompletionSource<MacroRunResult>().Task;
            return Task.FromResult(new MacroRunHandle(LastRunId, "corr", completion));
        }

        public Task<int> CancelMacroAsync(string macroId, CancellationToken cancellationToken = default)
        {
            Calls.Add($"cancel:{macroId}");
            return Task.FromResult(CancelCount);
        }

        public Task<int> CancelAllMacroRunsAsync(CancellationToken cancellationToken = default)
        {
            Calls.Add("cancelAll");
            return Task.FromResult(CancelCount);
        }

        public Task<RemoteCommandResult> SetMacroVariableAsync(string name, MacroValue value, CancellationToken cancellationToken = default)
        {
            Calls.Add($"set:{name}");
            return Task.FromResult(SetResult);
        }

        public Task<DispatchReceipt> MakeLookLiveAsync(string lookId, LiveCommandSource source, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<DispatchReceipt> TakePlaylistItemAsync(string playlistId, string itemId, string? slideId, LiveCommandSource source, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<DispatchReceipt> SetScreenEnabledAsync(string screenId, bool enabled, LiveCommandSource source, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class TokenSettings(string? token) : IControlSettingsStore
    {
        public string? Token { get; set; } = token;

        public ApiBindMode BindMode { get; set; } = ApiBindMode.Localhost;

        public ControlSettings Current => new() { RemoteApi = new ApiHostOptions { Enabled = true, BindMode = BindMode, RemoteApiToken = Token } };

        public event EventHandler<ControlSettings>? Changed
        {
            add { }
            remove { }
        }

        public Task<ControlSettings> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(Current);

        public Task SaveAsync(ControlSettings settings, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<string> GetOrCreateApiTokenAsync(CancellationToken cancellationToken = default) => Task.FromResult(Token!);

        public Task<string> RegenerateApiTokenAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
