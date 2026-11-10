using ChurchPresenter.Diagnostics;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Hosting;

public sealed class UnexpectedExceptionFormattingTests
{
    [Fact]
    public void GetDisplayMessage_aggregate_uses_inner_message_when_outer_is_empty()
    {
        var inner = new IOException("file locked");
        var aggregate = new AggregateException(string.Empty, inner);

        UnexpectedExceptionFormatting.GetDisplayMessage(aggregate).Should().Be("file locked");
    }

    [Fact]
    public void FormatStatusMessage_aggregate_without_message_uses_type_name()
    {
        var aggregate = new AggregateException();

        UnexpectedExceptionFormatting.FormatStatusMessage(aggregate, canRecover: true)
            .Should().Be("Recovered from an unexpected error: AggregateException");
    }

    [Fact]
    public void FormatCrashDetail_aggregate_includes_inner_types()
    {
        var aggregate = new AggregateException(
            new IOException("locked"),
            new InvalidOperationException());

        string detail = UnexpectedExceptionFormatting.FormatCrashDetail(aggregate);

        detail.Should().Contain("IOException: locked");
        detail.Should().Contain("InvalidOperationException");
    }
}
