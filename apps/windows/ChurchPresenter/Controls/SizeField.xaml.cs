using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls;

/// <summary>Picks a <see cref="SlideSize"/>. Ensures: Picked comes only for a choice of the user that is another size.</summary>
public sealed partial class SizeField : UserControl
{
    bool _filling;

    public SizeField()
    {
        InitializeComponent();
        foreach (var (name, _) in SlideSize.Known) Shapes.Items.Add(name);
        Shapes.Items.Add("Custom");
        (Wide.Minimum, Wide.Maximum, High.Minimum, High.Maximum) = (SlideSize.Least, SlideSize.Most, SlideSize.Least, SlideSize.Most);
        Show(SlideSize.Normal);
    }

    internal event Action<SlideSize>? Picked;
    internal SlideSize Value { get; private set; }

    /// <summary>Shows a size. One with a name shows as that name, but not while the user types a width and a height.</summary>
    internal void Show(SlideSize size)
    {
        if (size == Value) return;
        _filling = true;
        Value = size;
        int known = Array.FindIndex(SlideSize.Known, k => k.Size == size);
        Shapes.SelectedIndex = known >= 0 ? known : SlideSize.Known.Length;
        (Wide.Value, High.Value) = (size.W, size.H);
        Own.Visibility = Ui.Vis(known < 0);
        _filling = false;
    }

    void OnShape(object sender, SelectionChangedEventArgs e)
    {
        if (_filling || Shapes.SelectedIndex < 0) return;
        bool own = Shapes.SelectedIndex >= SlideSize.Known.Length;
        Own.Visibility = Ui.Vis(own);
        if (own) { DispatcherQueue.TryEnqueue(() => Wide.Focus(FocusState.Programmatic)); return; }
        Take(SlideSize.Known[Shapes.SelectedIndex].Size);
        _filling = true;
        (Wide.Value, High.Value) = (Value.W, Value.H);
        _filling = false;
    }

    void OnSide(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (_filling) return;
        // An empty box goes back to what it had.
        if (double.IsNaN(sender.Value)) { _filling = true; sender.Value = sender == Wide ? Value.W : Value.H; _filling = false; return; }
        Take(SlideSize.Of(Wide.Value, High.Value));
    }

    void Take(SlideSize size)
    {
        if (size == Value) return;
        Value = size;
        Picked?.Invoke(size);
    }
}
