using ChurchPresenter.Cloud.Model;

namespace ChurchPresenter.App.Tests.Cloud;

[TestClass]
public sealed class SyncPathTests
{
    [TestMethod(DisplayName = "I135 Parse accepts a valid path and keeps its casing")]
    [DataRow("a.txt")]
    [DataRow("Presentations/Sunday/slides.json")]
    [DataRow("Media/My Photo.PNG")]
    [DataRow("Machine/x")]
    public void Parse_accepts_valid_paths(string value)
    {
        var path = SyncPath.Parse(value);

        Assert.AreEqual(value, path.Value);
        Assert.IsTrue(path.IsValid);
    }

    [TestMethod(DisplayName = "I135 Parse rejects a path that could leave the content root")]
    [DataRow("")]
    [DataRow("/abs/a.txt")]
    [DataRow("a/b/")]
    [DataRow("a\\b")]
    [DataRow("a//b")]
    [DataRow("a/./b")]
    [DataRow("../a")]
    [DataRow("a/../b")]
    [DataRow("C:/a")]
    [DataRow("a/b:c")]
    [DataRow("a\u0001b")]
    public void Parse_rejects_traversal_and_unsafe_shapes(string value) =>
        Assert.ThrowsExactly<ArgumentException>(() => SyncPath.Parse(value));

    [TestMethod(DisplayName = "I135 Parse rejects a path longer than 1024")]
    public void Parse_rejects_over_length()
    {
        Assert.IsTrue(SyncPath.Parse(new string('a', 1024)).IsValid);
        Assert.ThrowsExactly<ArgumentException>(() => SyncPath.Parse(new string('a', 1025)));
    }

    [TestMethod(DisplayName = "I135 Parse rejects a reserved first segment in any case")]
    [DataRow("MachineState/x.json")]
    [DataRow("machinestate/x.json")]
    [DataRow(".cloud-trash/a")]
    [DataRow(".CLOUD-TRASH/a")]
    public void Parse_rejects_reserved_first_segment(string value) =>
        Assert.ThrowsExactly<ArgumentException>(() => SyncPath.Parse(value));

    [TestMethod(DisplayName = "I135 Parse rejects a segment that ends in a dot or a space")]
    [DataRow("a/b.")]
    [DataRow("a/b /c")]
    [DataRow("a./b")]
    public void Parse_rejects_trailing_dot_or_space(string value) =>
        Assert.ThrowsExactly<ArgumentException>(() => SyncPath.Parse(value));

    [TestMethod(DisplayName = "I135 Parse rejects a Windows device name with or without extension")]
    [DataRow("CON")]
    [DataRow("a/nul.txt")]
    [DataRow("Aux.json")]
    [DataRow("x/COM9")]
    [DataRow("x/lpt1.tar")]
    public void Parse_rejects_device_names(string value) =>
        Assert.ThrowsExactly<ArgumentException>(() => SyncPath.Parse(value));

    [TestMethod(DisplayName = "I135 Parse accepts names that only resemble device names")]
    [DataRow("COM10")]
    [DataRow("console.txt")]
    [DataRow("a/LPT")]
    public void Parse_accepts_near_device_names(string value) => Assert.IsTrue(SyncPath.Parse(value).IsValid);

    [TestMethod(DisplayName = "I135 equality and hash ignore case but Value keeps it")]
    public void Equality_is_case_insensitive()
    {
        var lower = SyncPath.Parse("presentations/a/x.json");
        var upper = SyncPath.Parse("Presentations/A/X.JSON");

        Assert.AreEqual(lower, upper);
        Assert.AreEqual(lower.GetHashCode(), upper.GetHashCode());
        Assert.AreEqual("Presentations/A/X.JSON", upper.Value);
        Assert.AreNotEqual(lower, SyncPath.Parse("presentations/a/y.json"));
    }

    [TestMethod(DisplayName = "I135 default is invalid")]
    public void Default_is_invalid()
    {
        var none = default(SyncPath);

        Assert.IsFalse(none.IsValid);
        Assert.IsNull(none.Value);
        Assert.AreEqual(string.Empty, none.ToString());
        Assert.AreNotEqual(none, SyncPath.Parse("a"));
    }
}
