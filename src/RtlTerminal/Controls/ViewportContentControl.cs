using System.Windows;
using System.Windows.Controls;

namespace RtlTerminal;

/// <summary>Bounds internal pages to the allocated terminal viewport even when their children overmeasure.</summary>
public sealed class ViewportContentControl : ContentControl
{
    public ViewportContentControl() { ClipToBounds = true; }

    protected override Size MeasureOverride(Size constraint)
    {
        if (Content is FrameworkElement page)
        {
            page.MaxWidth = double.IsFinite(constraint.Width) ? Math.Max(0, constraint.Width) : double.PositiveInfinity;
            page.MaxHeight = double.IsFinite(constraint.Height) ? Math.Max(0, constraint.Height) : double.PositiveInfinity;
        }
        base.MeasureOverride(constraint);
        // An overlay page must never contribute an intrinsic width/height to the
        // outer terminal Grid. In particular, a long path must not grow the
        // caption's star column during native move/restore/DPI layout passes.
        return new Size(0, 0);
    }
}
