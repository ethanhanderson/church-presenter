using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace ChurchPresenter.Controls;

/// <summary>Asks for a new key by a press of it. It says who has the key now before anything changes.</summary>
static class KeyDialog
{
    /// <summary>Changes the key of a command, a macro or a slide group. Returns when the dialog closes.</summary>
    public static async Task ShowAsync(XamlRoot root, object source)
    {
        bool isGroup = source is SlideGroup;
        string name = source switch { AppCommand c => c.Name, IContent i => i.Name, _ => "" }, now = Shortcuts.KeyOf(source), next = now;
        var box = new TextBox { Header = isGroup ? "Letter or digit" : "Key", Text = now, PlaceholderText = isGroup ? "The song gives it a key" : "No key", IsReadOnly = true, IsSpellCheckEnabled = false };
        AutomationProperties.SetAutomationId(box, "NewKey");
        var note = new InfoBar { IsClosable = false };
        AutomationProperties.SetAutomationId(note, "KeyNote");
        var dialog = new ContentDialog
        {
            XamlRoot = root, Title = $"Key for {name}", PrimaryButtonText = "Save", SecondaryButtonText = "Remove key", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary,
            IsPrimaryButtonEnabled = false, IsSecondaryButtonEnabled = now.Length > 0, Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"], RequestedTheme = App.Theme,
            Content = new StackPanel
            {
                Spacing = 12, MinWidth = 360,
                Children =
                {
                    new TextBlock { Text = isGroup ? "Press the letter or digit that goes to this group in the live item." : "Press the new key. Use Ctrl or Alt with a letter, or a function key.", TextWrapping = TextWrapping.Wrap },
                    box, note,
                },
            },
        };

        void Show(string? problem, InfoBarSeverity severity, string message)
        {
            (note.Title, note.Severity, note.Message, note.IsOpen) = (problem ?? "", severity, message, problem is not null);
        }

        void Take(string key)
        {
            (next, box.Text) = (key, key);
            var chord = KeyChord.Parse(key);
            var others = Shortcuts.Users(key, source).ToList();
            var refusal = isGroup ? (Shortcuts.SlideKey(key) is not null ? null : "A group key is one letter or digit.") : chord?.Refusal;
            bool bad = refusal is not null || others.Any(o => o.IsFixed);
            dialog.IsPrimaryButtonEnabled = !bad && key != now;
            dialog.PrimaryButtonText = !bad && others.Count > 0 ? "Replace" : "Save";
            if (refusal is not null) Show("Use another key", InfoBarSeverity.Error, refusal);
            else if (others.Find(o => o.IsFixed) is { } keeps) Show("Use another key", InfoBarSeverity.Error, $"{key} is always “{keeps.Name}”.");
            else if (others.Count > 0) Show($"{key} is in use", InfoBarSeverity.Warning, $"“{string.Join("” and “", others.Select(o => o.Name))}” loses this key if you replace it.");
            else if (source is SlideGroup g && AppLibrary.SlidesWithKey([(g, key[0])])[g.Id].ToList() is { Count: > 0 } songs) Show("A slide has this hot key too", InfoBarSeverity.Warning, $"In {Shortcuts.Some(songs)}, {key} goes to that slide and not to {name}.");
            else Show(null, InfoBarSeverity.Informational, "");
        }

        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is VirtualKey.Control or VirtualKey.Shift or VirtualKey.Menu or VirtualKey.LeftControl or VirtualKey.RightControl or VirtualKey.LeftShift or VirtualKey.RightShift
                or VirtualKey.LeftMenu or VirtualKey.RightMenu or VirtualKey.LeftWindows or VirtualKey.RightWindows || Ui.KeyHeld(VirtualKey.LeftWindows) || Ui.KeyHeld(VirtualKey.RightWindows)) return;
            var modifiers = Ui.HeldModifiers();
            // These move in the dialog and close it.
            if (e.Key is VirtualKey.Tab or VirtualKey.Enter or VirtualKey.Escape && (modifiers & ~VirtualKeyModifiers.Shift) == 0) return;
            e.Handled = true;
            var key = isGroup && e.Key is >= VirtualKey.NumberPad0 and <= VirtualKey.NumberPad9 ? VirtualKey.Number0 + (e.Key - VirtualKey.NumberPad0) : e.Key;
            var chord = new KeyChord(key, modifiers);
            if (chord.HasName) Take(isGroup && modifiers == VirtualKeyModifiers.Shift ? new KeyChord(key).ToString() : chord.ToString());
            else Show("Use another key", InfoBarSeverity.Error, "ChurchPresenter does not know this key.");
        };
        dialog.Opened += (_, _) => box.Focus(FocusState.Programmatic);
        if (CommandKeys.IsPaused) return; // A double click asks once; WinUI allows one open dialog in a window.
        CommandKeys.IsPaused = true;
        try
        {
            var answer = await dialog.AskAsync();
            if (answer == ContentDialogResult.Primary) Shortcuts.Assign(source, next);
            else if (answer == ContentDialogResult.Secondary) Shortcuts.Assign(source, "");
        }
        finally { CommandKeys.IsPaused = false; }
    }
}
