using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace ChurchPresenter.Controls;

/// <summary>What a key does now. KeepsTyping: a text box gets the key.</summary>
sealed record KeyAction(string Key, Action Run, bool KeepsTyping = false)
{
    public static KeyAction For(string id, Action run) => new(Shortcuts.KeyOf(id), run, Shortcuts.Find(id)!.KeepsTyping);
}

/// <summary>
/// Keeps the keyboard accelerators of a page or the window as <see cref="Shortcuts"/> says. The keys work while the element is
/// in the window, whatever has the focus.
/// </summary>
sealed class CommandKeys(UIElement host, Func<KeyAction[]> actions)
{
    readonly List<KeyboardAccelerator> _made = [];
    List<KeyAction> _now = [];

    /// <summary>True while a dialog waits for a new key, so that the key does not also run what it starts now.</summary>
    public static bool IsPaused { get; set; }

    public void Attach()
    {
        Detach();
        Shortcuts.Changed += Fill;
        host.PreviewKeyDown += OnPreviewKeyDown;
        Fill();
    }

    public void Detach()
    {
        Shortcuts.Changed -= Fill;
        host.PreviewKeyDown -= OnPreviewKeyDown;
    }

    /// <summary>True while the key repeats because it stays down. A cue, a clear or the next slide must come once for one press.</summary>
    static bool _isHeld;

    /// <summary>A list takes PageUp and PageDown, and a text box takes Ctrl+Tab, before an accelerator gets them. So these run here first.</summary>
    void OnPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        _isHeld = e.KeyStatus.WasKeyDown;
        if (e.Key is not (VirtualKey.PageUp or VirtualKey.PageDown or VirtualKey.Tab)) return;
        var chord = new KeyChord(e.Key, Ui.HeldModifiers());
        if (Run(chord.ToString(), chord)) e.Handled = true;
    }

    public void Fill()
    {
        var was = _now.Select(a => a.Key).ToList();
        _now = actions().Where(a => a.Key.Length > 0).DistinctBy(a => a.Key).ToList();
        if (was.SequenceEqual(_now.Select(a => a.Key))) return;
        foreach (var k in _made) host.KeyboardAccelerators.Remove(k);
        _made.Clear();
        foreach (var key in _now.Select(a => a.Key))
        {
            if (KeyChord.Parse(key) is not { } chord) continue;
            var accelerator = new KeyboardAccelerator { Key = chord.Key, Modifiers = chord.Modifiers };
            accelerator.Invoked += (_, e) => e.Handled = Run(key, chord);
            host.KeyboardAccelerators.Add(accelerator);
            _made.Add(accelerator);
        }
    }

    bool Run(string key, KeyChord chord)
    {
        if (IsPaused || _now.Find(a => a.Key == key) is not { } action) return false;
        var focus = FocusManager.GetFocusedElement(host.XamlRoot);
        if (action.KeepsTyping && focus is TextBox) return false;
        // PageUp and PageDown alone also move in a text box, a list of choices and a slider.
        bool isAlone = !chord.HasCommandModifier && !chord.IsFunctionKey;
        if (isAlone && focus is TextBox or PasswordBox or RichEditBox or ComboBox or Slider or AutoSuggestBox or NumberBox) return false;
        if (!_isHeld) action.Run();
        return true;
    }
}
