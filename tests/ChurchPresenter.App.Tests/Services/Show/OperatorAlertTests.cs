using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Services.Show;

namespace ChurchPresenter.App.Tests.Services.Show;

/// <summary>Unit tests for <see cref="OperatorAlert"/>, the only payload of a status icon (I175).</summary>
[ReferenceArea(ReferenceAreas.ShowWorkflow)]
[TestClass]
public sealed class OperatorAlertTests
{
    [TestMethod]
    public void I175_alert_kinds_are_failure_and_action_needed_only()
    {
        CollectionAssert.AreEquivalent(
            new[] { nameof(OperatorAlertKind.Failure), nameof(OperatorAlertKind.ActionNeeded) },
            Enum.GetNames<OperatorAlertKind>(),
            "an informational or success kind would let a confirmation light a status icon (I175)");
    }

    [TestMethod]
    public void I175_failure_factory_makes_a_failure_with_the_trimmed_message()
    {
        OperatorAlert alert = OperatorAlert.Failure("  Could not save: disk full.  ");

        Assert.AreEqual(OperatorAlertKind.Failure, alert.Kind);
        Assert.AreEqual("Could not save: disk full.", alert.Message);
    }

    [TestMethod]
    public void I175_action_needed_factory_makes_an_action_needed_alert()
    {
        OperatorAlert alert = OperatorAlert.ActionNeeded("Choose background media before saving.");

        Assert.AreEqual(OperatorAlertKind.ActionNeeded, alert.Kind);
        Assert.AreEqual("Choose background media before saving.", alert.Message);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    public void I175_a_blank_message_is_not_an_alert(string? message)
    {
        // Assert.Throws accepts a derived type, so it covers ArgumentNullException for null.
        Assert.Throws<ArgumentException>(() => OperatorAlert.Failure(message!));
        Assert.Throws<ArgumentException>(() => OperatorAlert.ActionNeeded(message!));
    }

    [TestMethod]
    public void I175_the_same_text_reported_twice_is_two_alerts()
    {
        // Each report is a new instance; value equality would hide a repeated failure.
        Assert.AreNotEqual(OperatorAlert.Failure("Take rejected."), OperatorAlert.Failure("Take rejected."));
    }
}
