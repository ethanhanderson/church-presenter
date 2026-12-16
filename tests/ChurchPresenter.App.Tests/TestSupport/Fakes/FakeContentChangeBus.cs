using ChurchPresenter.Models.Content;
using ChurchPresenter.Services.Content;

namespace ChurchPresenter.App.Tests.TestSupport.Fakes;

/// <summary>
/// Hand-written test double for <see cref="IContentChangeBus"/>. A member without a handler behaves like a loose mock:
/// it returns a default value, an empty collection, or a completed task, and records the call.
/// </summary>
internal sealed class FakeContentChangeBus : IContentChangeBus
{
    private readonly Lock _gate = new();

    /// <summary>Names of the members that were called, in call order.</summary>
    public List<string> Invocations { get; } = [];

    public event EventHandler<ContentChangeEvent>? Changed;

    /// <summary>Raises <see cref="Changed"/>.</summary>
    public void RaiseChanged(object? sender, ContentChangeEvent e) => Changed?.Invoke(sender, e);

    public Action<ContentChangeEvent>? PublishHandler { get; set; }

    public List<ContentChangeEvent> PublishCalls { get; } = [];

    public void Publish(ContentChangeEvent change)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(Publish));
            PublishCalls.Add(change);
        }

        PublishHandler?.Invoke(change);
    }

    /// <summary>Forgets every recorded call, like <c>Mock.Invocations.Clear()</c>.</summary>
    public void ClearInvocations()
    {
        lock (_gate)
        {
            Invocations.Clear();
            PublishCalls.Clear();
        }
    }
}
