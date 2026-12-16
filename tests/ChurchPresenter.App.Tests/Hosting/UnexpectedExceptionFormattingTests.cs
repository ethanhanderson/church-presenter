using ChurchPresenter.Diagnostics;

namespace ChurchPresenter.App.Tests.Hosting;

[TestClass]
public sealed class UnexpectedExceptionFormattingTests
{
    [TestMethod]
    public void GetDisplayMessage_aggregate_uses_inner_message_when_outer_is_empty()
    {
        var inner = new IOException("file locked");
        var aggregate = new AggregateException(string.Empty, inner);

        Assert.AreEqual("file locked", UnexpectedExceptionFormatting.GetDisplayMessage(aggregate));
    }

    [TestMethod]
    public void FormatStatusMessage_aggregate_without_message_uses_type_name()
    {
        var aggregate = new AggregateException();

        Assert.AreEqual("Recovered from an unexpected error: AggregateException", UnexpectedExceptionFormatting.FormatStatusMessage(aggregate, canRecover: true));
    }

    [TestMethod]
    public void FormatCrashDetail_aggregate_includes_inner_types()
    {
        var aggregate = new AggregateException(
            new IOException("locked"),
            new InvalidOperationException());

        string detail = UnexpectedExceptionFormatting.FormatCrashDetail(aggregate);

        Assert.Contains("IOException: locked", detail);
        Assert.Contains("InvalidOperationException", detail);
    }
}
