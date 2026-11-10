using System.Runtime.InteropServices;
using System.Text;

namespace ChurchPresenter.Services.Editor;

/// <summary>
/// OpenType features present in an installed family, read from that face's GSUB and name tables.
/// </summary>
public sealed class OpenTypeFaceFeatures
{
    private static readonly Dictionary<string, OpenTypeFaceFeatures> Cache = new(StringComparer.OrdinalIgnoreCase);

    private OpenTypeFaceFeatures(
        bool read,
        IReadOnlySet<string> tags,
        IReadOnlyList<StylisticSetFeature> sets,
        IReadOnlyList<VariableFontAxis> axes)
    {
        Read = read;
        Tags = tags;
        StylisticSets = sets;
        Axes = axes;
    }

    public bool Read { get; }

    public IReadOnlySet<string> Tags { get; }

    public IReadOnlyList<StylisticSetFeature> StylisticSets { get; }

    public IReadOnlyList<VariableFontAxis> Axes { get; }

    public bool Has(string tag) => Tags.Contains(tag);

    public static OpenTypeFaceFeatures For(string? family, int weight, bool italic)
    {
        string key = $"{family}|{weight}|{(italic ? 1 : 0)}";
        lock (Cache)
        {
            if (Cache.TryGetValue(key, out OpenTypeFaceFeatures? cached))
                return cached;
        }

        OpenTypeFaceFeatures features = Lookup(family, weight, italic);
        lock (Cache)
            Cache[key] = features;

        return features;
    }

    private static OpenTypeFaceFeatures Lookup(string? family, int weight, bool italic)
    {
        if (string.IsNullOrWhiteSpace(family))
            return Fallback();

        IFactory? factory = null;
        ICollection? collection = null;
        IFamily? fontFamily = null;
        IFont? font = null;
        IFace? face = null;
        try
        {
            Guid iid = new("b859ee5a-d838-4b5b-a2e8-1adc7d93db48");
            if (Native.DWriteCreateFactory(0, ref iid, out factory) < 0 || factory is null)
                return Fallback();

            factory.GetSystemFontCollection(out collection, 0);
            if (collection is null)
                return Fallback();

            collection.FindFamilyName(family, out uint index, out int exists);
            if (exists == 0)
                return Fallback();

            collection.GetFontFamily(index, out fontFamily);
            if (fontFamily is null)
                return Fallback();

            int faceWeight = weight >= 600 ? 700 : 400;
            int faceStyle = italic ? 2 : 0;
            try
            {
                fontFamily.GetFirstMatchingFont(faceWeight, 5, faceStyle, out font);
            }
            catch (COMException)
            {
                fontFamily.GetFirstMatchingFont(400, 5, 0, out font);
            }

            font?.CreateFontFace(out face);
            if (face is null)
                return Fallback();

            byte[] names = CopyTable(face, Tag("name"));
            var tags = new HashSet<string>(StringComparer.Ordinal);
            var sets = new List<StylisticSetFeature>();
            ReadFeatures(CopyTable(face, Tag("GSUB")), names, tags, sets);
            ReadFeatures(CopyTable(face, Tag("GPOS")), names, tags, sets);
            IReadOnlyList<VariableFontAxis> axes = ReadAxes(CopyTable(face, Tag("fvar")), names);
            return new OpenTypeFaceFeatures(true, tags, sets, axes);
        }
        catch (Exception)
        {
            return Fallback();
        }
        finally
        {
            Release(face);
            Release(font);
            Release(fontFamily);
            Release(collection);
            Release(factory);
        }
    }

    private static OpenTypeFaceFeatures Fallback()
    {
        string[] tags = ["liga", "dlig", "ordn", "kern", "zero", "case", "cpsp", "frac", "lnum", "onum", "pnum", "tnum"];
        var sets = new List<StylisticSetFeature>();
        for (int set = 1; set <= 20; set++)
            sets.Add(new StylisticSetFeature(set, $"Stylistic set {set}"));

        return new OpenTypeFaceFeatures(false, new HashSet<string>(tags, StringComparer.Ordinal), sets, []);
    }

    private static IReadOnlyList<VariableFontAxis> ReadAxes(byte[] table, byte[] names)
    {
        if (table.Length < 16)
            return [];

        int offset = U16(table, 4);
        int count = U16(table, 8);
        int size = U16(table, 10);
        if (count <= 0 || size < 20 || offset <= 0)
            return [];

        var axes = new List<VariableFontAxis>(count);
        for (int i = 0; i < count; i++)
        {
            int record = offset + (i * size);
            if (record + 20 > table.Length)
                break;

            string tag = Encoding.ASCII.GetString(table, record, 4).ToLowerInvariant();
            float min = Fixed(table, record + 4);
            float fallback = Fixed(table, record + 8);
            float max = Fixed(table, record + 12);
            if (max <= min)
                continue;

            string? named = ReadName(names, U16(table, record + 18));
            axes.Add(new VariableFontAxis(
                tag,
                string.IsNullOrWhiteSpace(named) ? tag : named,
                min,
                fallback,
                max,
                []));
        }

        ApplyInstanceStops(table, offset, count, size, axes);
        return axes;
    }

    private static void ApplyInstanceStops(byte[] table, int offset, int axisCount, int axisSize, List<VariableFontAxis> axes)
    {
        int instanceCount = U16(table, 12);
        int instanceSize = U16(table, 14);
        if (instanceCount <= 0 || instanceSize < 4 + (axes.Count * 4) || axes.Count == 0)
            return;

        int start = offset + (axisCount * axisSize);
        var samples = new List<float>[axes.Count];
        for (int axis = 0; axis < axes.Count; axis++)
            samples[axis] = new List<float>();

        for (int i = 0; i < instanceCount; i++)
        {
            int record = start + (i * instanceSize);
            if (record + 4 + (axes.Count * 4) > table.Length)
                break;

            for (int axis = 0; axis < axes.Count; axis++)
            {
                float value = Fixed(table, record + 4 + (axis * 4));
                if (value >= axes[axis].Min - 0.05f && value <= axes[axis].Max + 0.05f)
                    samples[axis].Add(value);
            }
        }

        for (int axis = 0; axis < axes.Count; axis++)
        {
            var stops = new List<float>();
            foreach (float value in samples[axis].OrderBy(sample => sample))
            {
                if (stops.Count == 0 || Math.Abs(stops[^1] - value) > 0.05f)
                    stops.Add(value);
            }

            axes[axis] = axes[axis] with { Stops = stops.ToArray() };
        }
    }

    private static float Fixed(byte[] bytes, int offset)
    {
        if (offset + 4 > bytes.Length)
            return 0;

        int raw = (bytes[offset] << 24) | (bytes[offset + 1] << 16) | (bytes[offset + 2] << 8) | bytes[offset + 3];
        return raw / 65536f;
    }

    private static void ReadFeatures(byte[] gsub, byte[] names, HashSet<string> tags, List<StylisticSetFeature> sets)
    {
        int featureList = U16(gsub, 6);
        if (featureList <= 0 || featureList + 2 > gsub.Length)
            return;

        int count = U16(gsub, featureList);
        for (int i = 0; i < count; i++)
        {
            int record = featureList + 2 + (i * 6);
            if (record + 6 > gsub.Length)
                break;

            string tag = Encoding.ASCII.GetString(gsub, record, 4).ToLowerInvariant();
            tags.Add(tag);
            if (tag.Length == 4
                && tag.StartsWith("ss", StringComparison.Ordinal)
                && int.TryParse(tag.AsSpan(2), out int set)
                && set is >= 1 and <= 20
                && sets.TrueForAll(existing => existing.Index != set))
            {
                int feature = featureList + U16(gsub, record + 4);
                string? named = FeatureName(gsub, feature, names);
                sets.Add(new StylisticSetFeature(set, string.IsNullOrWhiteSpace(named) ? $"Stylistic set {set}" : named));
            }
        }

        sets.Sort(static (left, right) => left.Index.CompareTo(right.Index));
    }

    private static string? FeatureName(byte[] gsub, int feature, byte[] names)
    {
        if (feature < 0 || feature + 2 > gsub.Length)
            return null;

        int paramsOffset = U16(gsub, feature);
        if (paramsOffset == 0)
            return null;

        int parms = feature + paramsOffset;
        if (parms + 4 > gsub.Length)
            return null;

        int nameId = U16(gsub, parms + 2);
        return nameId < 256 ? null : ReadName(names, nameId);
    }

    private static string? ReadName(byte[] table, int nameId)
    {
        if (table.Length < 6)
            return null;

        int count = U16(table, 2);
        int stringOffset = U16(table, 4);
        string? fallback = null;
        for (int i = 0; i < count; i++)
        {
            int record = 6 + (i * 12);
            if (record + 12 > table.Length)
                break;

            int platform = U16(table, record);
            int encoding = U16(table, record + 2);
            int language = U16(table, record + 4);
            int id = U16(table, record + 6);
            int length = U16(table, record + 8);
            int offset = U16(table, record + 10);
            if (id != nameId || platform != 3 || encoding != 1)
                continue;

            int start = stringOffset + offset;
            if (start < 0 || length <= 0 || start + length > table.Length)
                continue;

            string text = Encoding.BigEndianUnicode.GetString(table, start, length).Trim('\0', ' ');
            if (text.Length == 0)
                continue;

            if (language == 0x0409)
                return text;

            fallback ??= text;
        }

        return fallback;
    }

    private static byte[] CopyTable(IFace face, uint tag)
    {
        int hr = face.TryGetFontTable(tag, out nint data, out uint size, out nint context, out int exists);
        try
        {
            if (hr < 0 || exists == 0 || data == 0 || size == 0 || size > 8_000_000)
                return [];

            byte[] bytes = new byte[size];
            Marshal.Copy(data, bytes, 0, (int)size);
            return bytes;
        }
        finally
        {
            face.ReleaseFontTable(context);
        }
    }

    private static int U16(byte[] bytes, int offset) =>
        offset + 1 < bytes.Length ? (bytes[offset] << 8) | bytes[offset + 1] : 0;

    private static uint Tag(string four) =>
        four[0] | ((uint)four[1] << 8) | ((uint)four[2] << 16) | ((uint)four[3] << 24);

    private static void Release(object? com)
    {
        if (com is not null && Marshal.IsComObject(com))
            Marshal.ReleaseComObject(com);
    }

    private static class Native
    {
        [DllImport("DWrite.dll", ExactSpelling = true)]
        internal static extern int DWriteCreateFactory(int factoryType, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IFactory? factory);
    }

    [ComImport]
    [Guid("b859ee5a-d838-4b5b-a2e8-1adc7d93db48")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFactory
    {
        void GetSystemFontCollection(out ICollection? collection, int checkForUpdates);
    }

    [ComImport]
    [Guid("a84cee02-3eea-4eee-a827-87c1a02a0fcc")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ICollection
    {
        uint GetFontFamilyCount();

        void GetFontFamily(uint index, out IFamily? family);

        void FindFamilyName([MarshalAs(UnmanagedType.LPWStr)] string familyName, out uint index, out int exists);
    }

    [ComImport]
    [Guid("da20d8ef-812a-4c43-9802-62ec4abd7add")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFamily
    {
        void GetFontCollection();

        uint GetFontCount();

        void GetFont();

        void GetFamilyNames();

        void GetFirstMatchingFont(int weight, int stretch, int style, out IFont? font);
    }

    [ComImport]
    [Guid("acd16696-8c14-4f5d-877e-fe3fc1d32737")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFont
    {
        void GetFontFamily();

        int GetWeight();

        int GetStretch();

        int GetStyle();

        int IsSymbolFont();

        void GetFaceNames();

        void GetInformationalStrings();

        int GetSimulations();

        void GetMetrics();

        int HasCharacter(uint unicodeValue);

        void CreateFontFace(out IFace? face);
    }

    [ComImport]
    [Guid("5f49804d-7024-4d43-bfa9-d25984f53849")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFace
    {
        void GetType();

        void GetFiles();

        uint GetIndex();

        int GetSimulations();

        int IsSymbolFont();

        void GetMetrics();

        ushort GetGlyphCount();

        void GetDesignGlyphMetrics();

        void GetGlyphIndices();

        [PreserveSig]
        int TryGetFontTable(uint openTypeTableTag, out nint tableData, out uint tableSize, out nint tableContext, out int exists);

        void ReleaseFontTable(nint tableContext);
    }
}

public readonly record struct StylisticSetFeature(int Index, string Label);

public readonly record struct VariableFontAxis(string Tag, string Label, float Min, float Default, float Max, float[] Stops);
