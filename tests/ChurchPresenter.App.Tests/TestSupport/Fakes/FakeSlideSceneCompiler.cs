using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.App.Tests.TestSupport.Fakes;

/// <summary>
/// Hand-written test double for <see cref="ISlideSceneCompiler"/>. A member without a handler behaves like a loose mock:
/// it returns a default value, an empty collection, or a completed task, and records the call.
/// </summary>
internal sealed class FakeSlideSceneCompiler : ISlideSceneCompiler
{
    private readonly Lock _gate = new();

    /// <summary>Names of the members that were called, in call order.</summary>
    public List<string> Invocations { get; } = [];

    /// <summary>When true, a call to a method without a handler throws, like a strict mock.</summary>
    public bool Strict { get; init; }

    public Func<SceneCompileRequest, SceneCompileResult>? CompileHandler { get; set; }

    public List<SceneCompileRequest> CompileCalls { get; } = [];

    public SceneCompileResult Compile(SceneCompileRequest request)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(Compile));
            CompileCalls.Add(request);
        }

        if (Strict && CompileHandler is null)
            throw new InvalidOperationException("Strict fake: Compile has no handler.");

        return CompileHandler is { } handler ? handler(request) : default!;
    }

    /// <summary>Forgets every recorded call, like <c>Mock.Invocations.Clear()</c>.</summary>
    public void ClearInvocations()
    {
        lock (_gate)
        {
            Invocations.Clear();
            CompileCalls.Clear();
        }
    }
}
