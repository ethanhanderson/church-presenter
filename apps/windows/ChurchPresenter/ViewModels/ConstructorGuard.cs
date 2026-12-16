using System;
using System.Runtime.CompilerServices;

namespace ChurchPresenter.ViewModels;

/// <summary>
/// Null guard for constructor parameters. A call has no branch, so a constructor with many dependencies stays within the
/// complexity limit (I132), where <c>x ?? throw</c> adds one branch per parameter.
/// </summary>
internal static class ConstructorGuard
{
    /// <summary>Ensures: returns <paramref name="value"/>; throws <see cref="ArgumentNullException"/> named for the argument when it is null.</summary>
    internal static T Required<T>(T? value, [CallerArgumentExpression(nameof(value))] string? name = null)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(value, name);
        return value;
    }
}
