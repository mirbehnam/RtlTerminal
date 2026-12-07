using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace RtlTerminal;

public partial class VoiceActivityIcon : UserControl
{
    private bool _recording, _processing;

    public VoiceActivityIcon()
    {
        InitializeComponent();
        IsVisibleChanged += (_, _) => UpdateRotation();
        Loaded += (_, _) => UpdateRotation();
        Unloaded += (_, _) => RingRotation.BeginAnimation(RotateTransform.AngleProperty, null);
    }

    internal void SetActivity(bool recording, bool processing)
    {
        if (_recording != recording)
        {
            _recording = recording;
            MicrophoneGlyph.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,
                recording ? "VoiceRecordingBrush" : "ChromeForegroundBrush");
        }
        if (_processing == processing) return;
        _processing = processing;
        ProcessingRing.Visibility = processing ? Visibility.Visible : Visibility.Collapsed;
        UpdateRotation();
    }

    private void UpdateRotation()
    {
        RingRotation.BeginAnimation(RotateTransform.AngleProperty, null);
        if (!_processing || !IsLoaded || !IsVisible || !SystemParameters.ClientAreaAnimation || SystemParameters.HighContrast) return;
        RingRotation.BeginAnimation(RotateTransform.AngleProperty,
            new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(1050)) { RepeatBehavior = RepeatBehavior.Forever });
    }
}
