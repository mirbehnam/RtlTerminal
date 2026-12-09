using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace RtlTerminal;

// Shared compact color flyout for tabs and recent folders.
internal static class ColorPaletteMenu
{
    internal static MenuItem Create(Window owner, Color? current, Action<Color?> changed)
    {
        var menu = new MenuItem
        {
            Header = UiText.Get("Color..."),
            Style = (Style)owner.FindResource("DarkSubmenuItemStyle")
        };
        void Close()
        {
            menu.IsSubmenuOpen = false;
            if (menu.Parent is ContextMenu context) context.IsOpen = false;
        }
        var panel = new StackPanel { Margin = new Thickness(8), FlowDirection = FlowDirection.LeftToRight };
        var palette = new UniformGrid { Columns = 4 };
        foreach (var (name, color) in TabColors.Palette)
        {
            var swatch = new Button
            {
                Width = 32, Height = 32, Margin = new Thickness(2), Padding = new Thickness(0),
                Background = new SolidColorBrush(color), Foreground = new SolidColorBrush(TabColors.TextColor(color)),
                ToolTip = name, Tag = color, Content = current == color ? "✓" : "", FontSize = 15,
                Style = ButtonStyle(4)
            };
            System.Windows.Automation.AutomationProperties.SetName(swatch, name);
            swatch.Click += (_, e) => { e.Handled = true; Close(); changed(color); };
            palette.Children.Add(swatch);
        }
        panel.Children.Add(palette);
        var actions = new UniformGrid { Columns = 2, Margin = new Thickness(0, 8, 0, 0) };
        Button ActionButton(string label)
        {
            var button = new Button
            {
                Content = UiText.Get(label), Height = 30, Margin = new Thickness(2, 0, 2, 0),
                Style = ButtonStyle(4), FontSize = 12, Padding = new Thickness(3)
            };
            button.SetResourceReference(Control.BackgroundProperty, "MenuHighlightBrush");
            button.SetResourceReference(Control.ForegroundProperty, "ChromeForegroundBrush");
            return button;
        }
        var reset = ActionButton("Reset");
        reset.IsEnabled = current is not null;
        reset.Click += (_, e) => { e.Handled = true; Close(); changed(null); };
        var custom = ActionButton("Custom");
        custom.Click += (_, e) =>
        {
            e.Handled = true;
            Close();
            owner.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                var selected = TabColors.ChooseCustom(owner, current ?? AppTheme.ActiveTab);
                if (selected is { } value) changed(value);
            }));
        };
        actions.Children.Add(reset);
        actions.Children.Add(custom);
        panel.Children.Add(actions);
        // No standard menu icon/check gutters around the palette.
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(ContentPresenter.ContentSourceProperty, "Header");
        var host = new MenuItem
        {
            Header = panel, StaysOpenOnClick = true, Focusable = false,
            Template = new ControlTemplate(typeof(MenuItem)) { VisualTree = presenter }
        };
        menu.Items.Add(host);
        return menu;
    }

    private static Style ButtonStyle(double radius)
    {
        var border = new FrameworkElementFactory(typeof(Border), "Surface");
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        border.SetResourceReference(Border.BorderBrushProperty, "FocusBrush");
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(content);
        var template = new ControlTemplate(typeof(Button)) { VisualTree = border };
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(UIElement.OpacityProperty, .8, "Surface"));
        template.Triggers.Add(hover);
        var focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
        focus.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(2), "Surface"));
        template.Triggers.Add(focus);
        var pressed = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
        pressed.Setters.Add(new Setter(UIElement.OpacityProperty, .6, "Surface"));
        template.Triggers.Add(pressed);
        var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        disabled.Setters.Add(new Setter(UIElement.OpacityProperty, .45, "Surface"));
        template.Triggers.Add(disabled);
        var style = new Style(typeof(Button));
        style.Setters.Add(new Setter(Control.TemplateProperty, template));
        return style;
    }
}
