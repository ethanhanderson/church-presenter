using System.Text.Json;
using System.Text.Json.Serialization;


namespace ChurchPresenter.Services.Documents;

/// <summary>
/// Shared JSON options and converters for typed presentation/theme serialization.
/// </summary>
public static class PresentationJsonSerialization
{
    public static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            WriteIndented = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        };

        options.Converters.Add(new SlideLayerJsonConverter());
        options.Converters.Add(new TextLayerJsonConverter());
        options.Converters.Add(new PresentationSlideJsonConverter());
        options.Converters.Add(new SlideBackgroundJsonConverter());
        options.Converters.Add(new LayerEffectJsonConverter());
        return options;
    }

    private sealed class SlideLayerJsonConverter : JsonConverter<SlideLayer>
    {
        public override SlideLayer Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            using var document = JsonDocument.ParseValue(ref reader);
            var root = document.RootElement;
            if (!root.TryGetProperty("type", out var typeProperty))
                throw new JsonException("Layer payload is missing a type discriminator.");

            var json = root.GetRawText();
            var nestedOptions = CreateOptionsWithoutConverter<SlideLayerJsonConverter>(options);
            return typeProperty.GetString()?.ToLowerInvariant() switch
            {
                "text" => (SlideLayer?)JsonSerializer.Deserialize<TextLayer>(json, nestedOptions),
                "shape" => JsonSerializer.Deserialize<ShapeLayer>(json, nestedOptions),
                "media" => JsonSerializer.Deserialize<MediaLayer>(json, nestedOptions),
                "web" => JsonSerializer.Deserialize<WebLayer>(json, nestedOptions),
                "vector" => JsonSerializer.Deserialize<VectorLayer>(json, nestedOptions),
                "live-input" => JsonSerializer.Deserialize<LiveInputLayer>(json, nestedOptions),
                "group" => JsonSerializer.Deserialize<GroupLayer>(json, nestedOptions),
                _ => throw new JsonException($"Unsupported layer type '{typeProperty.GetString()}'."),
            } ?? throw new JsonException("Could not deserialize slide layer.");
        }

        public override void Write(Utf8JsonWriter writer, SlideLayer value, JsonSerializerOptions options)
        {
            switch (value)
            {
                case TextLayer textLayer:
                    WriteObjectWithTypeDiscriminator(writer, textLayer, "text", options);
                    break;
                case ShapeLayer shapeLayer:
                    WriteObjectWithTypeDiscriminator(writer, shapeLayer, "shape", options);
                    break;
                case MediaLayer mediaLayer:
                    WriteObjectWithTypeDiscriminator(writer, mediaLayer, "media", options);
                    break;
                case WebLayer webLayer:
                    WriteObjectWithTypeDiscriminator(writer, webLayer, "web", options);
                    break;
                case VectorLayer vectorLayer:
                    WriteObjectWithTypeDiscriminator(writer, vectorLayer, "vector", options);
                    break;
                case LiveInputLayer liveInputLayer:
                    WriteObjectWithTypeDiscriminator(writer, liveInputLayer, "live-input", options);
                    break;
                case GroupLayer groupLayer:
                    WriteObjectWithTypeDiscriminator(writer, groupLayer, "group", options);
                    break;
                default:
                    throw new JsonException($"Unsupported layer type '{value.GetType().Name}'.");
            }
        }
    }

    private sealed class SlideBackgroundJsonConverter : JsonConverter<SlideBackground>
    {
        public override SlideBackground Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            using var document = JsonDocument.ParseValue(ref reader);
            var root = document.RootElement;
            if (!root.TryGetProperty("type", out var typeProperty))
                throw new JsonException("Background payload is missing a type discriminator.");

            var json = root.GetRawText();
            var nestedOptions = CreateOptionsWithoutConverter<SlideBackgroundJsonConverter>(options);
            return typeProperty.GetString()?.ToLowerInvariant() switch
            {
                "solid" => (SlideBackground?)JsonSerializer.Deserialize<SolidSlideBackground>(json, nestedOptions),
                "gradient" => JsonSerializer.Deserialize<GradientSlideBackground>(json, nestedOptions),
                "image" => JsonSerializer.Deserialize<ImageSlideBackground>(json, nestedOptions),
                "video" => JsonSerializer.Deserialize<VideoSlideBackground>(json, nestedOptions),
                "transparent" => JsonSerializer.Deserialize<TransparentSlideBackground>(json, nestedOptions),
                _ => throw new JsonException($"Unsupported background type '{typeProperty.GetString()}'."),
            } ?? throw new JsonException("Could not deserialize slide background.");
        }

        public override void Write(Utf8JsonWriter writer, SlideBackground value, JsonSerializerOptions options)
        {
            switch (value)
            {
                case SolidSlideBackground solid:
                    WriteObjectWithTypeDiscriminator(writer, solid, "solid", options);
                    break;
                case GradientSlideBackground gradient:
                    WriteObjectWithTypeDiscriminator(writer, gradient, "gradient", options);
                    break;
                case ImageSlideBackground image:
                    WriteObjectWithTypeDiscriminator(writer, image, "image", options);
                    break;
                case VideoSlideBackground video:
                    WriteObjectWithTypeDiscriminator(writer, video, "video", options);
                    break;
                case TransparentSlideBackground transparent:
                    WriteObjectWithTypeDiscriminator(writer, transparent, "transparent", options);
                    break;
                default:
                    throw new JsonException($"Unsupported background type '{value.GetType().Name}'.");
            }
        }
    }

    private sealed class LayerEffectJsonConverter : JsonConverter<LayerEffectModel>
    {
        public override LayerEffectModel Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            using var document = JsonDocument.ParseValue(ref reader);
            var root = document.RootElement;
            if (!root.TryGetProperty("type", out var typeProperty))
                throw new JsonException("Layer effect payload is missing a type discriminator.");

            var json = root.GetRawText();
            var nestedOptions = CreateOptionsWithoutConverter<LayerEffectJsonConverter>(options);
            LayerEffectModel? effect = typeProperty.GetString()?.ToLowerInvariant() switch
            {
                "drop-shadow" => JsonSerializer.Deserialize<DropShadowEffectModel>(json, nestedOptions)!,
                "inner-shadow" => JsonSerializer.Deserialize<InnerShadowEffectModel>(json, nestedOptions)!,
                "layer-blur" => JsonSerializer.Deserialize<LayerBlurEffectModel>(json, nestedOptions)!,
                "background-blur" => JsonSerializer.Deserialize<BackgroundBlurEffectModel>(json, nestedOptions)!,
                "noise" => JsonSerializer.Deserialize<NoiseEffectModel>(json, nestedOptions)!,
                "texture" => JsonSerializer.Deserialize<TextureEffectModel>(json, nestedOptions)!,
                "glass" => JsonSerializer.Deserialize<GlassEffectModel>(json, nestedOptions)!,
                _ => throw new JsonException($"Unsupported layer effect type '{typeProperty.GetString()}'."),
            };
            return effect;
        }

        public override void Write(Utf8JsonWriter writer, LayerEffectModel value, JsonSerializerOptions options)
        {
            switch (value)
            {
                case DropShadowEffectModel dropShadow:
                    WriteObjectWithTypeDiscriminator(writer, dropShadow, "drop-shadow", options);
                    break;
                case InnerShadowEffectModel innerShadow:
                    WriteObjectWithTypeDiscriminator(writer, innerShadow, "inner-shadow", options);
                    break;
                case LayerBlurEffectModel blur:
                    WriteObjectWithTypeDiscriminator(writer, blur, "layer-blur", options);
                    break;
                case BackgroundBlurEffectModel backgroundBlur:
                    WriteObjectWithTypeDiscriminator(writer, backgroundBlur, "background-blur", options);
                    break;
                case NoiseEffectModel noise:
                    WriteObjectWithTypeDiscriminator(writer, noise, "noise", options);
                    break;
                case TextureEffectModel texture:
                    WriteObjectWithTypeDiscriminator(writer, texture, "texture", options);
                    break;
                case GlassEffectModel glass:
                    WriteObjectWithTypeDiscriminator(writer, glass, "glass", options);
                    break;
                default:
                    throw new JsonException($"Unsupported layer effect type '{value.GetType().Name}'.");
            }
        }
    }

    private sealed class TextLayerJsonConverter : JsonConverter<TextLayer>
    {
        public override TextLayer Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            using JsonDocument document = JsonDocument.ParseValue(ref reader);
            JsonElement root = document.RootElement;
            JsonSerializerOptions nestedOptions = CreateOptionsWithoutConverter<TextLayerJsonConverter>(options);
            TextLayer layer = JsonSerializer.Deserialize<TextLayer>(root.GetRawText(), nestedOptions) ?? new TextLayer();

            if (root.TryGetProperty("textBinding", out JsonElement textBindingElement))
                ApplyLegacyTextBinding(layer, textBindingElement);

            if (root.TryGetProperty("runtimeTextBinding", out JsonElement runtimeBindingElement))
            {
                layer.RuntimeTextBinding = JsonSerializer.Deserialize<RuntimeTextBinding>(
                    runtimeBindingElement.GetRawText(),
                    nestedOptions);
            }

            return layer;
        }

        public override void Write(Utf8JsonWriter writer, TextLayer value, JsonSerializerOptions options)
        {
            JsonSerializerOptions nestedOptions = CreateOptionsWithoutConverter<TextLayerJsonConverter>(options);
            JsonElement element = JsonSerializer.SerializeToElement(value, nestedOptions);
            writer.WriteStartObject();
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (string.Equals(property.Name, "runtimeTextBinding", StringComparison.OrdinalIgnoreCase))
                    continue;

                property.WriteTo(writer);
            }

            if (value.RuntimeTextBinding != null)
            {
                writer.WritePropertyName("textBinding");
                JsonSerializer.Serialize(writer, value.RuntimeTextBinding, nestedOptions);
            }

            writer.WriteEndObject();
        }

        private static void ApplyLegacyTextBinding(TextLayer layer, JsonElement bindingElement)
        {
            if (bindingElement.ValueKind != JsonValueKind.Object)
                return;

            bool hasProvider = bindingElement.TryGetProperty("providerId", out JsonElement providerElement)
                && providerElement.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(providerElement.GetString());
            bool hasTheme = bindingElement.TryGetProperty("role", out _)
                || bindingElement.TryGetProperty("textBlockId", out _);

            if (hasProvider && !hasTheme)
            {
                layer.RuntimeTextBinding = JsonSerializer.Deserialize<RuntimeTextBinding>(bindingElement.GetRawText())
                    ?? new RuntimeTextBinding();
                return;
            }

            layer.ThemeTextBinding = JsonSerializer.Deserialize<ThemeTextBinding>(bindingElement.GetRawText())
                ?? new ThemeTextBinding();
            layer.TextBinding = layer.ThemeTextBinding;
        }
    }

    private sealed class PresentationSlideJsonConverter : JsonConverter<PresentationSlide>
    {
        public override PresentationSlide Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            using JsonDocument document = JsonDocument.ParseValue(ref reader);
            JsonElement root = document.RootElement;
            JsonSerializerOptions nestedOptions = CreateOptionsWithoutConverter<PresentationSlideJsonConverter>(options);
            PresentationSlide slide = JsonSerializer.Deserialize<PresentationSlide>(root.GetRawText(), nestedOptions)
                ?? new PresentationSlide();

            if (root.TryGetProperty("animations", out JsonElement animationsElement))
                MigrateLegacyBuildLists(slide, animationsElement, nestedOptions);

            return slide;
        }

        public override void Write(Utf8JsonWriter writer, PresentationSlide value, JsonSerializerOptions options)
        {
            JsonSerializerOptions nestedOptions = CreateOptionsWithoutConverter<PresentationSlideJsonConverter>(options);
            JsonElement element = JsonSerializer.SerializeToElement(value, nestedOptions);
            writer.WriteStartObject();
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (string.Equals(property.Name, "animations", StringComparison.OrdinalIgnoreCase)
                    && value.BuildSteps.Count > 0)
                {
                    WriteAnimationsWithoutMigratedBuildIn(writer, value.Animations, nestedOptions);
                    continue;
                }

                property.WriteTo(writer);
            }

            writer.WriteEndObject();
        }

        private static void MigrateLegacyBuildLists(
            PresentationSlide slide,
            JsonElement animationsElement,
            JsonSerializerOptions options)
        {
            bool hadCanonicalSteps = slide.BuildSteps.Count > 0;
            if (!hadCanonicalSteps)
                AppendLegacyBuildDirection(slide, animationsElement, options, "buildIn", "in");

            AppendLegacyBuildDirection(slide, animationsElement, options, "buildOut", "out");
        }

        private static void AppendLegacyBuildDirection(
            PresentationSlide slide,
            JsonElement animationsElement,
            JsonSerializerOptions options,
            string propertyName,
            string direction)
        {
            if (!animationsElement.TryGetProperty(propertyName, out JsonElement listElement)
                || listElement.ValueKind != JsonValueKind.Array)
            {
                return;
            }

            foreach (JsonElement stepElement in listElement.EnumerateArray())
            {
                BuildStep? legacyStep = JsonSerializer.Deserialize<BuildStep>(stepElement.GetRawText(), options);
                if (legacyStep == null || string.IsNullOrWhiteSpace(legacyStep.LayerId))
                    continue;

                if (slide.BuildSteps.Any(step =>
                        !string.IsNullOrWhiteSpace(legacyStep.Id)
                        && string.Equals(step.Id, legacyStep.Id, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                slide.BuildSteps.Add(new SlideBuildStep
                {
                    Id = string.IsNullOrWhiteSpace(legacyStep.Id) ? Guid.NewGuid().ToString("N") : legacyStep.Id,
                    LayerId = legacyStep.LayerId,
                    Preset = legacyStep.Preset,
                    Trigger = string.IsNullOrWhiteSpace(legacyStep.Trigger) ? "onClick" : legacyStep.Trigger,
                    Delay = legacyStep.Delay,
                    Duration = legacyStep.Duration,
                    Direction = direction,
                });
            }
        }

        private static void WriteAnimationsWithoutMigratedBuildIn(
            Utf8JsonWriter writer,
            SlideAnimations? animations,
            JsonSerializerOptions options)
        {
            if (animations == null)
                return;

            bool hasTransition = animations.Transition != null;
            bool hasExtension = animations.ExtensionData is { Count: > 0 };
            if (!hasTransition && !hasExtension)
                return;

            var trimmed = new SlideAnimations
            {
                Transition = animations.Transition,
                ExtensionData = animations.ExtensionData,
            };

            JsonElement element = JsonSerializer.SerializeToElement(trimmed, options);
            writer.WritePropertyName("animations");
            writer.WriteStartObject();
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (string.Equals(property.Name, "buildIn", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(property.Name, "buildOut", StringComparison.OrdinalIgnoreCase))
                    continue;

                property.WriteTo(writer);
            }

            writer.WriteEndObject();
        }
    }

    private static void WriteObjectWithTypeDiscriminator(
        Utf8JsonWriter writer,
        object value,
        string discriminator,
        JsonSerializerOptions options)
    {
        var element = JsonSerializer.SerializeToElement(value, value.GetType(), options);
        writer.WriteStartObject();
        writer.WriteString("type", discriminator);
        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, "type", StringComparison.OrdinalIgnoreCase))
                continue;

            property.WriteTo(writer);
        }

        writer.WriteEndObject();
    }

    private static JsonSerializerOptions CreateOptionsWithoutConverter<TConverter>(JsonSerializerOptions options)
        where TConverter : JsonConverter
    {
        var nestedOptions = new JsonSerializerOptions(options);
        for (var index = nestedOptions.Converters.Count - 1; index >= 0; index--)
        {
            if (nestedOptions.Converters[index] is TConverter)
                nestedOptions.Converters.RemoveAt(index);
        }

        return nestedOptions;
    }
}