using System.Text.Json;
using ChurchPresenter.Services.Show.Take;
using static ChurchPresenter.Services.Automation.Macros.MacroJson;

namespace ChurchPresenter.Services.Automation.Macros;

/// <summary>Reads and writes <see cref="PresentationRef"/> and <see cref="SlideRef"/> (discriminator <c>kind</c>). An unknown kind throws <see cref="JsonException"/>.</summary>
internal static class MacroReferenceJson
{
    private static readonly Dictionary<string, KindCodec<PresentationRef>> Presentations = KindCodecs.Table(
        P<PresentationRef.ByPath>("byPath", e => new(RequiredString(e, "contentRelativePath")), (w, r) => w.WriteString("contentRelativePath", r.ContentRelativePath)),
        P<PresentationRef.Live>("live", e => new(OptString(e, "layerId")), (w, r) => WriteOpt(w, "layerId", r.LayerId)));

    private static readonly Dictionary<string, KindCodec<SlideRef>> Slides = KindCodecs.Table(
        S<SlideRef.ById>("byId", e => new(RequiredString(e, "slideId"), OptString(e, "instanceKey")), (w, r) => { w.WriteString("slideId", r.SlideId); WriteOpt(w, "instanceKey", r.InstanceKey); }),
        S<SlideRef.ByPosition>("byPosition", e => new(RequiredInt(e, "position")), (w, r) => w.WriteNumber("position", r.Position)),
        S<SlideRef.ByGroup>("byGroup", e => new(RequiredString(e, "groupLabel"), IntOr(e, "occurrence", 1)), (w, r) => { w.WriteString("groupLabel", r.GroupLabel); w.WriteNumber("occurrence", r.Occurrence); }),
        S<SlideRef.Relative>("relative", e => new(RequiredEnum<SlideStep>(e, "step")), (w, r) => WriteEnum(w, "step", r.Step)));

    private static KeyValuePair<string, KindCodec<PresentationRef>> P<T>(string kind, Func<JsonElement, T> read, Action<Utf8JsonWriter, T> write)
        where T : PresentationRef =>
        KindCodecs.Of<PresentationRef, T>(kind, read, write);

    private static KeyValuePair<string, KindCodec<SlideRef>> S<T>(string kind, Func<JsonElement, T> read, Action<Utf8JsonWriter, T> write)
        where T : SlideRef =>
        KindCodecs.Of<SlideRef, T>(kind, read, write);

    /// <summary>Reads a presentation reference.</summary>
    public static PresentationRef ReadPresentation(JsonElement element)
    {
        var kind = KindCodecs.ReadKind(element, "A presentation reference");
        return Presentations.TryGetValue(kind, out var codec) ? codec.Read(element) : throw Fail($"Unknown presentation reference kind '{kind}'.");
    }

    /// <summary>Writes a presentation reference as an object.</summary>
    public static void WritePresentation(Utf8JsonWriter writer, PresentationRef reference)
    {
        var kind = reference switch
        {
            PresentationRef.ByPath => "byPath",
            PresentationRef.Live => "live",
            _ => throw Fail($"The presentation reference '{reference.GetType().Name}' has no JSON writer."),
        };
        writer.WriteStartObject();
        writer.WriteString("kind", kind);
        Presentations[kind].Write(writer, reference);
        writer.WriteEndObject();
    }

    /// <summary>Reads a slide reference.</summary>
    public static SlideRef ReadSlide(JsonElement element)
    {
        var kind = KindCodecs.ReadKind(element, "A slide reference");
        return Slides.TryGetValue(kind, out var codec) ? codec.Read(element) : throw Fail($"Unknown slide reference kind '{kind}'.");
    }

    /// <summary>Writes a slide reference as an object.</summary>
    public static void WriteSlide(Utf8JsonWriter writer, SlideRef reference)
    {
        var kind = reference switch
        {
            SlideRef.ById => "byId",
            SlideRef.ByPosition => "byPosition",
            SlideRef.ByGroup => "byGroup",
            SlideRef.Relative => "relative",
            _ => throw Fail($"The slide reference '{reference.GetType().Name}' has no JSON writer."),
        };
        writer.WriteStartObject();
        writer.WriteString("kind", kind);
        Slides[kind].Write(writer, reference);
        writer.WriteEndObject();
    }
}
