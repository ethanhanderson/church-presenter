using System.Text;
using System.Threading.Channels;

namespace ChurchPresenter.Diagnostics;

/// <summary>
/// Appends trace lines to one file from a background task, with a size cap and one rotation.
/// Ensures: the constructor and <see cref="TryEnqueue"/> never do file I/O and never block; the path is resolved on the background task;
/// a full queue drops the line (returns false).
/// Ensures: before an append that would take the file past <see cref="MaxBytes"/>, the file moves to <see cref="RotatedPathFor"/> of it
/// (an old rotated file is replaced), so at most two files of about <see cref="MaxBytes"/> each exist. When the move fails (a reader holds
/// the rotated file), the trace file is emptied instead, so it still stays under the cap.
/// Ensures: no failure ends the background task: a line that cannot be written is dropped and the next line tries again; a path that does
/// not resolve drops every line; nothing throws to a caller.
/// </summary>
public sealed class RotatingTraceWriter
{
    /// <summary>The default size cap: 5 MB.</summary>
    public const long DefaultMaxBytes = 5L * 1024 * 1024;

    /// <summary>The default queue length.</summary>
    public const int DefaultCapacity = 4096;

    private readonly Channel<string> _lines;
    private readonly Func<string> _resolvePath;
    private readonly Task _consumer;
    private string? _path;
    private string? _rotatedPath;
    private long _queued;
    private long _handled;

    /// <summary>
    /// Starts the background writer. Requires: <paramref name="resolvePath"/> gives a full file path (it runs once, on the background task, and
    /// may create the folder); <paramref name="maxBytes"/> and <paramref name="capacity"/> are above 0.
    /// </summary>
    public RotatingTraceWriter(Func<string> resolvePath, long maxBytes = DefaultMaxBytes, int capacity = DefaultCapacity)
    {
        ArgumentNullException.ThrowIfNull(resolvePath);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        _resolvePath = resolvePath;
        MaxBytes = maxBytes;
        _lines = Channel.CreateBounded<string>(new BoundedChannelOptions(capacity) { SingleReader = true, FullMode = BoundedChannelFullMode.Wait });
        _consumer = Task.Run(ConsumeAsync);
    }

    /// <summary>The size cap of the trace file.</summary>
    public long MaxBytes { get; }

    /// <summary>The rotated file path for <paramref name="path"/>: <c>trace.log</c> gives <c>trace.1.log</c>.</summary>
    public static string RotatedPathFor(string path) =>
        Path.Combine(
            Path.GetDirectoryName(path) ?? string.Empty,
            Path.GetFileNameWithoutExtension(path) + ".1" + Path.GetExtension(path));

    /// <summary>Queues one line. Ensures: false when the queue is full or the writer is complete; never blocks.</summary>
    public bool TryEnqueue(string line)
    {
        // Count first, so a Flush that starts after this call returns waits for this line.
        Interlocked.Increment(ref _queued);
        if (_lines.Writer.TryWrite(line))
            return true;

        Interlocked.Decrement(ref _queued);
        return false;
    }

    /// <summary>
    /// Waits until every line queued before this call is handled (written or dropped), and keeps taking lines. For a crash line that must reach
    /// the file before the process may end. Ensures: waits at most <paramref name="timeout"/>; true when the lines were handled in time.
    /// </summary>
    public bool Flush(TimeSpan timeout)
    {
        long target = Interlocked.Read(ref _queued);
        return SpinWait.SpinUntil(() => Interlocked.Read(ref _handled) >= target, timeout);
    }

    /// <summary>
    /// Stops taking lines and waits for the queued lines to be written. Ensures: waits at most <paramref name="timeout"/>; a second call only waits.
    /// </summary>
    public bool Complete(TimeSpan timeout)
    {
        _lines.Writer.TryComplete();
        try
        {
            return _consumer.Wait(timeout);
        }
        catch (AggregateException)
        {
            return true;
        }
    }

    private async Task ConsumeAsync()
    {
        bool resolved = TryResolvePath();
        await foreach (string line in _lines.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            if (resolved)
                Append(line + Environment.NewLine);

            Interlocked.Increment(ref _handled);
        }
    }

    private bool TryResolvePath()
    {
        try
        {
            _path = _resolvePath();
            _rotatedPath = RotatedPathFor(_path);
            return !string.IsNullOrWhiteSpace(_path);
        }
        catch (Exception)
        {
            // No trace file this run; queued lines are read and dropped so callers never wait.
            return false;
        }
    }

    private void Append(string text)
    {
        try
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            RotateIfFull(bytes.Length);
            using var stream = new FileStream(_path!, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            stream.Write(bytes);
        }
        catch (Exception)
        {
            // A trace line is not worth a failure, and the background task must live on; the next line tries again.
        }
    }

    private void RotateIfFull(int incoming)
    {
        var file = new FileInfo(_path!);
        if (!file.Exists || file.Length + incoming <= MaxBytes)
            return;

        try
        {
            File.Move(_path!, _rotatedPath!, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The rotated file is held open: empty the trace file instead, so it stays under the cap.
            using var truncate = new FileStream(_path!, FileMode.Truncate, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        }
    }
}

/// <summary>Where the agent trace file goes.</summary>
public static class AgentTracePath
{
    /// <summary>The trace file name. Verification reads it under <c>.agent-logs/</c>.</summary>
    public const string FileName = "show-navigation-trace.log";

    private const int MaxDepth = 8;

    /// <summary>
    /// Ensures: when <paramref name="searchRepo"/> (Debug builds), the first <c>.agent-logs</c> folder found in a start folder or up to
    /// 7 of its parents, in start order; else, and in Release always, <c>{localAppData}/ChurchPresenter/agent-logs</c>. Creates nothing.
    /// </summary>
    public static string Resolve(bool searchRepo, IEnumerable<string> starts, string localAppData)
    {
        ArgumentNullException.ThrowIfNull(starts);
        string? repo = searchRepo ? starts.Select(FindAgentLogs).FirstOrDefault(dir => dir is not null) : null;
        string folder = repo ?? Path.Combine(localAppData, "ChurchPresenter", "agent-logs");
        return Path.Combine(folder, FileName);
    }

    private static string? FindAgentLogs(string start)
    {
        try
        {
            DirectoryInfo? current = new(Path.GetFullPath(start));
            for (int depth = 0; depth < MaxDepth && current is not null; depth++)
            {
                string candidate = Path.Combine(current.FullName, ".agent-logs");
                if (Directory.Exists(candidate))
                    return candidate;

                current = current.Parent;
            }
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or System.Security.SecurityException or NotSupportedException)
        {
            // A start folder that cannot be read is skipped.
        }

        return null;
    }
}
