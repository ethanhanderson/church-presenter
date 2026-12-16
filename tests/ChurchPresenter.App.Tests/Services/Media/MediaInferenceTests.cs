
namespace ChurchPresenter.App.Tests.Services.Media;

[TestClass]
public sealed class MediaInferenceTests
{
    [TestMethod]
    public void ResolveEffectiveMediaType_prefers_extension_when_catalogued_as_image_but_file_is_video()
    {
        Assert.AreEqual("video", MediaInference.ResolveEffectiveMediaType("image", @"C:\Media\clip.mp4"));
        Assert.AreEqual("video", MediaInference.ResolveEffectiveMediaType("image", "Media/Files/abc123.mp4"));
    }

    [TestMethod]
    public void ResolveEffectiveMediaType_keeps_catalogued_video_when_extension_is_ambiguous()
    {
        Assert.AreEqual("video", MediaInference.ResolveEffectiveMediaType("video", "Media/Files/unknown.bin"));
    }

    [TestMethod]
    public void InferMediaTypeFromPath_detects_audio_extensions()
    {
        Assert.AreEqual("audio", MediaInference.InferMediaTypeFromPath(@"D:\sounds\track.m4a"));
    }
}