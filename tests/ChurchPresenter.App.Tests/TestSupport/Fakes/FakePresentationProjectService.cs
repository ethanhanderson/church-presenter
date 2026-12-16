using ChurchPresenter.Models.Documents;
using ChurchPresenter.Services.Documents;

namespace ChurchPresenter.App.Tests.TestSupport.Fakes;

/// <summary>
/// Hand-written test double for <see cref="IPresentationProjectService"/>. A member without a handler behaves like a loose mock:
/// it returns a default value, an empty collection, or a completed task, and records the call.
/// </summary>
internal sealed class FakePresentationProjectService : IPresentationProjectService
{
    private readonly Lock _gate = new();

    /// <summary>Names of the members that were called, in call order.</summary>
    public List<string> Invocations { get; } = [];

    public Func<string, PresentationProject>? OpenHandler { get; set; }

    public List<string> OpenCalls { get; } = [];

    public PresentationProject Open(string path)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(Open));
            OpenCalls.Add(path);
        }

        return OpenHandler is { } handler ? handler(path) : default!;
    }

    public Action<PresentationProject, string>? SaveHandler { get; set; }

    public List<(PresentationProject Project, string Path)> SaveCalls { get; } = [];

    public void Save(PresentationProject project, string path)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(Save));
            SaveCalls.Add((project, path));
        }

        SaveHandler?.Invoke(project, path);
    }

    /// <summary>Forgets every recorded call, like <c>Mock.Invocations.Clear()</c>.</summary>
    public void ClearInvocations()
    {
        lock (_gate)
        {
            Invocations.Clear();
            OpenCalls.Clear();
            SaveCalls.Clear();
        }
    }
}
