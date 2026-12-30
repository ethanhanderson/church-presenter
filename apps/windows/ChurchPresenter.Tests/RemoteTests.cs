using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using ChurchPresenter.Commands;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;

namespace ChurchPresenter.Tests;

/// <summary>The remote control over a real connection on this computer: keys, roles, the page of a phone, and requests that are wrong.</summary>
[TestClass, DoNotParallelize]
public sealed class RemoteTests
{
    static LiveState Live => LiveState.Current;
    readonly SemaphoreSlim _ui = new(1);
    readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(20) };
    string _root = "";

    [TestInitialize]
    public void Start()
    {
        _root = Path.Combine(Path.GetTempPath(), "cp-tests", Guid.NewGuid().ToString("N"));
        Editor.Forget();
        AppLibrary.Open(new LibraryPaths(_root));
        Assert.AreEqual("", AppLibrary.Problem);
        Assert.IsFalse(Remote.IsOn, "A new library is closed to the network.");
        (AgentAccess.CanEdit, AgentAccess.CanGoLive) = (true, false);
        RemoteServer.LongestWait = TimeSpan.FromSeconds(1);
        // The work of the app runs one at a time, as on its UI thread.
        RemoteServer.Start(async work => { await _ui.WaitAsync(); try { return await work(); } finally { _ui.Release(); } });
        Remote.UsePort(0);
        Remote.Turn(true);
        Assert.AreEqual("", Remote.Problem);
    }

    [TestCleanup]
    public void Stop()
    {
        RemoteServer.Stop();
        Remote.Wait(false);
        Remote.Now = Remote.Usual;
        _http.Dispose();
        (AgentAccess.CanEdit, AgentAccess.CanGoLive) = (true, false);
        AppLibrary.Close();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    async Task<(int Status, JsonNode? Body)> Ask(string method, string path, string key = "", string? body = null, string? origin = null)
    {
        using var ask = new HttpRequestMessage(new(method), $"http://127.0.0.1:{RemoteServer.Port}/api/{path}");
        if (key.Length > 0) ask.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        if (origin is not null) ask.Headers.Add("Origin", origin);
        if (body is not null) ask.Content = new StringContent(body);
        using var answer = await _http.SendAsync(ask);
        return ((int)answer.StatusCode, answer.Content.Headers.ContentType?.MediaType == "application/json" ? JsonNode.Parse(await answer.Content.ReadAsStringAsync()) : null);
    }

    async Task<JsonNode> Good(string method, string path, string key, string? body = null)
    {
        var (status, answer) = await Ask(method, path, key, body);
        Assert.AreEqual(200, status, answer?.ToJsonString());
        return answer!;
    }

    async Task Refused(int status, string code, string method, string path, string key = "", string? body = null, string? origin = null)
    {
        var (got, answer) = await Ask(method, path, key, body, origin);
        Assert.AreEqual((status, code), (got, (string?)answer?["error"]?["code"]), $"{method} {path}: {answer?.ToJsonString()}");
    }

    [TestMethod]
    public async Task NobodyDoesAnythingWithoutAKey()
    {
        foreach (var path in new[] { "now", "service", "status", "list/macro" }) await Refused(401, "key", "GET", path);
        foreach (var path in new[] { "next", "clear", "live", "apply", "import", "nonsense" }) await Refused(401, "key", "POST", path, "wrong", "x");
        var key = Remote.Add("Desk", RemoteRole.Show);
        await Good("GET", "now", key);
        // A key in the address would stay in histories, so it does not count.
        await Refused(401, "key", "GET", $"now?key={key}");
        Remote.Remove(Remote.Devices[0]);
        await Refused(401, "key", "GET", "now", key);
    }

    [TestMethod]
    public async Task ARoleSaysWhatADeviceMayDo()
    {
        var see = Remote.Add("Hall", RemoteRole.See);
        var show = Remote.Add("Phone", RemoteRole.Show);
        var edit = Remote.Add("Office", RemoteRole.Edit);
        foreach (var command in new[] { "next", "clear", "live", "set/theme" }) await Refused(403, "denied", "POST", command, see, "1");
        Assert.IsFalse((bool)(await Good("GET", "status", see))["permissions"]!["live"]!);
        await Refused(403, "denied", "POST", "set/group/Chorus/Color=%23123456", show);
        await Good("POST", "set/group/Chorus/Color=%23123456", edit);
        Assert.AreEqual("Office", UndoStack.Edit.UndoName?.Split(':')[0]);
        // A file name of this computer, and the end of the app, are for this computer only. So are the devices themselves.
        foreach (var command in new[] { "import", "stop", "show" }) await Refused(403, "denied", "POST", command, edit);
        await Refused(404, "not-found", "GET", "get/setting/remote", edit);
        // The rights of a device do not stay for the next caller.
        Assert.AreEqual("an agent", Caller.Now.Name);
        Assert.IsFalse(Caller.Now.CanGoLive);
        Remote.Allow(Remote.Devices[0], RemoteRole.Show);
        await Good("POST", "clear", see);
    }

    [TestMethod]
    public async Task ADeviceUndoesOnlyItsOwnChange()
    {
        var one = Remote.Add("One", RemoteRole.Edit);
        var two = Remote.Add("Two", RemoteRole.Edit);
        await Good("POST", "set/group/Chorus/Color=%23123456", one);
        await Refused(409, "conflict", "POST", "undo", two);
        await Good("POST", "undo", one);
    }

    [TestMethod]
    public async Task ThePhoneRunsTheShow()
    {
        var key = Remote.Add("Phone", RemoteRole.Show);
        var service = await Good("GET", "service", key);
        var slides = service["items"]!.AsArray().SelectMany(i => i!["slides"]!.AsArray()).ToList();
        Assert.HasCount(Live.Slides.Count, slides);
        var first = Live.Slides.First(s => s.Item.Kind == ItemKind.Song && s.Text.Length > 0);
        int at = Live.Slides.IndexOf(first);
        var now = await Good("POST", $"take/{at}?id={first.Id}", key);
        Assert.AreEqual((first.Text, true), ((string?)now["slide"]!["words"], (bool)now["slide"]!["onScreens"]!));
        Assert.AreEqual((string?)service["list"], (string?)now["list"]);
        await Good("POST", "next", key);
        Assert.AreEqual(at + 1, Live.TakenIndex);
        await Good("POST", "back", key);
        Assert.AreEqual(at, Live.TakenIndex);
        // The list on the phone can be old.
        await Refused(409, "conflict", "POST", $"take/{at}?id={Guid.NewGuid()}", key);
        await Refused(409, "conflict", "POST", "take/99999", key);
        await Refused(405, "usage", "GET", "next", key);
        Assert.AreEqual(at, Live.TakenIndex);
        now = await Good("POST", "clear/slide", key);
        Assert.IsFalse(Live.Layers.First(l => l.Key == "slide").IsOn);
        await Good("POST", "clear", key);
        await Refused(404, "not-found", "POST", "macro/None", key);
        // The same commands as cpres, with a script as the body.
        Assert.IsTrue(await Good("POST", "live", key, "next()") is JsonObject);
        Assert.AreEqual(at + 1, Live.TakenIndex);
    }

    [TestMethod]
    public async Task APhoneHearsOfAChangeAtOnce()
    {
        var key = Remote.Add("Phone", RemoteRole.See);
        RemoteServer.LongestWait = TimeSpan.FromSeconds(15);
        var seen = (string?)(await Good("GET", "now", key))["change"];
        var waits = Good("GET", $"now?after={seen}", key);
        await Task.Delay(500);
        Assert.IsFalse(waits.IsCompleted, "Nothing changed yet.");
        await _ui.WaitAsync();
        try { Live.TakeSlide(Live.Slides.ToList().FindIndex(s => s.Text.Length > 0)); } finally { _ui.Release(); }
        var next = await waits.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.AreNotEqual(seen, (string?)next["change"]);
        Assert.AreEqual(Live.TakenSlide!.Text, (string?)next["slide"]!["words"]);
        // A key that goes away ends a request that waits.
        var ends = Ask("GET", $"now?after={next["change"]}", key);
        await Task.Delay(300);
        Remote.Remove(Remote.Devices[0]);
        Assert.AreEqual(401, (await ends.WaitAsync(TimeSpan.FromSeconds(5))).Status);
    }

    [TestMethod]
    public async Task APhoneConnectsOnlyWhenTheOperatorAllowsIt()
    {
        await Refused(403, "closed", "POST", "pair", body: "Phone");
        Remote.Wait(true);
        var asked = await Good("POST", "pair", "", "My phone");
        Assert.AreEqual(("My phone", (string?)asked["code"]), (Remote.Asking!.Name, Remote.Asking.Code));
        var ticket = (string)asked["ticket"]!;
        Assert.IsTrue((bool)(await Good("GET", "pair", ticket))["waiting"]!);
        await Refused(401, "key", "GET", "now", ticket);
        await Refused(403, "refused", "GET", "pair", "wrong");
        Remote.Answer(Remote.Asking, RemoteRole.Show);
        Remote.Wait(false);
        var key = (string)(await Good("GET", "pair", ticket))["key"]!;
        Assert.AreEqual("Show", (string?)(await Good("GET", "now", key))["may"]);
        // The key goes out one time.
        await Refused(403, "refused", "GET", "pair", ticket);

        Remote.Wait(true);
        ticket = (string)(await Good("POST", "pair", "", "Other"))["ticket"]!;
        Remote.Answer(Remote.Asking!, null);
        await Refused(403, "refused", "GET", "pair", ticket);
        Assert.HasCount(1, Remote.Devices);
    }

    [TestMethod]
    public async Task ThePageIsThereAndAnotherSiteCannotUseTheApp()
    {
        foreach (var file in new[] { "", "remote.js", "remote.css" })
        {
            using var answer = await _http.GetAsync($"http://127.0.0.1:{RemoteServer.Port}/{file}");
            Assert.AreEqual(HttpStatusCode.OK, answer.StatusCode);
            StringAssert.Contains(answer.Headers.GetValues("Content-Security-Policy").Single(), "default-src 'none'");
            Assert.IsFalse(answer.Headers.Contains("Access-Control-Allow-Origin"));
        }
        foreach (var file in new[] { "Sample.jpg", "..%2F..%2Fcpres.exe", "%2e%2e/cpres.exe", "remote.js/x" })
            Assert.AreEqual(HttpStatusCode.NotFound, (await _http.GetAsync($"http://127.0.0.1:{RemoteServer.Port}/{file}")).StatusCode, file);
        var key = Remote.Add("Phone", RemoteRole.Show);
        Remote.Wait(true);
        await Refused(403, "denied", "POST", "pair", body: "x", origin: "http://example.com");
        await Refused(403, "denied", "GET", "now", key, origin: "null");
        Assert.AreEqual(200, (await Ask("GET", "now", key, origin: $"http://127.0.0.1:{RemoteServer.Port}")).Status);
    }

    async Task<string> Raw(string text)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, RemoteServer.Port);
        var stream = client.GetStream();
        await stream.WriteAsync(Encoding.Latin1.GetBytes(text));
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return (await reader.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(8))).Split("\r\n")[0];
    }

    [TestMethod]
    public async Task ABadRequestGetsAnAnswerAndTheServerGoesOn()
    {
        var key = Remote.Add("Program", RemoteRole.Edit);
        var auth = $"Host: x\r\nAuthorization: Bearer {key}\r\n";
        StringAssert.Contains(await Raw("hello\r\n\r\n"), "400");
        StringAssert.Contains(await Raw("GET / HTTP/1.1\r\nno colon\r\n\r\n"), "400");
        StringAssert.Contains(await Raw($"GET / HTTP/1.1\r\nX: {new string('a', HttpCall.MaxHead)}\r\n\r\n"), "431");
        StringAssert.Contains(await Raw($"POST /api/live HTTP/1.1\r\n{auth}Content-Length: 5\r\nContent-Length: 9\r\n\r\nabcde"), "400");
        StringAssert.Contains(await Raw($"POST /api/live HTTP/1.1\r\n{auth}Content-Length: {HttpCall.MaxBody + 1}\r\n\r\n"), "413");
        StringAssert.Contains(await Raw($"POST /api/live HTTP/1.1\r\n{auth}Transfer-Encoding: chunked\r\n\r\n5\r\nabcde\r\n0\r\n\r\n"), "411");
        StringAssert.Contains(await Raw($"POST /api/live HTTP/1.1\r\n{auth}Content-Length: 2\r\n\r\n\u00ff\u00fe"), "400");
        // A stranger is refused before the app reads the body.
        StringAssert.Contains(await Raw("POST /api/live HTTP/1.1\r\nHost: x\r\nContent-Length: 5000000\r\n\r\n"), "401");
        await Refused(400, "usage", "GET", "list/macro?nonsense=1", key);
        await Refused(400, "invalid", "POST", "apply", key, "not json");
        await Good("GET", "now", key);
    }

    [TestMethod]
    public void OnlyAddressesOfALocalNetworkCount()
    {
        foreach (var near in new[] { "127.0.0.1", "10.1.2.3", "172.16.0.1", "172.31.255.1", "192.168.4.5", "169.254.1.1" }) Assert.IsTrue(RemoteServer.IsNear(IPAddress.Parse(near)), near);
        foreach (var far in new[] { "8.8.8.8", "172.32.0.1", "172.15.0.1", "192.169.0.1", "100.64.0.1", "0.0.0.0" }) Assert.IsFalse(RemoteServer.IsNear(IPAddress.Parse(far)), far);
    }

    [TestMethod]
    public async Task ThePortClosesAndABusyOneIsAProblem()
    {
        int port = RemoteServer.Port;
        Remote.Turn(false);
        Assert.AreEqual(0, RemoteServer.Port);
        using (var probe = new TcpClient()) await Assert.ThrowsAsync<SocketException>(() => probe.ConnectAsync(IPAddress.Loopback, port));
        var other = new TcpListener(IPAddress.Loopback, 0) { ExclusiveAddressUse = true };
        other.Start();
        try
        {
            Remote.UsePort(((IPEndPoint)other.LocalEndpoint).Port);
            Remote.Turn(true);
            StringAssert.Contains(Remote.Problem, "Another program");
            Assert.IsTrue(SetupChecks.Find().Any(p => p.Area == SetupArea.Remote));
        }
        finally { other.Stop(); }
        Remote.UsePort(0);
        Assert.AreEqual("", Remote.Problem);
    }

    [TestMethod]
    public async Task TheLibraryKeepsTheDevicesButNotTheirKeys()
    {
        var key = Remote.Add("Desk", RemoteRole.Show);
        Assert.AreEqual("Desk (2)", Remote.Add("Desk", RemoteRole.See) is { Length: > 0 } ? Remote.Devices[1].Name : "");
        Remote.UsePort(5999);
        Remote.Turn(false);
        Assert.IsFalse(ContentJson.Write(Remote.Now).Contains(key, StringComparison.Ordinal));
        AppLibrary.Close();
        Remote.Now = Remote.Usual;
        AppLibrary.Open(new LibraryPaths(_root));
        Assert.AreEqual((5999, 2, "Desk"), (Remote.Port, Remote.Devices.Count, Remote.Find(key)?.Name));
        // On another computer the library brings no open door and no keys.
        Remote.Now = Remote.Now with { On = true, Network = true, Computer = "another" };
        Assert.IsFalse(Remote.IsOn || Remote.IsOnNetwork);
        Assert.IsEmpty(Remote.Devices);
        await Task.CompletedTask;
    }
}
