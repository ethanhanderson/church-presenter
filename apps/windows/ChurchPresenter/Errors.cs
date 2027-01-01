using System.Runtime.InteropServices;
using System.Xml.Linq;
using Microsoft.UI.Dispatching;

namespace ChurchPresenter;

/// <summary>
/// The ways on which an error gets to crash.log, where the app goes on. WinUI reports only the errors of its own events to the app. An
/// error in work that waits in a DispatcherQueue ends the app at once, with the screens, and says nothing. An error in a task that
/// nobody waits for is never seen.
/// Ensures: with <see cref="Post(DispatcherQueue, Action)"/>, <see cref="Guard"/> and <see cref="Watch"/>, each of those is in the log.
/// So no other code calls DispatcherQueue.TryEnqueue. A test looks for that.
/// </summary>
static class Errors
{
    /// <summary>Runs the work on the thread of the queue, soon. Returns false when the queue is closed.</summary>
    public static bool Post(this DispatcherQueue queue, Action work) => queue.Post(DispatcherQueuePriority.Normal, work);
    public static bool Post(this DispatcherQueue queue, DispatcherQueuePriority priority, Action work) => queue.TryEnqueue(priority, () => Guard(work));

    /// <summary>Runs the work of a timer or an event that Windows calls, and not XAML. An error goes to the log, and the app goes on as <see cref="App.Outlives"/> says.</summary>
    public static void Guard(Action work)
    {
        try { work(); }
        catch (Exception e) when (App.Outlives(e)) { }
    }

    /// <summary>For a task that the caller does not wait for. A task that was stopped is no error.</summary>
    public static async void Watch(this Task task)
    {
        try { await task; }
        catch (OperationCanceledException) { }
        // On the UI thread a user waits for something that does not come, so the app says it.
        catch (Exception e) { if (DispatcherQueue.GetForCurrentThread() is not null) App.Outlives(e); else App.LogCrash("Task", e); }
    }

    // ---- What only Windows saw ----

    static readonly TimeSpan Kept = TimeSpan.FromDays(7);

    /// <summary>
    /// Adds the crashes that Windows recorded for this exe in the last days and that the log does not have. An error in the code of
    /// Windows or of a driver ends the app before it can write anything, so only the next start can do it. Any thread.
    /// </summary>
    public static void AddReportsOfWindows()
    {
        var exe = Environment.ProcessPath!;
        var log = App.ReadLog();
        foreach (var (at, id, text) in Reports().Select(x => Read(x, exe)).OfType<(DateTime At, string Id, string Text)>().OrderBy(r => r.At))
            if (!log.Contains(id, StringComparison.OrdinalIgnoreCase)) App.Log("Windows", $"{text} Report {id}", at);
    }

    /// <summary>What one event of Windows says about the exe. Null for an event about another program.</summary>
    internal static (DateTime At, string Id, string Text)? Read(string xml, string exe)
    {
        var all = XElement.Parse(xml).Descendants().ToList();
        string Of(string name) => all.FirstOrDefault(e => e.Name.LocalName == "Data" && (string?)e.Attribute("Name") == name)?.Value ?? "";
        if (!Of("AppPath").Equals(exe, StringComparison.OrdinalIgnoreCase) || Of("IntegratorReportId") is not { Length: > 0 } id) return null;
        if (!DateTimeOffset.TryParse((string?)all.FirstOrDefault(e => e.Name.LocalName == "TimeCreated")?.Attribute("SystemTime"), System.Globalization.CultureInfo.InvariantCulture, out var at)) return null;
        return (at.LocalDateTime, id, $"The app ended in {Of("ModuleName")} {Of("ModuleVersion")}, code {Of("ExceptionCode")}, at {Of("FaultingOffset")}.");
    }

    static List<string> Reports()
    {
        const uint newestFirst = 0x201; // EvtQueryChannelPath and EvtQueryReverseDirection
        var found = new List<string>();
        var query = EvtQuery(0, "Application", $"*[System[Provider[@Name='Application Error'] and EventID=1000 and TimeCreated[timediff(@SystemTime) <= {(long)Kept.TotalMilliseconds}]]]", newestFirst);
        if (query == 0) return found;
        try
        {
            var one = new nint[1];
            while (found.Count < 200 && EvtNext(query, 1, one, 1000, 0, out _))
            {
                try
                {
                    EvtRender(0, one[0], 1, 0, null, out int bytes, out _); // This asks only for the size.
                    var text = new char[bytes / 2 + 1];
                    if (bytes > 0 && EvtRender(0, one[0], 1, bytes, text, out _, out _)) found.Add(new string(text).TrimEnd('\0'));
                }
                finally { EvtClose(one[0]); }
            }
        }
        finally { EvtClose(query); }
        return found;
    }

    [DllImport("wevtapi.dll", CharSet = CharSet.Unicode)] static extern nint EvtQuery(nint session, string path, string query, uint flags);
    [DllImport("wevtapi.dll")] [return: MarshalAs(UnmanagedType.Bool)] static extern bool EvtNext(nint results, int size, [Out] nint[] events, int timeout, int flags, out int returned);
    [DllImport("wevtapi.dll", CharSet = CharSet.Unicode)] [return: MarshalAs(UnmanagedType.Bool)] static extern bool EvtRender(nint context, nint item, int flags, int size, [Out] char[]? buffer, out int used, out int count);
    [DllImport("wevtapi.dll")] [return: MarshalAs(UnmanagedType.Bool)] static extern bool EvtClose(nint item);
}
