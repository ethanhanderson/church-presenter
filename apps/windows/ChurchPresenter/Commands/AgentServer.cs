using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ChurchPresenter.Data;
using Microsoft.UI.Dispatching;

namespace ChurchPresenter.Commands;

/// <summary>
/// The door for cpres.exe: a named pipe of this computer that only the same Windows user can open. Reading and writing run in
/// the background, and each command runs on the UI thread, between two actions of the operator.
/// </summary>
static class AgentServer
{
    const PipeOptions Options = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;
    static readonly UTF8Encoding Utf8 = new(false);
    static CancellationTokenSource? _stop;
    static int _busy;

    /// <summary>When the last command ended, for an app that runs only for agents.</summary>
    public static DateTime LastUsed { get; private set; } = DateTime.Now;
    public static bool IsBusy => _busy > 0;
    /// <summary>Why agents cannot connect, for the Settings page; empty when they can.</summary>
    public static string Problem { get; private set; } = "";

    public static void Start(string libraryRoot, DispatcherQueue ui)
    {
        _stop = new();
        _ = Listen(libraryRoot, ui, _stop.Token);
    }

    public static void Stop() { _stop?.Cancel(); _stop = null; }

    static async Task Listen(string root, DispatcherQueue ui, CancellationToken stop)
    {
        var name = AgentProtocol.PipeOf(root);
        NamedPipeServerStream? next = null;
        for (int tries = 0; next is null; tries++)
        {
            // Another program that has this name first could read what agents send, so this one must be the first.
            try { next = new(name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, Options | PipeOptions.FirstPipeInstance); }
            // The user went to another workspace and came back at once, and the pipe of before is not gone yet.
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && tries < 20) { await Task.Delay(100).ConfigureAwait(false); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Problem = $"Agents cannot connect: {e.Message}"; App.LogCrash("Agent pipe", e); return; }
        }
        Problem = "";
        while (!stop.IsCancellationRequested)
        {
            var pipe = next;
            try { await pipe.WaitForConnectionAsync(stop).ConfigureAwait(false); }
            catch (OperationCanceledException) { pipe.Dispose(); return; }
            catch (IOException) { try { pipe.Disconnect(); } catch (InvalidOperationException) { } catch (IOException) { } continue; } // The other side left at once.
            // The next one waits before this one is served, so the name never becomes free.
            NamedPipeServerStream? after = null;
            try { after = new(name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, Options); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Problem = $"Agents cannot connect: {e.Message}"; App.LogCrash("Agent pipe", e); }
            _ = Task.Run(() => Serve(pipe, root, ui), CancellationToken.None);
            if (after is null) return;
            next = after;
        }
        next.Dispose();
    }

    static async Task Serve(NamedPipeServerStream pipe, string root, DispatcherQueue ui)
    {
        Interlocked.Increment(ref _busy);
        try
        {
            await using (pipe)
            {
                using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                var line = await ReadLine(pipe, patience.Token).ConfigureAwait(false);
                if (line is null) return;
                var answer = await Answer(line, ui, root).ConfigureAwait(false);
                await pipe.WriteAsync(Utf8.GetBytes(answer.ToJsonString(Json.Text) + "\n")).ConfigureAwait(false);
                await pipe.FlushAsync().ConfigureAwait(false);
                pipe.WaitForPipeDrain();
            }
        }
        // The other side closed before the answer. What the command did stays done.
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException) { }
        catch (Exception e) { App.LogCrash("Agent", e); }
        finally
        {
            LastUsed = DateTime.Now;
            Interlocked.Decrement(ref _busy);
            if (App.EndAsked) ui.TryEnqueue(App.End);
        }
    }

    /// <summary>One line, or null when the other side sent nothing. A line that is too long ends the connection.</summary>
    static async Task<string?> ReadLine(Stream stream, CancellationToken stop)
    {
        using var reader = new StreamReader(stream, Utf8, false, 16 * 1024, leaveOpen: true);
        var line = new StringBuilder();
        var part = new char[16 * 1024];
        int n;
        while ((n = await reader.ReadAsync(part.AsMemory(), stop).ConfigureAwait(false)) > 0)
        {
            int end = Array.IndexOf(part, '\n', 0, n);
            line.Append(part, 0, end < 0 ? n : end);
            if (end >= 0) return line.ToString();
            if (line.Length > AgentProtocol.MaxLine) throw new IOException("The request is too long.");
        }
        return null;
    }

    /// <summary>
    /// Ends an app that runs on a library with no window, and waits until it is gone. False when none answers, or when it has a window: then it goes on.
    /// </summary>
    public static async Task<bool> EndOtherAsync(string root, uint process)
    {
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            using var app = System.Diagnostics.Process.GetProcessById((int)process);
            await using (var pipe = new NamedPipeClientStream(".", AgentProtocol.PipeOf(root), PipeDirection.InOut, Options))
            {
                await pipe.ConnectAsync(2000, limit.Token);
                await pipe.WriteAsync(Utf8.GetBytes(new JsonObject { ["v"] = AgentProtocol.Version, ["command"] = "stop" }.ToJsonString() + "\n"), limit.Token);
                if (await ReadLine(pipe, limit.Token) is not { } answer || JsonNode.Parse(answer)?["ok"]?.GetValue<bool>() != true) return false;
            }
            await app.WaitForExitAsync(limit.Token);
            return true;
        }
        catch (ArgumentException) { return true; } // It ended by itself.
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or TimeoutException or OperationCanceledException or JsonException) { return false; }
    }

    /// <summary>Does one request for the library in a folder; null for the one that is open. Every problem becomes an answer, so the agent always learns what happened.</summary>
    internal static async Task<JsonObject> Answer(string line, DispatcherQueue ui, string? root = null)
    {
        try
        {
            var request = Read(line);
            if (root is not null) request = request with { Library = root };
            var done = new TaskCompletionSource<JsonNode>();
            if (!ui.TryEnqueue(async () => { try { done.SetResult(await AgentCommands.Run(request)); } catch (Exception e) { done.SetException(e); } }))
                throw new CommandException("not-open", "The app is closing.");
            return new() { ["ok"] = true, ["result"] = await done.Task.ConfigureAwait(false) };
        }
        catch (CommandException e) { return Error(e.Code, e.Message); }
        catch (OperationCanceledException) { return Error("stopped", "The user stopped this, so nothing was done."); }
        catch (Exception e)
        {
            App.LogCrash("Agent command", e);
            return Error("internal", $"The app has a mistake: {e.Message} The details are in crash.log beside the app.");
        }
    }

    static JsonObject Error(string code, string message) => new() { ["ok"] = false, ["error"] = new JsonObject { ["code"] = code, ["message"] = message } };

    static Request Read(string line)
    {
        try
        {
            var o = JsonNode.Parse(line) as JsonObject ?? throw new JsonException("It is not an object.");
            if (o["v"]?.GetValue<int>() is var v && v != AgentProtocol.Version) throw CommandException.Usage($"This app speaks version {AgentProtocol.Version} of the protocol, not {v}. Use the cpres.exe from the folder of the app.");
            return new(o["command"]?.GetValue<string>() ?? "",
                o["args"]?.AsArray().Select(a => a!.GetValue<string>()).ToArray() ?? [],
                o["flags"]?.AsObject().ToDictionary(f => f.Key, f => f.Value?.ToString() ?? "true") ?? [],
                o["inputs"]?.AsArray().Select(i => (i!["name"]!.GetValue<string>(), i["text"]!.GetValue<string>())).ToArray() ?? []);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or NullReferenceException or FormatException) { throw CommandException.Usage($"The request is not in the right form. {e.Message}"); }
    }
}
