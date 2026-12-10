using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace RtlTerminal;

public partial class VoiceActivityIcon : UserControl
{
    private bool _recording, _processing;
    private double _level;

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
            if (!recording) SetLevel(0);
        }
        if (_processing == processing) return;
        _processing = processing;
        ProcessingRing.Visibility = processing ? Visibility.Visible : Visibility.Collapsed;
        UpdateRotation();
    }

    // A ring around the microphone that grows with the input level while recording.
    internal void SetLevel(double level)
    {
        level = Math.Clamp(level, 0, 1);
        if (Math.Abs(level - _level) < 0.01 && level is > 0 and < 1) return;
        _level = level;
        LevelRing.Visibility = _recording && level > 0.03 ? Visibility.Visible : Visibility.Collapsed;
        var scale = 1 + level * 0.8;
        LevelRingScale.ScaleX = LevelRingScale.ScaleY = scale;
        LevelRing.Opacity = Math.Clamp(0.25 + level * 0.65, 0, 1);
    }

    private void UpdateRotation()
    {
        RingRotation.BeginAnimation(RotateTransform.AngleProperty, null);
        if (!_processing || !IsLoaded || !IsVisible || !SystemParameters.ClientAreaAnimation || SystemParameters.HighContrast) return;
        RingRotation.BeginAnimation(RotateTransform.AngleProperty,
            new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(1050)) { RepeatBehavior = RepeatBehavior.Forever });
    }
}
