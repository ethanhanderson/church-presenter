namespace ChurchPresenter.App.Tests.TestSupport;

/// <summary>Sequence checks that MSTest <see cref="Assert"/> has no direct method for.</summary>
internal static class Sequences
{
    /// <summary>
    /// True when every item of <paramref name="expected"/> occurs in <paramref name="source"/> in the same order.
    /// Other items may occur between them, so a test can state an order without listing the whole sequence.
    /// </summary>
    public static bool ContainsInOrder<T>(IEnumerable<T> source, IEnumerable<T> expected)
    {
        using var wanted = expected.GetEnumerator();
        if (!wanted.MoveNext())
            return true;

        var comparer = EqualityComparer<T>.Default;
        foreach (var item in source)
        {
            if (comparer.Equals(item, wanted.Current) && !wanted.MoveNext())
                return true;
        }

        return false;
    }
}
