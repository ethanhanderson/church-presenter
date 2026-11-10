using ChurchPresenter.Controls.Editor;
using ChurchPresenter.Models.Documents;
using ChurchPresenter.Services.Editor;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ChurchPresenter.ViewModels;

public sealed partial class EditorInspectorEffectRowViewModel : ObservableObject
{
    private readonly EditorWorkspaceViewModel _workspace;

    public EditorInspectorEffectRowViewModel(EditorWorkspaceViewModel workspace, int index)
    {
        _workspace = workspace;
        _index = index;
        BoundId = workspace.GetEffectAt(index)?.Id ?? string.Empty;
    }

    internal string BoundId { get; private set; }

    private int _index;

    public int Index
    {
        get => _index;
        internal set
        {
            if (_index == value)
                return;
            _index = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(FieldAutomationId));
        }
    }

    private bool _isSelected;

    public bool IsSelected
    {
        get => _isSelected;
        private set => SetProperty(ref _isSelected, value);
    }

    public string FieldAutomationId => $"InspectorEffect{Index}";

    public string Kind => LayerEffectStack.KindOf(Effect ?? new DropShadowEffectModel());

    public string DisplayName => LayerEffectStack.DisplayName(Kind);

    public string IconKindName => Kind switch
    {
        LayerEffectStack.InnerShadow => nameof(NucleoUiOutlineKind.SquareDotted),
        LayerEffectStack.DropShadow => nameof(NucleoUiOutlineKind.Border),
        LayerEffectStack.LayerBlur or LayerEffectStack.BackgroundBlur => nameof(NucleoUiOutlineKind.Material2),
        LayerEffectStack.Noise => nameof(NucleoUiOutlineKind.ChartPie),
        LayerEffectStack.Texture => nameof(NucleoUiOutlineKind.Gradient),
        LayerEffectStack.Glass => nameof(NucleoUiOutlineKind.Droplet),
        _ => nameof(NucleoUiOutlineKind.Border),
    };

    public string VisibilityGlyph => IsPaintEnabled ? "\uE890" : "\uED1A";

    public IReadOnlyList<string> KindOptions => _workspace.GetEffectKindOptions(Index);

    public string SelectedKindName
    {
        get => DisplayName;
        set
        {
            if (string.IsNullOrWhiteSpace(value) || string.Equals(value, DisplayName, StringComparison.Ordinal))
                return;

            string? kind = LayerEffectStack.Kinds.FirstOrDefault(candidate =>
                string.Equals(LayerEffectStack.DisplayName(candidate), value, StringComparison.Ordinal));
            if (kind == null)
                return;

            _workspace.SetEffectKindAt(Index, kind);
        }
    }

    public bool IsShadow => Effect is ILayerShadowEffect;

    public bool IsBlur => Effect is BlurEffectModel;

    public bool IsUniformBlur => Effect is BlurEffectModel blur
        && !string.Equals(blur.BlurType, "progressive", StringComparison.OrdinalIgnoreCase);

    public bool IsProgressiveBlur => Effect is BlurEffectModel blur
        && string.Equals(blur.BlurType, "progressive", StringComparison.OrdinalIgnoreCase);

    public bool IsNoise => Effect is NoiseEffectModel;

    public bool IsMonoNoise => Effect is NoiseEffectModel noise
        && !string.Equals(noise.NoiseType, "duo", StringComparison.OrdinalIgnoreCase)
        && !string.Equals(noise.NoiseType, "multi", StringComparison.OrdinalIgnoreCase);

    public bool IsDuoNoise => Effect is NoiseEffectModel noise
        && string.Equals(noise.NoiseType, "duo", StringComparison.OrdinalIgnoreCase);

    public bool IsMultiNoise => Effect is NoiseEffectModel noise
        && string.Equals(noise.NoiseType, "multi", StringComparison.OrdinalIgnoreCase);

    public bool IsTexture => Effect is TextureEffectModel;

    public bool IsGlass => Effect is GlassEffectModel;

    public bool ShowsColor => IsShadow || (IsNoise && !IsMultiNoise);

    public bool ShowsSecondaryColor => IsDuoNoise;

    public string ColorText
    {
        get => Effect switch
        {
            ILayerShadowEffect shadow => shadow.Color,
            NoiseEffectModel noise => noise.Color,
            _ => "#000000",
        };
        set => _workspace.UpdateEffect(Index, effect =>
        {
            switch (effect)
            {
                case ILayerShadowEffect shadow:
                    shadow.Color = value;
                    break;
                case NoiseEffectModel noise:
                    noise.Color = value;
                    break;
            }
        });
    }

    public double PaintOpacity
    {
        get => Effect switch
        {
            ILayerShadowEffect shadow => shadow.Opacity,
            NoiseEffectModel noise => noise.Opacity,
            _ => 0.25,
        };
        set => _workspace.UpdateEffect(Index, effect =>
        {
            double opacity = EditorNumericPrecision.RoundOpacityUnit(value);
            switch (effect)
            {
                case ILayerShadowEffect shadow:
                    shadow.Opacity = opacity;
                    break;
                case NoiseEffectModel noise:
                    noise.Opacity = opacity;
                    break;
            }
        });
    }

    public string SecondaryColor
    {
        get => Effect is NoiseEffectModel noise ? noise.SecondaryColor : "#FFFFFF";
        set => _workspace.UpdateEffect(Index, effect =>
        {
            if (effect is NoiseEffectModel noise)
                noise.SecondaryColor = value;
        });
    }

    public double SecondaryOpacity
    {
        get => Effect is NoiseEffectModel noise ? noise.SecondaryOpacity : 0.25;
        set => _workspace.UpdateEffect(Index, effect =>
        {
            if (effect is NoiseEffectModel noise)
                noise.SecondaryOpacity = EditorNumericPrecision.RoundOpacityUnit(value);
        });
    }

    public bool IsPaintEnabled
    {
        get => Effect?.Enabled ?? true;
        set => _workspace.UpdateEffect(Index, effect => effect.Enabled = value);
    }

    public double OffsetX
    {
        get => Effect is ILayerShadowEffect shadow ? shadow.OffsetX : 0;
        set => _workspace.UpdateEffect(Index, effect =>
        {
            if (effect is ILayerShadowEffect shadow)
                shadow.OffsetX = EditorNumericPrecision.RoundInspectorDecimal(value);
        });
    }

    public double OffsetY
    {
        get => Effect is ILayerShadowEffect shadow ? shadow.OffsetY : 4;
        set => _workspace.UpdateEffect(Index, effect =>
        {
            if (effect is ILayerShadowEffect shadow)
                shadow.OffsetY = EditorNumericPrecision.RoundInspectorDecimal(value);
        });
    }

    public double Blur
    {
        get => Effect is ILayerShadowEffect shadow ? shadow.Blur : 4;
        set => _workspace.UpdateEffect(Index, effect =>
        {
            if (effect is ILayerShadowEffect shadow)
                shadow.Blur = Math.Max(0, EditorNumericPrecision.RoundInspectorDecimal(value));
        });
    }

    public double Spread
    {
        get => Effect is ILayerShadowEffect shadow ? shadow.Spread : 0;
        set => _workspace.UpdateEffect(Index, effect =>
        {
            if (effect is ILayerShadowEffect shadow)
                shadow.Spread = EditorNumericPrecision.RoundInspectorDecimal(value);
        });
    }

    public double Radius
    {
        get => Effect switch
        {
            BlurEffectModel blur => blur.Radius,
            TextureEffectModel texture => texture.Radius,
            _ => 4,
        };
        set => _workspace.UpdateEffect(Index, effect =>
        {
            double radius = Math.Max(0, EditorNumericPrecision.RoundInspectorDecimal(value));
            switch (effect)
            {
                case BlurEffectModel blur:
                    blur.Radius = radius;
                    break;
                case TextureEffectModel texture:
                    texture.Radius = radius;
                    break;
            }
        });
    }

    public double StartRadius
    {
        get => Effect is BlurEffectModel blur ? blur.StartRadius : 0;
        set => _workspace.UpdateEffect(Index, effect =>
        {
            if (effect is BlurEffectModel blur)
                blur.StartRadius = Math.Max(0, EditorNumericPrecision.RoundInspectorDecimal(value));
        });
    }

    public bool UniformBlurSelected
    {
        get => IsUniformBlur;
        set
        {
            if (!value || IsUniformBlur)
                return;

            _workspace.UpdateEffect(Index, effect =>
            {
                if (effect is BlurEffectModel blur)
                    blur.BlurType = "uniform";
            }, refreshRow: true);
        }
    }

    public bool ProgressiveBlurSelected
    {
        get => IsProgressiveBlur;
        set
        {
            if (!value || IsProgressiveBlur)
                return;

            _workspace.UpdateEffect(Index, effect =>
            {
                if (effect is BlurEffectModel blur)
                    blur.BlurType = "progressive";
            }, refreshRow: true);
        }
    }

    public bool MonoNoiseSelected
    {
        get => IsNoise && !IsDuoNoise && !IsMultiNoise;
        set
        {
            if (!value || MonoNoiseSelected)
                return;

            _workspace.SetEffectNoiseTypeAt(Index, "mono");
        }
    }

    public bool DuoNoiseSelected
    {
        get => IsDuoNoise;
        set
        {
            if (!value || IsDuoNoise)
                return;

            _workspace.SetEffectNoiseTypeAt(Index, "duo");
        }
    }

    public bool MultiNoiseSelected
    {
        get => IsMultiNoise;
        set
        {
            if (!value || IsMultiNoise)
                return;

            _workspace.SetEffectNoiseTypeAt(Index, "multi");
        }
    }

    public double SizeX
    {
        get => Effect switch
        {
            NoiseEffectModel noise => noise.SizeX,
            TextureEffectModel texture => texture.SizeX,
            _ => 0.5,
        };
        set => _workspace.UpdateEffect(Index, effect =>
        {
            double size = Math.Max(0.05, EditorNumericPrecision.RoundInspectorDecimal(value));
            switch (effect)
            {
                case NoiseEffectModel noise:
                    noise.SizeX = size;
                    break;
                case TextureEffectModel texture:
                    texture.SizeX = size;
                    break;
            }
        });
    }

    public double SizeY
    {
        get => Effect switch
        {
            NoiseEffectModel noise => noise.SizeY,
            TextureEffectModel texture => texture.SizeY,
            _ => 0.5,
        };
        set => _workspace.UpdateEffect(Index, effect =>
        {
            double size = Math.Max(0.05, EditorNumericPrecision.RoundInspectorDecimal(value));
            switch (effect)
            {
                case NoiseEffectModel noise:
                    noise.SizeY = size;
                    break;
                case TextureEffectModel texture:
                    texture.SizeY = size;
                    break;
            }
        });
    }

    public double Density
    {
        get => Effect is NoiseEffectModel noise ? noise.Density : 1;
        set => _workspace.UpdateEffect(Index, effect =>
        {
            if (effect is NoiseEffectModel noise)
                noise.Density = Math.Clamp(EditorNumericPrecision.RoundOpacityUnit(value), 0, 1);
        });
    }

    public bool ClipToShape
    {
        get => Effect is TextureEffectModel texture && texture.ClipToShape;
        set => _workspace.UpdateEffect(Index, effect =>
        {
            if (effect is TextureEffectModel texture)
                texture.ClipToShape = value;
        });
    }

    public double LightAngle
    {
        get => Effect is GlassEffectModel glass ? glass.LightAngle : -45;
        set => _workspace.UpdateEffect(Index, effect =>
        {
            if (effect is GlassEffectModel glass)
                glass.LightAngle = EditorNumericPrecision.RoundInspectorDecimal(value);
        });
    }

    public double LightIntensity
    {
        get => Effect is GlassEffectModel glass ? glass.LightIntensity : 0.8;
        set => _workspace.UpdateEffect(Index, effect =>
        {
            if (effect is GlassEffectModel glass)
                glass.LightIntensity = Math.Clamp(EditorNumericPrecision.RoundOpacityUnit(value), 0, 1);
        });
    }

    public double Refraction
    {
        get => Effect is GlassEffectModel glass ? glass.Refraction : 80;
        set => SetGlass(glass => glass.Refraction = ClampUnit(value));
    }

    public double Depth
    {
        get => Effect is GlassEffectModel glass ? glass.Depth : 20;
        set => SetGlass(glass => glass.Depth = ClampUnit(value));
    }

    public double Dispersion
    {
        get => Effect is GlassEffectModel glass ? glass.Dispersion : 50;
        set => SetGlass(glass => glass.Dispersion = ClampUnit(value));
    }

    public double Frost
    {
        get => Effect is GlassEffectModel glass ? glass.Frost : 0;
        set => SetGlass(glass => glass.Frost = ClampUnit(value));
    }

    public double Splay
    {
        get => Effect is GlassEffectModel glass ? glass.Splay : 0;
        set => SetGlass(glass => glass.Splay = ClampUnit(value));
    }

    [RelayCommand]
    private void Remove() => _workspace.RemoveEffectAt(Index);

    [RelayCommand]
    private void ToggleVisible() => IsPaintEnabled = !IsPaintEnabled;

    internal void Select() => _workspace.SelectEffectRow(Index);

    internal void NotifySelection() => IsSelected = _workspace.SelectedEffectRowIndex == Index;

    internal void BindIndex(int index)
    {
        Index = index;
        BoundId = Effect?.Id ?? BoundId;
        NotifyAll();
        NotifySelection();
    }

    internal void NotifyAll()
    {
        OnPropertyChanged(nameof(Kind));
        OnPropertyChanged(nameof(DisplayName));
        OnPropertyChanged(nameof(IconKindName));
        OnPropertyChanged(nameof(VisibilityGlyph));
        OnPropertyChanged(nameof(KindOptions));
        OnPropertyChanged(nameof(SelectedKindName));
        OnPropertyChanged(nameof(IsShadow));
        OnPropertyChanged(nameof(IsBlur));
        OnPropertyChanged(nameof(IsUniformBlur));
        OnPropertyChanged(nameof(IsProgressiveBlur));
        OnPropertyChanged(nameof(IsNoise));
        OnPropertyChanged(nameof(IsMonoNoise));
        OnPropertyChanged(nameof(IsDuoNoise));
        OnPropertyChanged(nameof(IsMultiNoise));
        OnPropertyChanged(nameof(IsTexture));
        OnPropertyChanged(nameof(IsGlass));
        OnPropertyChanged(nameof(ShowsColor));
        OnPropertyChanged(nameof(ShowsSecondaryColor));
        OnPropertyChanged(nameof(ColorText));
        OnPropertyChanged(nameof(PaintOpacity));
        OnPropertyChanged(nameof(SecondaryColor));
        OnPropertyChanged(nameof(SecondaryOpacity));
        OnPropertyChanged(nameof(IsPaintEnabled));
        OnPropertyChanged(nameof(OffsetX));
        OnPropertyChanged(nameof(OffsetY));
        OnPropertyChanged(nameof(Blur));
        OnPropertyChanged(nameof(Spread));
        OnPropertyChanged(nameof(Radius));
        OnPropertyChanged(nameof(StartRadius));
        OnPropertyChanged(nameof(UniformBlurSelected));
        OnPropertyChanged(nameof(ProgressiveBlurSelected));
        OnPropertyChanged(nameof(MonoNoiseSelected));
        OnPropertyChanged(nameof(DuoNoiseSelected));
        OnPropertyChanged(nameof(MultiNoiseSelected));
        OnPropertyChanged(nameof(SizeX));
        OnPropertyChanged(nameof(SizeY));
        OnPropertyChanged(nameof(Density));
        OnPropertyChanged(nameof(ClipToShape));
        OnPropertyChanged(nameof(LightAngle));
        OnPropertyChanged(nameof(LightIntensity));
        OnPropertyChanged(nameof(Refraction));
        OnPropertyChanged(nameof(Depth));
        OnPropertyChanged(nameof(Dispersion));
        OnPropertyChanged(nameof(Frost));
        OnPropertyChanged(nameof(Splay));
    }

    private LayerEffectModel? Effect => _workspace.GetEffectAt(Index);

    private void SetGlass(Action<GlassEffectModel> update) =>
        _workspace.UpdateEffect(Index, effect =>
        {
            if (effect is GlassEffectModel glass)
                update(glass);
        });

    private static double ClampUnit(double value) =>
        Math.Clamp(EditorNumericPrecision.RoundInspectorDecimal(value), 0, 100);
}
