using System.Runtime.InteropServices;
using ChurchPresenter.Controls.Rendering;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using WinRT;

namespace ChurchPresenter.Controls;

/// <summary>
/// A picture that moves, for the previews of a screen and the canvas of an editor. An <see cref="OutputRenderer"/> draws it on its own
/// thread and device, as it does for an output, so the UI thread only gives it plans. Use it one or two times on a page:
/// Windows is made for few swap chains, and cards use <see cref="PlanImage"/>. Ensures: nothing draws while it is hidden or not on a page.
/// </summary>
sealed partial class PlanPanel : Grid
{
    static readonly HashSet<OutputRenderer> _all = [];

    readonly SwapChainPanel _panel = new();
    OutputRenderer? _renderer;
    OutputPlan? _plan;

    public PlanPanel()
    {
        Children.Add(_panel);
        Loaded += (_, _) => { Watch(); Follow(); };
        Unloaded += (_, _) => { Watch(); Follow(); };
        _panel.SizeChanged += (_, _) => Fit();
        _panel.CompositionScaleChanged += (_, _) => { Fit(); PixelScaleChanged?.Invoke(); };
    }

    /// <summary>
    /// Requires: set before it loads. The round corners of the picture. Windows draws the picture under the whole page, and the page has
    /// a hole over it. The clip rounds the hole, but the page is a little clear, so the picture must have round corners too.
    /// </summary>
    public double Radius { get; set { field = value; RoundClip.SetRadius(this, value); } }

    /// <summary>Draws 60 pictures each second and not 30, while a person moves something in it.</summary>
    public bool IsQuick { get; set { field = value; if (_renderer is { } r) r.IsQuick = value; } }

    /// <summary>The pixels in one unit of the panel.</summary>
    public double PixelScale => _panel.CompositionScaleX > 0 ? _panel.CompositionScaleX : 1;
    /// <summary>PixelScale has another value now.</summary>
    public event Action? PixelScaleChanged;

    /// <summary>Shows this plan from now on. Null takes the picture away; the next plan then starts with no fade.</summary>
    public void Show(OutputPlan? plan)
    {
        _plan = plan;
        if (plan is null) _renderer?.Rest(); else _renderer?.Show(plan);
    }

    /// <summary>This panel and all that it is in, while it is on a page.</summary>
    readonly List<(UIElement Element, long Token)> _above = [];

    /// <summary>
    /// An editor that is hidden stays on its page, so Unloaded does not come. Only the Visibility of the element that was hidden changes,
    /// and that can be any element above this one.
    /// </summary>
    void Watch()
    {
        foreach (var (element, token) in _above) element.UnregisterPropertyChangedCallback(VisibilityProperty, token);
        _above.Clear();
        if (!IsLoaded) return;
        for (DependencyObject? at = this; at is not null; at = VisualTreeHelper.GetParent(at))
            if (at is UIElement element) _above.Add((element, element.RegisterPropertyChangedCallback(VisibilityProperty, (_, _) => Follow())));
    }

    /// <summary>
    /// Only a panel that a person can see has a renderer, with its thread, device and swap chain. The events can come in the other order
    /// when an element moves, so only its state now counts.
    /// </summary>
    void Follow()
    {
        bool isSeen = IsLoaded && _above.TrueForAll(a => a.Element.Visibility == Visibility.Visible);
        if (isSeen == _renderer is not null) return;
        if (_renderer is { } old)
        {
            _renderer = null;
            SetChain(0);
            old.Stop(() => { lock (_all) _all.Remove(old); });
            return;
        }
        OutputRenderer made = null!;
        var queue = DispatcherQueue;
        made = new(Win32Interop.GetWindowFromWindowId(XamlRoot.ContentIslandEnvironment.AppWindowId), Name, () => { }, chain =>
        {
            // The page can be gone before the chain arrives.
            if (!queue.TryEnqueue(() => { if (_renderer == made) SetChain(chain); Marshal.Release(chain); })) Marshal.Release(chain);
        }, Radius) { IsQuick = IsQuick };
        lock (_all) _all.Add(made);
        _renderer = made;
        Fit();
        if (_plan is { } plan) made.Show(plan);
    }

    void Fit()
    {
        double scale = _panel.CompositionScaleX;
        int w = (int)Math.Round(_panel.ActualWidth * scale), h = (int)Math.Round(_panel.ActualHeight * scale);
        if (w > 0 && h > 0) _renderer?.Resize(w, h, scale);
    }

    /// <summary>Stops all of them at the end of the app, or a thread could use the graphics card while the app goes away.</summary>
    public static void StopAll()
    {
        OutputRenderer[] all;
        lock (_all) { all = [.. _all]; _all.Clear(); }
        foreach (var r in all) r.Stop(() => { });
        foreach (var r in all) r.Join(1000);
    }

    void SetChain(IntPtr chain)
    {
        var id = new Guid("63AAD0B8-7C24-40FF-85A8-640D944CC325");
        Marshal.ThrowExceptionForHR(Marshal.QueryInterface(((IWinRTObject)_panel).NativeObject.ThisPtr, in id, out var native));
        // A chain whose device is lost by now gives an error. The renderer then makes a new one.
        try { Marshal.GetDelegateForFunctionPointer<SetSwapChain>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(native), 3 * IntPtr.Size))(native, chain); }
        finally { Marshal.Release(native); }
    }

    /// <summary>The only method of ISwapChainPanelNative, after the three of IUnknown.</summary>
    delegate int SetSwapChain(IntPtr panel, IntPtr chain);
}
