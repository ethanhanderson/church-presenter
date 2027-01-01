using System.Runtime.CompilerServices;
using ChurchPresenter.Data;

namespace ChurchPresenter.Tests;

/// <summary>An error is always in crash.log, and one error does not end the app.</summary>
[TestClass]
public class ErrorTests
{
    static string Text => App.ReadLog();
    static string Here([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;

    /// <summary>An error in work that goes to the queue directly ends the app, and nothing says why.</summary>
    [TestMethod]
    public void AllWorkForTheQueueGoesThroughTheLog()
    {
        var app = Path.Combine(Here(), "..", "ChurchPresenter");
        string[] own = ["Errors.cs", "Program.cs"]; // They hold the two guards.
        var direct = Directory.EnumerateFiles(app, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains(@"\obj\") && !f.Contains(@"\bin\") && !own.Contains(Path.GetFileName(f)) && File.ReadAllText(f).Contains(".TryEnqueue(")).Select(Path.GetFileName).ToList();
        Assert.IsEmpty(direct, $"Use Post of Errors.cs in {string.Join(", ", direct)}.");
    }

    [TestMethod]
    [DoNotParallelize]
    public void AnErrorInGuardedWorkIsInTheLogAndTheAppGoesOn()
    {
        var id = Guid.NewGuid().ToString();
        bool after = false;
        Errors.Guard(() => throw new InvalidOperationException(id));
        Errors.Guard(() => after = true);
        Assert.IsTrue(after);
        StringAssert.Contains(Text, id);
    }

    [TestMethod]
    public async Task ATaskThatNobodyWaitsForIsInTheLog()
    {
        string failed = Guid.NewGuid().ToString(), stopped = Guid.NewGuid().ToString();
        Fail(new InvalidOperationException(failed)).Watch();
        Fail(new OperationCanceledException(stopped)).Watch();
        for (int i = 0; i < 100 && !Text.Contains(failed); i++) await Task.Delay(20);
        StringAssert.Contains(Text, failed);
        Assert.DoesNotContain(stopped, Text);

        static async Task Fail(Exception e) { await Task.Delay(1); throw e; }
    }

    [TestMethod]
    public void TwoErrorsAtOneTimeAreBothInTheLog()
    {
        var id = Guid.NewGuid().ToString();
        Parallel.For(0, 200, i => App.LogCrash("Test", new InvalidOperationException($"{id} {i};")));
        var text = Text;
        for (int i = 0; i < 200; i++) StringAssert.Contains(text, $"{id} {i};");
    }

    const string Report = """
        <Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'><System><Provider Name='Application Error'/><EventID>1000</EventID><TimeCreated SystemTime='2026-02-01T10:00:00.5000000Z'/></System>
        <EventData><Data Name='AppName'>App.exe</Data><Data Name='ModuleName'>driver.dll</Data><Data Name='ModuleVersion'>1.2.3.4</Data><Data Name='ExceptionCode'>c0000005</Data><Data Name='FaultingOffset'>00000000000000aa</Data>
        <Data Name='AppPath'>C:\Apps\App.exe</Data><Data Name='IntegratorReportId'>11111111-2222-3333-4444-555555555555</Data></EventData></Event>
        """;

    [TestMethod]
    public void AReportOfWindowsSaysWhereTheAppEnded()
    {
        var read = Errors.Read(Report, @"c:\apps\app.exe");
        Assert.IsNotNull(read);
        Assert.AreEqual(new DateTime(2026, 2, 1, 10, 0, 0, 500, DateTimeKind.Utc).ToLocalTime(), read.Value.At);
        Assert.AreEqual("11111111-2222-3333-4444-555555555555", read.Value.Id);
        foreach (var part in new[] { "driver.dll", "c0000005", "00aa" }) StringAssert.Contains(read.Value.Text, part);
        Assert.IsNull(Errors.Read(Report, @"C:\Other\App.exe"));
    }
}
