using ChurchPresenter.Data;
using ChurchPresenter.Pages.Edit;
using Microsoft.UI.Xaml;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace ChurchPresenter.Controls.Editor;

// What other apps give the canvas: files that the user drops or pastes, a picture, or words. A file goes into the library first, as each
// picture of a slide does, and then its object is on the canvas.
public sealed partial class EditorCanvas
{
    /// <summary>More words than this are a document and not the words of an object.</summary>
    const int MostWords = 4000;

    void StartDrop()
    {
        View.AllowDrop = true;
        View.DragOver += (_, e) =>
        {
            if (!e.DataView.Contains(StandardDataFormats.StorageItems) || !MediaBin.CanChange || MediaImport.IsRunning || Objects is null) return;
            e.AcceptedOperation = DataPackageOperation.Copy;
            e.DragUIOverride.Caption = "Add to the library and to the canvas";
        };
        View.Drop += async (_, e) =>
        {
            if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
            var at = ToFrame(e.GetPosition(View));
            var wait = e.GetDeferral();
            List<string> paths;
            try { paths = (await e.DataView.GetStorageItemsAsync()).Select(i => i.Path).Where(p => p.Length > 0).ToList(); }
            finally { wait.Complete(); }
            await AddFiles(paths, at);
        };
    }

    /// <summary>The object for words of another app; null when there are none.</summary>
    internal static CanvasObject? WordsOf(string text)
    {
        text = text.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
        if (text.Length == 0) return null;
        if (text.Length > MostWords) text = text[..MostWords];
        return new() { Kind = CanvasKind.Text, Name = "Text", Text = text, X = 160, Y = 240, W = 1600, H = 600, FontSize = 72 };
    }

    /// <summary>Takes files into the library and puts the pictures and videos of them on the canvas.</summary>
    /// <param name="at">The middle of the first one; null for the middle of the canvas.</param>
    async Task AddFiles(IReadOnlyList<string> paths, Point? at)
    {
        if (paths.Count == 0 || Objects is not { } on) return;
        if (!MediaBin.CanChange || MediaImport.IsRunning) { LiveState.Current.Announce("Another import runs. Try again when it is done"); return; }
        var added = await MediaImport.RunAsync(paths, null, null);
        if (MediaImport.Failed is [var first, ..]) LiveState.Current.Announce(first);
        // The user can be on another slide by now. The files are in the library then.
        if (Objects != on) return;
        foreach (var (o, i) in added.Where(i => !i.IsAudio).Select(InsertMenus.Picture).Select(o => SlideSize.Fit(o, SlideSize.Normal, FrameSize)).Select((o, i) => (o, i)))
        {
            if (at is { } p) (o.X, o.Y) = (Math.Round(p.X - o.W / 2) + 40 * i, Math.Round(p.Y - o.H / 2) + 40 * i);
            Selection.Insert("Add", o);
        }
    }

    async Task AddBitmap(RandomAccessStreamReference picture)
    {
        var folder = Directory.CreateTempSubdirectory("ChurchPresenter");
        try
        {
            var file = Path.Combine(folder.FullName, "Pasted picture.png");
            using (var from = await picture.OpenReadAsync())
            using (var made = new InMemoryRandomAccessStream())
            {
                using var bitmap = await (await BitmapDecoder.CreateAsync(from)).GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
                var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, made);
                encoder.SetSoftwareBitmap(bitmap);
                await encoder.FlushAsync();
                made.Seek(0);
                using var to = File.Create(file);
                await made.AsStreamForRead().CopyToAsync(to);
            }
            await AddFiles(new[] { file }, null);
        }
        finally { folder.Delete(true); }
    }
}
