using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.App.Tests.Backend.Rendering;

[TestClass]
public sealed class TransitionGateTests
{
    [TestMethod]
    public void A_single_transition_completes_once()
    {
        var gate = new TransitionGate();
        int token = gate.Begin();

        Assert.IsTrue(gate.IsRunning);
        Assert.IsTrue(gate.Complete(token));
        Assert.IsFalse(gate.Complete(token), "a second completion of the same token does nothing");
        Assert.IsFalse(gate.IsRunning);
    }

    [TestMethod]
    public void A_take_during_a_crossfade_settles_it_and_the_old_completion_is_stale()
    {
        var gate = new TransitionGate();
        int first = gate.Begin();

        Assert.IsTrue(gate.Settle(), "the host settles the running crossfade before it draws the next slide");
        int second = gate.Begin();

        Assert.IsFalse(gate.Complete(first), "the first animation ends late and must not swap front and back again");
        Assert.IsTrue(gate.IsCurrent(second));
        Assert.IsTrue(gate.Complete(second));
    }

    [TestMethod]
    public void Settle_without_a_running_transition_changes_nothing()
    {
        var gate = new TransitionGate();
        Assert.IsFalse(gate.Settle());
        int token = gate.Begin();
        gate.Complete(token);
        Assert.IsFalse(gate.Settle());
    }

    [TestMethod]
    public void Forty_rapid_takes_complete_each_swap_at_most_once()
    {
        var gate = new TransitionGate();
        int swaps = 0;
        List<int> tokens = [];
        for (int take = 0; take < 40; take++)
        {
            if (gate.Settle())
                swaps++;
            tokens.Add(gate.Begin());
        }

        foreach (int token in tokens)
        {
            if (gate.Complete(token))
                swaps++;
        }

        Assert.AreEqual(40, swaps, "one swap for each take: 39 settled and 1 completed");
    }
}
