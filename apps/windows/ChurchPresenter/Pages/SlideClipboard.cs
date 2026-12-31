using ChurchPresenter.Data;
using Windows.ApplicationModel.DataTransfer;

namespace ChurchPresenter.Pages;

/// <summary>Slides on the clipboard, for the Show page and the Slides editor. Another app that takes them gets their words.</summary>
static class SlideClipboard
{
    const string Format = "ChurchPresenter slides";

    /// <summary>Returns false when an app holds the clipboard open. The user hears of it.</summary>
    public static bool Copy(IReadOnlyList<Slide> slides)
    {
        var data = new DataPackage { RequestedOperation = DataPackageOperation.Copy };
        data.SetData(Format, SlideEdits.Copy(slides));
        data.SetText(string.Join("\r\n\r\n", slides.Select(s => s.Text.Replace("\n", "\r\n"))));
        try { Clipboard.SetContent(data); return true; }
        catch (System.Runtime.InteropServices.COMException) { LiveState.Current.Announce("Another app uses the clipboard. Nothing was copied"); return false; }
    }

    public static bool HasSlides { get { try { return Clipboard.GetContent().Contains(Format); } catch (System.Runtime.InteropServices.COMException) { return false; } } }

    /// <summary>Puts the slides after another one and returns them; none when the clipboard has something else.</summary>
    public static async Task<IReadOnlyList<Slide>> PasteAsync(Slide after)
    {
        if (!HasSlides || !after.Item.HasWords) return Array.Empty<Slide>();
        // The service can change while the clipboard answers.
        try { if (await Clipboard.GetContent().GetDataAsync(Format) is string text && after.Item.Slides.Contains(after)) return SlideEdits.Paste(text, after); }
        catch (System.Runtime.InteropServices.COMException) { /* Another app changed the clipboard. */ }
        return Array.Empty<Slide>();
    }
}
