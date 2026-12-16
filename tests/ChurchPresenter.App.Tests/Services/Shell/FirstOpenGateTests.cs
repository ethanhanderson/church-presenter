using ChurchPresenter.Services.Shell;

namespace ChurchPresenter.App.Tests.Services.Shell;

/// <summary>The session gate behind the first-open content entrance (I176).</summary>
[TestClass]
public sealed class FirstOpenGateTests
{
    [TestMethod]
    public void I176_a_key_is_claimed_once_per_session()
    {
        var gate = new FirstOpenGate();

        Assert.IsTrue(gate.TryClaim(FirstOpenKeys.Show));
        Assert.IsFalse(gate.TryClaim(FirstOpenKeys.Show));
        Assert.IsFalse(gate.TryClaim(FirstOpenKeys.Show));
    }

    [TestMethod]
    public void I176_each_page_key_has_its_own_first_open()
    {
        var gate = new FirstOpenGate();

        Assert.IsTrue(gate.TryClaim(FirstOpenKeys.Show));
        Assert.IsTrue(gate.TryClaim(FirstOpenKeys.Editor));
        Assert.IsFalse(gate.TryClaim(FirstOpenKeys.Show));
        Assert.IsFalse(gate.TryClaim(FirstOpenKeys.Editor));
        Assert.IsTrue(gate.TryClaim(FirstOpenKeys.Settings));
    }

    [TestMethod]
    public void I176_HasOpened_follows_claims_and_keys_compare_ordinally()
    {
        var gate = new FirstOpenGate();

        Assert.IsFalse(gate.HasOpened(FirstOpenKeys.Reflow));
        gate.TryClaim(FirstOpenKeys.Reflow);
        Assert.IsTrue(gate.HasOpened(FirstOpenKeys.Reflow));
        Assert.IsFalse(gate.HasOpened(FirstOpenKeys.Reflow.ToUpperInvariant()));
    }

    [TestMethod]
    public void I176_a_new_session_starts_with_no_page_opened()
    {
        var first = new FirstOpenGate();
        first.TryClaim(FirstOpenKeys.ThemeLibrary);

        var next = new FirstOpenGate();

        Assert.IsTrue(next.TryClaim(FirstOpenKeys.ThemeLibrary));
    }

    [TestMethod]
    public void I176_only_one_of_many_concurrent_claims_wins()
    {
        var gate = new FirstOpenGate();
        int wins = 0;

        Parallel.For(0, 64, _ =>
        {
            if (gate.TryClaim(FirstOpenKeys.Show))
                Interlocked.Increment(ref wins);
        });

        Assert.AreEqual(1, wins);
    }

    [TestMethod]
    public void I176_an_empty_key_is_rejected()
    {
        var gate = new FirstOpenGate();

        Assert.ThrowsExactly<ArgumentException>(() => gate.TryClaim(string.Empty));
        Assert.ThrowsExactly<ArgumentNullException>(() => gate.HasOpened(null!));
    }
}
