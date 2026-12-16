using System.Diagnostics;

using ChurchPresenter.Diagnostics;

namespace ChurchPresenter.Hosting;

/// <summary>
/// Trace logging for Show frame navigation lifecycle. Writes to <see cref="Debug"/> and
/// <c>show-navigation-trace.log</c>: in Debug under the repo <c>.agent-logs/</c> when present, else (and in Release always) under
/// <c>%LOCALAPPDATA%/ChurchPresenter/agent-logs/</c> (<see cref="AgentTracePath"/>).
/// Ensures: a caller never does file I/O except a crash: lines go through <see cref="RotatingTraceWriter"/> (background queue, a full queue
/// drops the line, 5 MB cap with one <c>.1.log</c> rotation), flushed for up to one second at process exit; a crash waits up to 500 ms
/// for its line, because a fatal exception may end the process before exit runs.
/// Ensures: a Release build writes the exception type only for a crash, never its message or stack.
/// </summary>
internal static class ShowNavigationDiagnostics
{
    private static readonly object Gate = new();
    private static volatile RotatingTraceWriter? _writer;
    private static volatile bool _writerFailed;
    private static int _showInstanceSequence;
    private static int _navigationOpSequence;

    public static int RegisterShowInstance() => Interlocked.Increment(ref _showInstanceSequence);

    static ShowNavigationDiagnostics()
    {
        Log("BisectFlags", ShowRenderBisect.DescribeActiveFlags());
    }

    public static int BeginNavigationOp(string detail)
    {
        int op = Interlocked.Increment(ref _navigationOpSequence);
        Log("NavOp.Begin", $"op={op} {detail}");
        return op;
    }

    public static void EndNavigationOp(int op, string detail) =>
        Log("NavOp.End", $"op={op} {detail}");

    public static void LogCrash(string source, Exception exception)
    {
#if DEBUG
        // The full text keeps the stack of every inner exception; unobserved task errors have no other trace.
        Log("Crash", $"{source} type={UnexpectedExceptionFormatting.FormatCrashDetail(exception)}{Environment.NewLine}{exception}");
#else
        // A Release trace holds the type only: a message or stack could hold file paths or user data.
        Log("Crash", $"{source} type={exception.GetType().FullName}");
#endif

        // A fatal exception may end the process before ProcessExit runs, so the crash line is written now, with a short bound.
        _ = Writer()?.Flush(TimeSpan.FromMilliseconds(500));
    }

    public static void Log(string phase, string detail, int? instanceId = null)
    {
        string stamp = DateTime.UtcNow.ToString("O");
        string id = instanceId is int i ? $" instance={i}" : string.Empty;
        string line = $"[{stamp}] ShowNav {phase}{id}: {detail}";
        Debug.WriteLine(line);

        _ = Writer()?.TryEnqueue(line);
    }

    // Builds the writer once, with no file I/O here: the writer resolves the path on its own task. A failure turns file tracing off.
    private static RotatingTraceWriter? Writer()
    {
        if (_writer is not null || _writerFailed)
            return _writer;

        lock (Gate)
        {
            if (_writer is not null || _writerFailed)
                return _writer;

            try
            {
                var writer = new RotatingTraceWriter(ResolveLogPath);
                AppDomain.CurrentDomain.ProcessExit += (_, _) => writer.Complete(TimeSpan.FromSeconds(1));
                _writer = writer;
            }
            catch
            {
                // Diagnostics must never affect navigation.
                _writerFailed = true;
            }

            return _writer;
        }
    }

    // Debug: the repo's .agent-logs folder when one is above the working or app folder, else the local app data folder. Release: always
    // the local app data folder, so a shipped build never writes into a folder it happens to start under.
    private static string ResolveLogPath()
    {
#if DEBUG
        const bool searchRepo = true;
#else
        const bool searchRepo = false;
#endif
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string path = AgentTracePath.Resolve(searchRepo, [Environment.CurrentDirectory, AppContext.BaseDirectory], localAppData);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return path;
    }
}
