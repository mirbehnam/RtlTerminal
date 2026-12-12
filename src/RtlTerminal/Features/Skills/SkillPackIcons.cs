using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;

namespace RtlTerminal.Skills;

// Reviewed, embedded Material geometry only. Catalog tokens never become XAML or SVG.
internal static class SkillPackIcons
{
    private static readonly Lazy<Dictionary<string, Geometry>> icons = new(() =>
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("RtlTerminal.Features.Skills.Artwork.icons.json")!;
        var data = JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
        return data.ToDictionary(p => p.Key, p => { var geometry = Geometry.Parse(p.Value); geometry.Freeze(); return geometry; });
    });

    internal static System.Windows.Shapes.Path Create(string token)
    {
        var icon = new System.Windows.Shapes.Path { Data = icons.Value.GetValueOrDefault(token) ?? icons.Value["box"],
            Width = 18, Height = 18, Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        icon.SetResourceReference(System.Windows.Shapes.Path.FillProperty, "AccentBrush");
        return icon;
    }
}
