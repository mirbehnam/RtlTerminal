using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace RtlTerminal;

internal static class TerminalTypography
{
    internal static (double CellWidth, double LineHeight) Measure(FontFamily family, double size,
        FontStyle style, FontWeight weight, FontStretch stretch, double pixelsPerDip)
    {
        var face = new Typeface(family, style, weight, stretch);
        var sample = new FormattedText("M", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            face, size, Brushes.White, null, TextFormattingMode.Ideal, pixelsPerDip);
        // Retain the font's advance. Rounding each cell changes the entire line.
        var width = Math.Max(4, sample.WidthIncludingTrailingWhitespace);
        var height = Math.Ceiling(Math.Max(size, family.LineSpacing * size) * pixelsPerDip) / pixelsPerDip;
        return (width, height);
    }

    internal static FontFamily GlyphFamily(FontFamily preferred, string text)
    {
        // A user-selected Nerd Font may provide supplementary-plane symbols.
        // Let the selected face and WPF's normal fallback resolve them together.
        if (text.Contains('\u200d') || text.Contains('\ufe0f'))
            return new FontFamily("Segoe UI Emoji");
        return preferred;
    }
}
