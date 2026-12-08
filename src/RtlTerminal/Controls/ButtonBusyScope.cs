using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace RtlTerminal;

/// <summary>Temporary async button feedback. Dispose in finally to restore content and interaction.</summary>
internal sealed class ButtonBusyScope : IDisposable
{
    private readonly Button button;
    private readonly object original;
    private readonly bool enabled;
    private readonly RotateTransform rotation = new();
    private readonly ContentPresenter originalPresenter;
    private bool disposed;
    internal ButtonBusyScope(Button button)
    {
        this.button = button; original = button.Content; enabled = button.IsEnabled;
        button.SetCurrentValue(ContentControl.ContentProperty, null);
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var spinner = new Path { Width = 13, Height = 13, Stretch = Stretch.Uniform, StrokeThickness = 2,
            Data = Geometry.Parse("M7,1 A6,6 0 1 1 1,7"), Margin = new Thickness(0, 0, 7, 0),
            RenderTransform = rotation, RenderTransformOrigin = new Point(.5, .5), IsHitTestVisible = false };
        spinner.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground") { Source = button });
        row.Children.Add(spinner);
        originalPresenter = new ContentPresenter { Content = original, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(originalPresenter);
        button.SetCurrentValue(ContentControl.ContentProperty, row);
        button.IsEnabled = false;
        AutomationProperties.SetItemStatus(button, UiText.Get("Working..."));
        if (SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast)
            rotation.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(850)) { RepeatBehavior = RepeatBehavior.Forever });
    }
    public void Dispose()
    {
        if (disposed) return; disposed = true;
        rotation.BeginAnimation(RotateTransform.AngleProperty, null);
        originalPresenter.Content = null;
        button.SetCurrentValue(ContentControl.ContentProperty, original);
        button.GetBindingExpression(ContentControl.ContentProperty)?.UpdateTarget();
        button.IsEnabled = enabled;
        AutomationProperties.SetItemStatus(button, "");
    }
}
