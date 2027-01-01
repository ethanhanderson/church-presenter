using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using ChurchPresenter.Storage;
using Microsoft.Graphics.Canvas.Text;
using Microsoft.Win32;

namespace ChurchPresenter.Data;

/// <summary>
/// The fonts of Windows as they are now: where their files are, and how to add one. Win2D and Windows see a new font at once, but the XAML controls
/// see it only after a start of the app. So what the app draws with is not here: see <see cref="Controls.Editor.FontFacts"/>. Any thread.
/// </summary>
static unsafe class SystemFonts
{
    /// <summary>The fonts that only this user has. An app needs no administrator to add one.</summary>
    public static string UserFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\Fonts");
    public const string UserKey = @"Software\Microsoft\Windows NT\CurrentVersion\Fonts";

    /// <summary>The names of the family in a file. Empty when Windows finds no font in it.</summary>
    public static IReadOnlyList<string> FamiliesIn(string file)
    {
        try
        {
            using var set = new CanvasFontSet(new Uri(file));
            return new[] { CanvasFontPropertyIdentifier.FamilyName, CanvasFontPropertyIdentifier.PreferredFamilyName }.SelectMany(set.GetPropertyValues).Select(v => v.Value)
                .Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException or ArgumentException) { return []; }
    }

    /// <summary>Whether this PC has a family, and the files of each weight and style of it.</summary>
    public static (bool IsHere, IReadOnlyList<string> Files) Find(string family)
    {
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool isHere = false;
        using var all = CanvasFontSet.GetSystemFontSet();
        // Windows splits some fonts by their optical size, and content can name the whole font or one part of it.
        foreach (var name in new[] { CanvasFontPropertyIdentifier.PreferredFamilyName, CanvasFontPropertyIdentifier.FamilyName })
        {
            using var set = all.GetMatchingFonts([new CanvasFontProperty { Identifier = name, Value = family, Locale = "" }]);
            foreach (var face in set.Fonts)
                using (face)
                {
                    isHere = true;
                    if (FileOf(face) is { } file) files.Add(file);
                }
        }
        return (isHere, files.Order(StringComparer.OrdinalIgnoreCase).ToList());
    }

    /// <summary>
    /// True for a font that Windows brings. Its files belong to Windows itself, and those that somebody installed for all users belong to that
    /// person or to the administrators.
    /// </summary>
    public static bool IsOfWindows(string file)
    {
        if (!IsIn(file, Environment.GetFolderPath(Environment.SpecialFolder.Fonts))) return false;
        try
        {
            return new FileInfo(file).GetAccessControl(AccessControlSections.Owner).GetOwner(typeof(SecurityIdentifier)) is not SecurityIdentifier owner
                || owner.IsWellKnown(WellKnownSidType.LocalSystemSid) || owner.Value == "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464"; // TrustedInstaller, the same on each PC.
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { return true; } // Not known, so no copy.
    }

    /// <summary>True for a font that somebody installed. Programs such as Adobe Fonts give Windows fonts from a place of their own, and those stay there.</summary>
    public static bool IsInstalled(string file) => IsIn(file, UserFolder) || IsIn(file, Environment.GetFolderPath(Environment.SpecialFolder.Fonts));
    static bool IsIn(string file, string folder) => Path.GetDirectoryName(file)?.Equals(folder, StringComparison.OrdinalIgnoreCase) == true;

    // ---- The file of a font ----

    /// <summary>Win2D does not say where a font is, but its DirectWrite object does. Null for a font that is in no file of this PC.</summary>
    static string? FileOf(CanvasFontFace face)
    {
        nint wrapper = 0, native = 0, reference = 0, file = 0, loader = 0, local = 0;
        try
        {
            wrapper = WinRT.MarshalInspectable<CanvasFontFace>.FromManaged(face);
            var (resource, font, files) = (new Guid("5F10688D-EA55-4D55-A3B0-4DDB55C0C20A"), new Guid("5E7FA7CA-DDE3-424C-89F0-9FCD6FED58CD"), new Guid("B2D9F3EC-C9FE-4A11-A2EC-D86208F7C0A2"));
            if (Marshal.QueryInterface(wrapper, resource, out native) < 0) return null; // ICanvasResourceWrapperNative
            if (((delegate* unmanaged<nint, nint, float, Guid*, nint*, int>)Slot(native, 3))(native, 0, 0, &font, &reference) < 0) return null; // IDWriteFontFaceReference
            if (((delegate* unmanaged<nint, nint*, int>)Slot(reference, 8))(reference, &file) < 0) return null;
            void* key;
            uint size, length;
            if (((delegate* unmanaged<nint, void**, uint*, int>)Slot(file, 3))(file, &key, &size) < 0 || ((delegate* unmanaged<nint, nint*, int>)Slot(file, 4))(file, &loader) < 0) return null;
            if (Marshal.QueryInterface(loader, files, out local) < 0) return null; // IDWriteLocalFontFileLoader
            if (((delegate* unmanaged<nint, void*, uint, uint*, int>)Slot(local, 4))(local, key, size, &length) < 0) return null;
            var path = new char[length + 1];
            fixed (char* to = path)
                if (((delegate* unmanaged<nint, void*, uint, char*, uint, int>)Slot(local, 5))(local, key, size, to, length + 1) < 0) return null;
            return new string(path, 0, (int)length);
        }
        finally { foreach (var p in new[] { local, loader, file, reference, native, wrapper }) if (p != 0) Marshal.Release(p); }
    }

    static nint Slot(nint of, int at) => (*(nint**)of)[at];

    // ---- Install ----

    /// <summary>
    /// Installs fonts for the user of now, as Windows does after “Install” in the menu of a font file: a copy in the folder of the user, a line in the
    /// registry so that the font is there after the next sign-in, and a message to the open programs. Ensures: no file and no line that was there
    /// before changes; after an error nothing of these fonts is left. Requires: the family is not on this PC.
    /// </summary>
    public static void Install(IReadOnlyList<StoredFont> fonts) => Install(fonts, UserFolder, UserKey, load: true);

    internal static void Install(IReadOnlyList<StoredFont> fonts, string folder, string keyName, bool load)
    {
        var undo = new Stack<Action>();
        Directory.CreateDirectory(folder);
        using var key = Registry.CurrentUser.CreateSubKey(keyName);
        try
        {
            foreach (var f in fonts)
            {
                var file = FreeFile(f, folder);
                if (!File.Exists(file)) { undo.Push(() => File.Delete(file)); File.Copy(f.File, file); }
                var line = FreeLine(f, file, key);
                if (key.GetValue(line) is null) { undo.Push(() => key.DeleteValue(line, false)); key.SetValue(line, file); }
                if (!load) continue;
                if (AddFontResourceW(file) == 0) throw new IOException($"Windows does not take the font {f.Facts.Name}.");
                undo.Push(() => RemoveFontResourceW(file));
            }
        }
        catch
        {
            foreach (var step in undo) try { step(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            throw;
        }
        finally { if (load) SendNotifyMessageW(0xFFFF, 0x1D, 0, 0); } // WM_FONTCHANGE to all windows. It does not wait for a program that hangs.
    }

    /// <summary>A place that no other file has. One with the same content is the font itself, for example from a try that stopped.</summary>
    static string FreeFile(StoredFont f, string folder)
    {
        var name = LibraryPaths.FileName(f.Facts.Name);
        for (int n = 1; ; n++)
        {
            var file = Path.Combine(folder, $"{name}{(n == 1 ? "" : $" {n}")}{f.Facts.Extension}");
            if (!File.Exists(file) || new FileInfo(file).Length == f.Bytes && MediaFiles.Hash(file) == f.Sha256) return file;
        }
    }

    static string FreeLine(StoredFont f, string file, RegistryKey key)
    {
        var kind = f.Facts.Extension == ".otf" ? "OpenType" : "TrueType";
        for (int n = 1; ; n++)
        {
            var line = $"{f.Facts.Name}{(n == 1 ? "" : $" {n}")} ({kind})";
            if (key.GetValue(line) is not { } there || file.Equals(there as string, StringComparison.OrdinalIgnoreCase)) return line;
        }
    }

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)] static extern int AddFontResourceW(string file);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)] static extern bool RemoveFontResourceW(string file);
    [DllImport("user32.dll", ExactSpelling = true)] static extern bool SendNotifyMessageW(nint window, uint message, nint a, nint b);
}
