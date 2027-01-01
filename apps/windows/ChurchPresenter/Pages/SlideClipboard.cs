using ChurchPresenter.Data;
using Windows.ApplicationModel.DataTransfer;

namespace ChurchPresenter.Pages;

/// <summary>
/// Slides on the clipboard, for the Show page and the Slides editor. Another app that takes them gets their words. Slides of one workspace do not go
/// into another one, where their theme and media are not.
/// </summary>
static class SlideClipboard
{
    static string Format => OwnFormat("ChurchPresenter slides");

    /// <summary>The name of a clipboard format with the library in it, so that only a window of the same library finds the data.</summary>
    internal static string OwnFormat(string name) => $"{name} {Commands.AgentProtocol.KeyOf(AppLibrary.Folder)[..16]}";

    /// <summary>True when the clipboard has data of this format from another library. The user then hears why nothing is pasted.</summary>
    internal static bool IsOfAnother(DataPackageView data, string name)
    {
        if (!data.AvailableFormats.Any(f => f.StartsWith(name, StringComparison.Ordinal) && f != OwnFormat(name))) return false;
        LiveState.Current.Announce("That is from another workspace, so it was not pasted. To move content, export it to a package there and import it here");
        return true;
    }

    /// <summary>After a paste that had no slides: says so when they are there, but of another workspace.</summary>
    public static void SayWhyNot() { try { IsOfAnother(Clipboard.GetContent(), "ChurchPresenter slides"); } catch (System.Runtime.InteropServices.COMException) { } }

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
        // The service can change while the clipboard answers.
        try
        {
            if (!after.Item.HasWords || !HasSlides) { SayWhyNot(); return Array.Empty<Slide>(); }
            if (await Clipboard.GetContent().GetDataAsync(Format) is string text && after.Item.Slides.Contains(after)) return SlideEdits.Paste(text, after);
        }
        catch (System.Runtime.InteropServices.COMException) { /* Another app changed the clipboard. */ }
        return Array.Empty<Slide>();
    }
}
