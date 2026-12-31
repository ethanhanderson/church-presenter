using System.Text.Json.Nodes;
using ChurchPresenter.Data;

namespace ChurchPresenter.Commands;

/// <summary>What the page on a phone shows, and the short commands for its buttons. They also suit a controller that can only call an address. UI thread.</summary>
static class RemoteShow
{
    static LiveState Live => LiveState.Current;
    static string _last = "";
    static long _number, _looked;

    static JsonArray List<T>(IEnumerable<T> items, Func<T, JsonObject> item) => new(items.Select(i => (JsonNode?)item(i)).ToArray());

    /// <summary>The name of the show as it is now; another one after each change. All phones that wait share one look, a few times in a second.</summary>
    public static string Change(RemoteRole may)
    {
        if (_number == 0 || Environment.TickCount64 - _looked >= 150) return Look(may)["change"]!.ToString();
        return $"{_number}{may}";
    }

    /// <summary>The show as it is now.</summary>
    public static JsonObject Look(RemoteRole may)
    {
        static JsonObject Of(Slide s, int at) => new() { ["at"] = at, ["item"] = s.Item.Title, ["number"] = at >= 0 ? Live.NumberOf(at) : s.Number, ["of"] = at >= 0 ? Live.Slides.Count(x => x.Item == s.Item) : s.Item.Slides.Count, ["group"] = s.Group, ["words"] = s.Text, ["onScreens"] = Live.IsOnAir(s.Item), ["build"] = Live.BuildsAt(at)?.Step, ["builds"] = Live.BuildsAt(at)?.Steps };
        var now = new JsonObject
        {
            ["service"] = Live.ServiceName,
            ["list"] = Shape(),
            ["slide"] = Live.TakenSlide is { } taken ? Of(taken, Live.TakenIndex) : null,
            ["next"] = Live.SlideBeside(1) is { } next ? Of(Live.Slides[next], next) : null,
            ["hasNext"] = Live.CanGo(1),
            ["hasBack"] = Live.CanGo(-1),
            ["layers"] = List(Live.Layers.Where(l => l.IsOn), l => new() { ["key"] = l.Key, ["name"] = l.Name, ["shows"] = l.TakesSlides ? "" : l.Content, ["locked"] = l.IsLocked }),
            ["macros"] = List(Live.Macros, m => new() { ["id"] = m.Id.ToString(), ["name"] = m.Name, ["runs"] = m.IsRunning }),
            ["audience"] = Live.IsGroupOn(ScreenGroup.Audience),
            ["stageMessage"] = Live.StageMessage,
        };
        var text = now.ToJsonString();
        if (text != _last) (_last, _number) = (text, _number + 1);
        _looked = Environment.TickCount64;
        now["may"] = may.ToString();
        now["change"] = $"{_number}{may}";
        return now;
    }

    /// <summary>Another text when the list of slides is another one.</summary>
    static string Shape()
    {
        var hash = new HashCode();
        foreach (var s in Live.Slides) { hash.Add(s.Id); hash.Add(s.Text); hash.Add(s.Group); hash.Add(s.IsEnabled); hash.Add(s.Item.Title); hash.Add(s.Item.Section); }
        return hash.ToHashCode().ToString("x8", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>The open service with its slides, in the order that the show plays them.</summary>
    public static JsonObject Service()
    {
        var items = new JsonArray();
        ServiceItem? last = null;
        JsonArray slides = [];
        for (int at = 0; at < Live.Slides.Count; at++)
        {
            var s = Live.Slides[at];
            if (s.Item != last)
            {
                last = s.Item;
                items.Add((JsonNode)new JsonObject { ["title"] = s.Item.Title, ["kind"] = s.Item.Kind.ToString(), ["section"] = s.Item.Section, ["slides"] = slides = [] });
            }
            slides.Add((JsonNode)new JsonObject { ["at"] = at, ["id"] = s.Id.ToString(), ["number"] = Live.NumberOf(at), ["group"] = s.Group, ["color"] = $"#{s.GroupColor.R:X2}{s.GroupColor.G:X2}{s.GroupColor.B:X2}", ["words"] = s.Text, ["skipped"] = !s.IsEnabled });
        }
        return new() { ["service"] = Live.ServiceName, ["list"] = Shape(), ["items"] = items };
    }

    public static readonly string[] Commands = ["next", "back", "take", "macro", "clear"];

    /// <summary>
    /// next and back; take/12 with the place of a slide, and ?id= so that a list that is no longer right takes nothing; macro/Walk-in with a name or an id;
    /// clear for all, or clear/media for one layer. Returns the show after it.
    /// </summary>
    public static JsonObject Run(string command, string[] args, string? id, Caller by)
    {
        var name = string.Join('/', args);
        switch (command)
        {
            case "next" or "back":
                if (!Live.CanGo(command == "next" ? 1 : -1)) throw new CommandException("conflict", command == "next" ? "There is no next slide." : "There is no slide before this one.");
                Live.RunCommand(command == "next" ? "SlideNext" : "SlidePrevious");
                break;
            case "take":
                if (!int.TryParse(name, out var at)) throw CommandException.Usage("Give the place of the slide, as service has it: take/12.");
                if (Live.SlideAt(at) is not { } slide || id is not null && slide.Id.ToString() != id) throw new CommandException("conflict", "The service changed. Read it again.");
                Live.TakeSlide(at);
                break;
            case "macro":
                var macro = Live.Macros.FirstOrDefault(m => m.Id.ToString() == name) ?? Live.Macros.FirstOrDefault(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? throw CommandException.NotFound($"No macro has the name \"{name}\".");
                Live.RunMacro(macro, by.Name);
                break;
            case "clear" when name.Length == 0: Live.ClearAll(); break;
            case "clear":
                var layer = Live.Layers.FirstOrDefault(l => l.Key.Equals(name, StringComparison.OrdinalIgnoreCase) || l.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? throw CommandException.NotFound($"No layer has the name \"{name}\". They are {string.Join(", ", Live.Layers.Select(l => l.Key))}.");
                Live.Clear(layer.Key);
                break;
        }
        return Look(by.CanEdit ? RemoteRole.Edit : RemoteRole.Show);
    }
}
