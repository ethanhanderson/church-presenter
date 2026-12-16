using ChurchPresenter.Services.Content;

namespace ChurchPresenter.App.Tests.Services.Content;

[TestClass]
public sealed class ContentNamingTests
{
    [TestMethod]
    [DataRow("Sunday Morning", "Sunday Morning")]
    [DataRow("  Welcome: Everyone!  ", "Welcome Everyone!")]
    [DataRow("", "Untitled")]
    public void SanitizeFileName_uses_plain_text(string input, string expected)
    {
        Assert.AreEqual(expected, ContentNaming.SanitizeFileName(input));
    }

    [TestMethod]
    public void EnsureUniqueFilePath_appends_incrementing_suffix()
    {
        var directory = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);

        try
        {
            var first = Path.Combine(directory, "Welcome.cpres");
            File.WriteAllText(first, "first");

            var second = ContentNaming.EnsureUniqueFilePath(Path.Combine(directory, "Welcome.cpres"));
            Assert.AreEqual(Path.Combine(directory, "Welcome_2.cpres"), second);
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }

    [TestMethod]
    public void AllocateDirectoryName_appends_incrementing_suffix_for_folders()
    {
        var parent = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(parent);
        Directory.CreateDirectory(Path.Combine(parent, "Seasonal"));

        try
        {
            var allocated = ContentNaming.AllocateDirectoryName(parent, "Seasonal");
            Assert.AreEqual("Seasonal_2", Path.GetFileName(allocated));
        }
        finally
        {
            if (Directory.Exists(parent))
                Directory.Delete(parent, recursive: true);
        }
    }
}
