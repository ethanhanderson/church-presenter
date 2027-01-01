using ChurchPresenter.Data;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace ChurchPresenter.Tests;

/// <summary>How the Show page shares the window. The sizes are of the page, so a little less than those of the window.</summary>
[TestClass, DoNotParallelize]
public sealed class ShowSpaceTests
{
    static readonly (double Width, double Height)[] Pages = [(1000, 600), (1052, 650), (1232, 670), (1488, 766), (1872, 982), (2512, 1390), (3792, 2110)];

    [TestInitialize, TestCleanup]
    public void Usual() => ShowSpace.Restore(null);

    static double Live(double width, double height) => ShowSpace.Live(width, height, ShowSpace.Sidebar(width));

    [TestMethod]
    public void EachPartKeepsItsRoom()
    {
        foreach (double? share in new double?[] { null, 0.01, 0.3, 0.99 })
            foreach (var (width, height) in Pages)
            {
                ShowSpace.LiveShare = share;
                double live = Live(width, height), sidebar = ShowSpace.Sidebar(width);
                Assert.IsGreaterThanOrEqualTo(ShowSpace.LiveLeast, live, $"{share} {width}");
                // The smallest window of all gives the live column its room first.
                if (width >= 1052) Assert.IsGreaterThanOrEqualTo(ShowSpace.SlidesLeast, width - sidebar - live, $"{share} {width}");
                Assert.IsLessThanOrEqualTo(height / 2, ShowSpace.PreviewMost(height));
                Assert.IsGreaterThanOrEqualTo(240, height - ShowSpace.Media(height), "the slides over the media pane");
            }
    }

    [TestMethod]
    public void TheLiveColumnKeepsItsPartOfTheWindow()
    {
        ShowSpace.LiveShare = 0.3;
        Assert.AreEqual(562, Live(1872, 982));
        Assert.AreEqual(754, Live(2512, 1390));
        // A small window has no room for that. The choice is still there when the window is large again.
        ShowSpace.LiveShare = 0.5;
        Assert.IsLessThan(0.5 * 1232, Live(1232, 670));
        Assert.AreEqual(0.5, ShowSpace.LiveShare);
    }

    [TestMethod]
    public void AStoredShareThatIsNoPartOfAWindowCountsAsNone()
    {
        int times = 0;
        void Count() => times++;
        ShowSpace.Restored += Count;
        try
        {
            foreach (double bad in new[] { 0, -1, 1, 300, double.NaN })
            {
                ShowSpace.Restore(bad);
                Assert.IsNull(ShowSpace.LiveShare, $"{bad}");
            }
            ShowSpace.Restore(0.25);
            Assert.AreEqual(0.25, ShowSpace.LiveShare);
            Assert.AreEqual(6, times);
        }
        finally { ShowSpace.Restored -= Count; }
    }

    [TestMethod]
    public void CardsFillTheRowNearTheWishedSize()
    {
        for (double room = 100; room < 3000; room += 7)
            foreach (double wish in new double[] { 140, 200, 260, 420 })
            {
                var (columns, width) = ShowSpace.Cards(room, wish, 12);
                double used = columns * width + (columns - 1) * 12;
                Assert.IsGreaterThanOrEqualTo(1, columns);
                Assert.IsLessThanOrEqualTo(room, used, $"{room} {wish}");
                Assert.IsGreaterThan(room - columns, used, $"{room} {wish}: no gap at the right edge");
                if (room > 2 * wish) Assert.IsLessThanOrEqualTo(0.5 * wish, Math.Abs(width - wish), $"{room} {wish}");
            }
    }

    [TestMethod]
    public void ANarrowPaneHasSmallerCardsAndAWidePaneMoreOfThem()
    {
        static int Columns(double pane) => ShowSpace.Cards(pane - 44, ShowSpace.Wish(200, pane), 12).Columns;
        Assert.IsLessThan(ShowSpace.Wish(200, 1400), ShowSpace.Wish(200, 680));
        Assert.AreEqual(4, Columns(680));
        Assert.IsGreaterThan(Columns(680), Columns(1400));
        for (double pane = 480; pane < 3000; pane += 10) Assert.IsGreaterThanOrEqualTo(Columns(pane), Columns(pane + 10), $"{pane}");
    }
}
