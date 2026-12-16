using ChurchPresenter.Onboarding.Model;
using ChurchPresenter.Onboarding.State;

namespace ChurchPresenter.App.Tests.Onboarding;

[TestClass]
public sealed class OnboardingStateStoreTests
{
    private string _root = "";
    private string _machine = "";

    [TestInitialize]
    public void Init()
    {
        _root = Path.Combine(Path.GetTempPath(), "cp-state-" + Guid.NewGuid().ToString("N"));
        _machine = Path.Combine(_root, "MachineState");
    }

    [TestCleanup]
    public void Cleanup()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private OnboardingStateStore NewStore() => new(() => _machine);

    private string StatePath => Path.Combine(_machine, OnboardingStateStore.FileName);

    [TestMethod(DisplayName = "I67: a fresh store reads an equal value")]
    [DataRow(OnboardingOutcome.Completed)]
    public async Task Write_then_fresh_store_read_returns_equal_state(OnboardingOutcome outcome)
    {
        var state = new OnboardingState(1, outcome, new DateTimeOffset(2026, 11, 16, 9, 30, 15, TimeSpan.FromHours(-5)));

        await NewStore().WriteAsync(state);
        var read = await NewStore().ReadAsync();

        Assert.AreEqual(state, read);
    }

    [TestMethod]
    public async Task Write_creates_the_folder_stores_the_outcome_as_text_and_leaves_no_temp_file()
    {
        await NewStore().WriteAsync(new OnboardingState(1, OnboardingOutcome.Completed, DateTimeOffset.UnixEpoch));

        StringAssert.Contains(File.ReadAllText(StatePath), "\"Completed\"");
        Assert.IsFalse(File.Exists(StatePath + ".tmp"));
        Assert.HasCount(1, Directory.GetFiles(_machine));
    }

    [TestMethod]
    public async Task Write_replaces_an_existing_state()
    {
        var store = NewStore();
        await store.WriteAsync(new OnboardingState(1, OnboardingOutcome.Completed, DateTimeOffset.UnixEpoch));
        var second = new OnboardingState(1, OnboardingOutcome.Completed, DateTimeOffset.UnixEpoch.AddDays(1));

        await store.WriteAsync(second);

        Assert.AreEqual(second, await NewStore().ReadAsync());
    }

    [TestMethod]
    public async Task Read_returns_null_when_the_file_or_folder_is_missing()
    {
        Assert.IsNull(await NewStore().ReadAsync());
    }

    [TestMethod]
    [DataRow("not json")]
    [DataRow("{\"version\": \"x\"}")]
    [DataRow("{\"version\":1,\"outcome\":\"Bogus\",\"recordedAt\":\"2026-01-01T00:00:00+00:00\"}")]
    [DataRow("{\"version\":1,\"outcome\":\"Skipped\",\"recordedAt\":\"2026-01-01T00:00:00+00:00\"}")]
    [DataRow("{\"version\":1,\"outcome\":\"ExistingInstall\",\"recordedAt\":\"2026-01-01T00:00:00+00:00\"}")]
    [DataRow("")]
    public async Task Read_returns_null_for_invalid_json_and_keeps_the_file(string content)
    {
        Directory.CreateDirectory(_machine);
        File.WriteAllText(StatePath, content);

        Assert.IsNull(await NewStore().ReadAsync());
        Assert.AreEqual(content, File.ReadAllText(StatePath));
    }

    [TestMethod]
    public void Write_throws_for_null_state_and_constructor_for_null_function()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => NewStore().WriteAsync(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new OnboardingStateStore(null!));
    }

    [TestMethod]
    public async Task Store_reads_the_folder_on_each_call()
    {
        var store = new OnboardingStateStore(() => _machine);
        await store.WriteAsync(new OnboardingState(1, OnboardingOutcome.Completed, DateTimeOffset.UnixEpoch));
        _machine = Path.Combine(_root, "Other");

        Assert.IsNull(await store.ReadAsync());
    }
}
