using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace OpenNetPdf.Samples.Reporting;

internal sealed class ScenePaintColors
{
    private readonly Dictionary<int, decimal[]> overrides = [];

    internal ScenePaintColors(Dictionary<string, string>? source)
    {
        if (source is null) return;
        foreach (var (original, edited) in source)
        {
            if (!TryParse(original, out var key) || !TryParse(edited, out var color))
                throw new ArgumentException("Color overrides must use six lowercase hexadecimal digits prefixed with #.");

            overrides.Add(key, Channels(color));
        }
    }

    internal bool TryGet(decimal[] values, int offset, [NotNullWhen(true)] out decimal[]? color)
    {
        color = null;
        if (overrides.Count == 0) return false;
        int key = (Component(values[offset]) << 16) | (Component(values[offset + 1]) << 8) | Component(values[offset + 2]);
        return overrides.TryGetValue(key, out color);
    }

    internal decimal[] Resolve(string value)
    {
        if (!TryParse(value, out var key))
            throw new ArgumentException("Invalid background color.");
        return overrides.TryGetValue(key, out var color) ? color : Channels(key);
    }

    private static decimal[] Channels(int color) =>
        [Channel(color >> 16), Channel((color >> 8) & 255), Channel(color & 255)];

    private static decimal Channel(int value) => decimal.Round(value / 255m, 6);

    private static int Component(decimal value) => (int)decimal.Round(value * 255, 0, MidpointRounding.AwayFromZero);

    internal static bool TryParse(string? value, out int rgb)
    {
        rgb = 0;
        return value is { Length: 7 } && value[0] == '#' &&
            !value.AsSpan(1).ContainsAnyExcept("0123456789abcdef") &&
            int.TryParse(value.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out rgb);
    }
}
