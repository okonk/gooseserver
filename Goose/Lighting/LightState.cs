using System.Globalization;

namespace Goose.Lighting
{
    public readonly record struct LightState(int Radius, double Intensity, uint Color, byte Priority, double Flicker = 0)
    {
        public const byte ItemPriority = 1;
        public const byte TemplatePriority = 1;
        public const byte OverridePriority = 2;
        public const int MaxRadius = 512;

        public bool IsOff => this.Radius <= 0 || this.Intensity <= 0;

        public static LightState Off(byte priority) => new(0, 0, 0, priority);

        // Same names and values as the map editor's presets (MapEditor.App LightPresets), so a "torch" looks alike everywhere.
        public static readonly IReadOnlyDictionary<string, LightState> Presets = new Dictionary<string, LightState>
        {
            ["lamp"] = new(112, 230 / 255.0, 0xFFCF80FFu, 0),
            ["torch"] = new(80, 204 / 255.0, 0xFF9A40FFu, 0, 38 / 255.0),
            ["campfire"] = new(144, 1.0, 0xFF8A30FFu, 0, 51 / 255.0),
            ["window"] = new(56, 179 / 255.0, 0xFFD890FFu, 0),
            ["cold"] = new(128, 153 / 255.0, 0x8FC8FFFFu, 0),
            ["lantern"] = new(96, 0.8, 0xFFC070FFu, 0, 0.05),
        };

        // JSON shapes: "torch" | { "preset": "torch", "radius": 120 } | { "radius": 96, "intensity": 0.8, "color": "#ffc070", "flicker": 0.15 };
        // null means "light off".
        public static bool TryParse(object? value, byte priority, out LightState light)
        {
            light = Off(priority);
            switch (value)
            {
                case null:
                    return true;
                case string name:
                    if (!Presets.TryGetValue(name, out LightState preset)) return false;
                    light = preset with { Priority = priority };
                    return true;
                case IReadOnlyDictionary<string, object?> json:
                    return TryParseObject(json, priority, out light);
                default:
                    return false;
            }
        }

        private static bool TryParseObject(IReadOnlyDictionary<string, object?> json, byte priority, out LightState light)
        {
            light = Off(priority);
            LightState? start = null;
            if (json.TryGetValue("preset", out object? presetValue))
            {
                if (presetValue is not string name || !Presets.TryGetValue(name, out LightState preset)) return false;
                start = preset;
            }

            double? radius = Number(json, "radius", out bool badRadius) ?? start?.Radius;
            double? intensity = Number(json, "intensity", out bool badIntensity) ?? start?.Intensity;
            double flicker = Number(json, "flicker", out bool badFlicker) ?? start?.Flicker ?? 0;
            if (badRadius || badIntensity || badFlicker || radius is null || intensity is null)
            {
                return false;
            }

            uint color = start?.Color ?? 0xFFFFFFFFu;
            if (json.TryGetValue("color", out object? colorValue) && !TryColor(colorValue, out color))
            {
                return false;
            }

            light = new LightState(
                (int)Math.Clamp(Math.Round(radius.Value), 0, MaxRadius),
                Math.Clamp(intensity.Value, 0, 1),
                color,
                priority,
                Math.Clamp(flicker, 0, 1));
            return true;
        }

        private static double? Number(IReadOnlyDictionary<string, object?> json, string key, out bool bad)
        {
            bad = false;
            if (!json.TryGetValue(key, out object? value)) return null;
            switch (value)
            {
                case long l: return l;
                case double d: return d;
                case int i: return i;
                default: bad = true; return null;
            }
        }

        private static bool TryColor(object? value, out uint color)
        {
            color = 0;
            if (value is not string text)
            {
                return false;
            }

            text = text.TrimStart('#');
            if (text.Length != 6 || !uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint rgb))
            {
                return false;
            }

            color = (rgb << 8) | 0xFFu;
            return true;
        }
    }

    public enum LightSourceType
    {
        Equipment,
        Template,
        Script,
        Buff,
    }

    public readonly record struct LightSourceKey(LightSourceType Type, int Id);
}
