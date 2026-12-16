using ChurchPresenter.Diagnostics;

namespace ChurchPresenter.App.Tests.Hosting;

/// <summary>The agent trace writer: background appends, a size cap with one rotation, and drop on overflow.</summary>
[TestClass]
public sealed class RotatingTraceWriterTests
{
    private string _folder = string.Empty;

    [TestInitialize]
    public void CreateFolder()
    {
        _folder = Path.Combine(Path.GetTempPath(), "cp-trace-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
    }

    [TestCleanup]
    public void DeleteFolder() => Directory.Delete(_folder, recursive: true);

    [TestMethod]
    public void Lines_are_written_in_order_after_complete()
    {
        string path = Path.Combine(_folder, "trace.log");
        var writer = new RotatingTraceWriter(() => path);

        Assert.IsTrue(writer.TryEnqueue("one"));
        Assert.IsTrue(writer.TryEnqueue("two"));
        Assert.IsTrue(writer.Complete(TimeSpan.FromSeconds(5)));

        CollectionAssert.AreEqual(new[] { "one", "two" }, File.ReadAllLines(path));
    }

    [TestMethod]
    public void A_full_file_rotates_once_and_replaces_the_old_rotated_file()
    {
        string path = Path.Combine(_folder, "trace.log");
        string rotated = RotatingTraceWriter.RotatedPathFor(path);
        File.WriteAllText(rotated, "old rotated");
        var writer = new RotatingTraceWriter(() => path, maxBytes: 20);

        writer.TryEnqueue("aaaaaaaaaa");
        writer.TryEnqueue("bbbbbbbbbb");
        writer.TryEnqueue("cccccccccc");
        writer.Complete(TimeSpan.FromSeconds(5));

        Assert.AreEqual(Path.Combine(_folder, "trace.1.log"), rotated);
        CollectionAssert.AreEqual(new[] { "cccccccccc" }, File.ReadAllLines(path));
        CollectionAssert.AreEqual(new[] { "bbbbbbbbbb" }, File.ReadAllLines(rotated));
        Assert.AreEqual(2, Directory.GetFiles(_folder).Length);
    }

    [TestMethod]
    public void A_complete_writer_takes_no_line_and_a_path_that_fails_drops_lines_without_throwing()
    {
        var broken = new RotatingTraceWriter(() => throw new UnauthorizedAccessException("no folder"));
        Assert.IsTrue(broken.TryEnqueue("dropped"));
        Assert.IsTrue(broken.Complete(TimeSpan.FromSeconds(5)));

        Assert.IsFalse(broken.TryEnqueue("late"));
        Assert.IsEmpty(Directory.GetFiles(_folder));
    }

    [TestMethod]
    public void A_rotation_that_cannot_move_empties_the_file_and_logging_goes_on()
    {
        string path = Path.Combine(_folder, "trace.log");
        string rotated = RotatingTraceWriter.RotatedPathFor(path);
        File.WriteAllText(rotated, "held");
        var writer = new RotatingTraceWriter(() => path, maxBytes: 20);

        using (new FileStream(rotated, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            writer.TryEnqueue("aaaaaaaaaa");
            writer.TryEnqueue("bbbbbbbbbb");
            Assert.IsTrue(writer.Flush(TimeSpan.FromSeconds(5)));

            // The held rotated file could not be replaced, so the full trace file was emptied and the new line written.
            CollectionAssert.AreEqual(new[] { "bbbbbbbbbb" }, File.ReadAllLines(path));
            Assert.AreEqual("held", File.ReadAllText(rotated));
        }

        writer.TryEnqueue("cccccccccc");
        writer.Complete(TimeSpan.FromSeconds(5));

        // Once the reader lets go, rotation works again.
        CollectionAssert.AreEqual(new[] { "cccccccccc" }, File.ReadAllLines(path));
        CollectionAssert.AreEqual(new[] { "bbbbbbbbbb" }, File.ReadAllLines(rotated));
    }

    [TestMethod]
    public void Flush_waits_for_queued_lines_and_the_writer_keeps_taking_lines()
    {
        string path = Path.Combine(_folder, "trace.log");
        var writer = new RotatingTraceWriter(() => path);

        writer.TryEnqueue("crash");
        Assert.IsTrue(writer.Flush(TimeSpan.FromSeconds(5)));
        CollectionAssert.AreEqual(new[] { "crash" }, File.ReadAllLines(path));

        Assert.IsTrue(writer.TryEnqueue("after"));
        writer.Complete(TimeSpan.FromSeconds(5));
        CollectionAssert.AreEqual(new[] { "crash", "after" }, File.ReadAllLines(path));
    }

    [TestMethod]
    public void The_repo_agent_logs_folder_is_used_only_when_searching_and_otherwise_local_app_data()
    {
        string repo = Path.Combine(_folder, "repo");
        string start = Path.Combine(repo, "apps", "bin");
        Directory.CreateDirectory(Path.Combine(repo, ".agent-logs"));
        Directory.CreateDirectory(start);
        string local = Path.Combine(_folder, "local");

        Assert.AreEqual(Path.Combine(repo, ".agent-logs", AgentTracePath.FileName), AgentTracePath.Resolve(true, [start], local));
        Assert.AreEqual(Path.Combine(local, "ChurchPresenter", "agent-logs", AgentTracePath.FileName), AgentTracePath.Resolve(false, [start], local));
        Assert.AreEqual(Path.Combine(local, "ChurchPresenter", "agent-logs", AgentTracePath.FileName), AgentTracePath.Resolve(true, [local], local));
    }

    [TestMethod]
    public void A_full_queue_drops_the_line_and_never_blocks()
    {
        using var gate = new ManualResetEventSlim();
        string path = Path.Combine(_folder, "trace.log");
        var writer = new RotatingTraceWriter(() =>
        {
            gate.Wait(TimeSpan.FromSeconds(5));
            return path;
        }, capacity: 1);

        bool first = writer.TryEnqueue("kept");
        bool second = writer.TryEnqueue("dropped");
        gate.Set();
        writer.Complete(TimeSpan.FromSeconds(5));

        Assert.IsTrue(first);
        Assert.IsFalse(second);
        CollectionAssert.AreEqual(new[] { "kept" }, File.ReadAllLines(path));
    }
}
