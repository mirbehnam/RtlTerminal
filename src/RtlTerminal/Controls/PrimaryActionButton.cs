using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace RtlTerminal;

/// <summary>Theme-aware primary action with a high-contrast label and optional restrained outline pulse.</summary>
internal static class PrimaryActionButton
{
    private static Style? style;
    internal static void Apply(Button button, bool pulse = false)
    {
        button.Style = style ??= BuildStyle();
        button.MinHeight = 44; button.MinWidth = 180; button.Padding = new Thickness(20, 10, 20, 10);
        button.FontSize = 14; button.FontWeight = FontWeights.SemiBold;
        button.SetResourceReference(Control.BackgroundProperty, "AccentBrush");
        button.SetResourceReference(Control.ForegroundProperty, "PrimaryActionForegroundBrush");
        void Update()
        {
            button.ApplyTemplate();
            if (button.Template.FindName("PulseOutline", button) is not Border outline) return;
            outline.BeginAnimation(UIElement.OpacityProperty, null);
            outline.Opacity = .35;
            if (pulse && button.IsLoaded && button.IsEnabled && SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast)
                outline.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(.25, .75, TimeSpan.FromMilliseconds(1100)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
        }
        button.Loaded += (_, _) => Update();
        button.Unloaded += (_, _) => Update();
        button.IsEnabledChanged += (_, _) => Update();
    }
    private static Style BuildStyle()
    {
        var root = new FrameworkElementFactory(typeof(Grid));
        var outline = new FrameworkElementFactory(typeof(Border), "PulseOutline");
        outline.SetValue(Border.CornerRadiusProperty, new CornerRadius(10)); outline.SetValue(Border.BorderThicknessProperty, new Thickness(2));
        outline.SetResourceReference(Border.BorderBrushProperty, "AccentBrush"); outline.SetValue(UIElement.OpacityProperty, .35); root.AppendChild(outline);
        var surface = new FrameworkElementFactory(typeof(Border), "Surface");
        surface.SetValue(FrameworkElement.MarginProperty, new Thickness(3)); surface.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
        surface.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        surface.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        var label = new FrameworkElementFactory(typeof(ContentPresenter));
        label.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        label.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        label.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
        surface.AppendChild(label); root.AppendChild(surface);
        var template = new ControlTemplate(typeof(Button)) { VisualTree = root };
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(UIElement.OpacityProperty, .9, "Surface")); template.Triggers.Add(hover);
        var pressed = new Trigger { Property = System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty, Value = true };
        pressed.Setters.Add(new Setter(UIElement.OpacityProperty, .8, "Surface")); template.Triggers.Add(pressed);
        var focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
        focus.Setters.Add(new Setter(Border.BorderBrushProperty, new DynamicResourceExtension("FocusBrush"), "Surface"));
        focus.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(2), "Surface")); template.Triggers.Add(focus);
        var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        disabled.Setters.Add(new Setter(UIElement.OpacityProperty, .6)); template.Triggers.Add(disabled);
        var result = new Style(typeof(Button)); result.Setters.Add(new Setter(Control.TemplateProperty, template)); return result;
    }
}
