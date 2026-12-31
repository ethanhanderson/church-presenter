using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.System;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// The text box for a name, a title or a note of something. Requires: the owner calls Commit before it shows something else.
/// Ensures: what the user typed is written for the thing that it was typed for: at Enter, before the focus goes, and at Commit. Escape brings the
/// text from before back. An undo or an agent that changes the text does not take away what the user types now.
/// </summary>
sealed class TypedText
{
    readonly TextBox _box;
    readonly Action<string> _write;
    string _shown = "";

    public TypedText(TextBox box, Action<string> write)
    {
        (_box, _write) = (box, write);
        // LostFocus comes too late: a click can have changed what the page shows by then.
        box.LosingFocus += (_, _) => Commit();
        box.Unloaded += (_, _) => Commit();
        box.KeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Enter && !box.AcceptsReturn) Commit();
            else if (e.Key == VirtualKey.Escape && IsTyped) { e.Handled = true; Reset(_shown); }
        };
    }

    /// <summary>The box of a name. A name that is empty, or that something else has, does not count, and the box says the old one again.</summary>
    /// <param name="now">The name now; null when nothing shows.</param>
    public static TypedText Name(TextBox box, Func<string?> now, Func<string, bool> taken, Action<string> rename)
    {
        TypedText made = null!;
        return made = new(box, text =>
        {
            if (now() is not { } from) return;
            var to = text.Trim();
            if (to.Length > 0 && to != from)
            {
                if (taken(to)) LiveState.Current.Announce($"The name {to} is in use"); else rename(to);
            }
            made.Reset(now() ?? "");
        });
    }

    // A TextBox has "\r" for a line break.
    string Text => _box.Text.Replace("\r\n", "\n").Replace('\r', '\n');
    bool IsTyped => Text != _shown;

    /// <summary>Shows a text, but not over one that the user types now.</summary>
    public void Show(string text) { if (text != Text && !(IsTyped && _box.FocusState != FocusState.Unfocused)) Reset(text); else if (text == Text) _shown = text; }

    public void Reset(string text)
    {
        _box.Text = text;
        _shown = Text;
    }

    /// <summary>Writes what the user typed. Nothing happens when that is nothing new.</summary>
    public void Commit()
    {
        if (!IsTyped) return;
        _write(_shown = Text);
    }
}
