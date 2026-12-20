using System.Buffers.Binary;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace RtlTerminal;

// WPF exposes the glyph outlines but does not compose OpenType color layers.
// Read only the bounded COLR v0 layer lists and CPAL palette of the Windows font.
internal sealed class TerminalColorGlyphs
{
    private sealed record Palette(GlyphTypeface Face, Dictionary<ushort, (ushort Glyph, Color? Color)[]> Layers);
    private static readonly Lazy<Palette?> emoji = new(LoadEmojiPalette);
    private readonly Dictionary<(string Family, string Text, double Size, float Dpi, Color Foreground), Drawing?> cache = [];

    internal Drawing? Get(FontFamily preferred, string text, double size, float dpi, Color foreground)
    {
        if (!TryScalar(text, out var scalar)) return null;
        var key = (preferred.Source, text, size, dpi, foreground);
        if (cache.TryGetValue(key, out var drawing)) return drawing;
        if (cache.Count >= 256) cache.Clear();
        try
        {
            var selected = new Typeface(preferred, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            if (preferred.Source != "Segoe UI Emoji" && selected.TryGetGlyphTypeface(out var chosen) &&
                chosen.CharacterToGlyphMap.ContainsKey(scalar))
                return cache[key] = null;
            var palette = emoji.Value;
            if (palette is null || !palette.Face.CharacterToGlyphMap.TryGetValue(scalar, out var glyph) ||
                !palette.Layers.TryGetValue(glyph, out var layers)) return cache[key] = null;
            var group = new DrawingGroup();
            using (var context = group.Open())
            {
                foreach (var layer in layers)
                {
                    var run = new GlyphRun(palette.Face, 0, false, size, dpi, new ushort[] { layer.Glyph },
                        new Point(0, palette.Face.Baseline * size), new double[] { palette.Face.AdvanceWidths[glyph] * size },
                        null, null, null, null, null, null);
                    context.DrawGlyphRun(new SolidColorBrush(layer.Color ?? foreground), run);
                }
            }
            group.Freeze();
            return cache[key] = group;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or InvalidOperationException or OverflowException or NotSupportedException)
        {
            System.Diagnostics.Trace.TraceWarning("Terminal color glyph fallback: {0}", ex.GetType().Name);
            return cache[key] = null;
        }
    }

    private static bool TryScalar(string text, out int value)
    {
        value = 0;
        if (text.Length < 2 || !char.IsHighSurrogate(text[0])) return false;
        if (text.Contains('\ufe0e')) return false;
        var scalars = text.EnumerateRunes().ToArray();
        if (scalars.Length == 2 && scalars[1].Value == 0xfe0f) scalars = [scalars[0]];
        if (scalars.Length != 1 || scalars[0].Value is < 0x1f000 or > 0x1faff) return false;
        value = scalars[0].Value;
        return true;
    }

    private static Palette? LoadEmojiPalette()
    {
        try
        {
            var typeface = new Typeface(new FontFamily("Segoe UI Emoji"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            if (!typeface.TryGetGlyphTypeface(out var face) || !face.FontUri.IsFile) return null;
            using var font = File.OpenRead(face.FontUri.LocalPath);
            if (font.Length is < 12 or > 32 * 1024 * 1024) return null;
            var header = Read(font, 0, 12);
            var count = U16(header, 4);
            if (count > 256) return null;
            var directory = Read(font, 12, count * 16);
            byte[] Table(string name, int limit)
            {
                for (var i = 0; i < count; i++)
                {
                    var offset = i * 16;
                    if (Encoding.ASCII.GetString(directory, offset, 4) != name) continue;
                    var start = U32(directory, offset + 8);
                    var length = U32(directory, offset + 12);
                    if (length > limit || (long)start + length > font.Length) throw new InvalidDataException("Invalid color font table.");
                    return Read(font, start, length);
                }
                throw new InvalidDataException("Color font table is unavailable.");
            }
            return new(face, Parse(Table("COLR", 8 * 1024 * 1024), Table("CPAL", 1024 * 1024), face.GlyphCount));
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or InvalidOperationException or OverflowException or NotSupportedException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning("Terminal color font unavailable: {0}", ex.GetType().Name);
            return null;
        }
    }

    internal static Dictionary<ushort, (ushort Glyph, Color? Color)[]> Parse(byte[] colr, byte[] cpal, int glyphCount)
    {
        if (U16(colr, 0) > 1 || U16(cpal, 0) > 1 || U16(cpal, 4) == 0)
            throw new InvalidDataException("Unsupported color font format.");
        var bases = U16(colr, 2);
        var baseOffset = U32(colr, 4);
        var layerOffset = U32(colr, 8);
        var layerCount = U16(colr, 12);
        var colors = U16(cpal, 2);
        var colorCount = U16(cpal, 6);
        var colorOffset = U32(cpal, 8);
        var firstColor = U16(cpal, 12);
        Check(colr, baseOffset, bases * 6);
        Check(colr, layerOffset, layerCount * 4);
        Check(cpal, colorOffset, colorCount * 4);
        if (colors == 0 || firstColor + colors > colorCount) throw new InvalidDataException("Invalid palette range.");
        var result = new Dictionary<ushort, (ushort Glyph, Color? Color)[]>();
        for (var i = 0; i < bases; i++)
        {
            var record = baseOffset + i * 6;
            var glyph = U16(colr, record);
            var firstLayer = U16(colr, record + 2);
            var count = U16(colr, record + 4);
            if (glyph >= glyphCount || firstLayer + count > layerCount || result.ContainsKey(glyph))
                throw new InvalidDataException("Invalid color glyph range.");
            if (count > 256) continue;
            var layers = new (ushort Glyph, Color? Color)[count];
            for (var layer = 0; layer < count; layer++)
            {
                var item = layerOffset + (firstLayer + layer) * 4;
                var layerGlyph = U16(colr, item);
                var color = U16(colr, item + 2);
                if (layerGlyph >= glyphCount || color != 0xffff && color >= colors)
                    throw new InvalidDataException("Invalid color glyph reference.");
                Color? fill = null;
                if (color != 0xffff)
                {
                    var entry = colorOffset + (firstColor + color) * 4;
                    fill = Color.FromArgb(cpal[entry + 3], cpal[entry + 2], cpal[entry + 1], cpal[entry]);
                }
                layers[layer] = (layerGlyph, fill);
            }
            if (count > 0) result.Add(glyph, layers);
        }
        return result;
    }

    private static byte[] Read(FileStream file, int offset, int length)
    {
        file.Position = offset;
        var bytes = new byte[length];
        file.ReadExactly(bytes);
        return bytes;
    }
    private static void Check(byte[] bytes, int offset, int size)
    {
        if (offset < 0 || size < 0 || offset > bytes.Length - size) throw new InvalidDataException("Truncated color font table.");
    }
    private static ushort U16(byte[] bytes, int offset)
    {
        Check(bytes, offset, 2);
        return BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(offset, 2));
    }
    private static int U32(byte[] bytes, int offset)
    {
        Check(bytes, offset, 4);
        return checked((int)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(offset, 4)));
    }
}
