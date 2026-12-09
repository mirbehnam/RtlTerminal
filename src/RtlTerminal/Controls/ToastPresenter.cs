using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace RtlTerminal;

/// <summary>Local, nonmodal feedback overlay. Add last to a Grid; never captures focus.</summary>
internal sealed class ToastPresenter : Border
{
    private readonly TextBlock label = new() { TextWrapping = TextWrapping.Wrap, FontSize = 13 };
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(3) };
    internal ToastPresenter()
    {
        Child = label; Padding = new Thickness(16, 10, 16, 10); Margin = new Thickness(16);
        CornerRadius = new CornerRadius(8); BorderThickness = new Thickness(1); MaxWidth = 420;
        HorizontalAlignment = HorizontalAlignment.Center; VerticalAlignment = VerticalAlignment.Bottom;
        Visibility = Visibility.Collapsed; IsHitTestVisible = false;
        SetResourceReference(BackgroundProperty, "MenuBackgroundBrush");
        SetResourceReference(BorderBrushProperty, "AccentBrush");
        label.SetResourceReference(TextBlock.ForegroundProperty, "ChromeForegroundBrush");
        AutomationProperties.SetLiveSetting(this, System.Windows.Automation.AutomationLiveSetting.Polite);
        timer.Tick += (_, _) => { timer.Stop(); Visibility = Visibility.Collapsed; };
        Unloaded += (_, _) => timer.Stop();
    }
    internal void Show(string message)
    {
        Dispatcher.VerifyAccess(); timer.Stop(); label.Text = message;
        AutomationProperties.SetName(this, message); Visibility = Visibility.Visible;
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)));
        System.Windows.Automation.Peers.UIElementAutomationPeer.FromElement(this)?.RaiseAutomationEvent(
            System.Windows.Automation.Peers.AutomationEvents.LiveRegionChanged);
        timer.Start();
    }
}
