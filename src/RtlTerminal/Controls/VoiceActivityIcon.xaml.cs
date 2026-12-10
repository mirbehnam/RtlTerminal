using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace RtlTerminal;

public partial class VoiceActivityIcon : UserControl
{
    private bool _recording, _processing;
    private readonly ScaleTransform[] _levelBarScales;

    public VoiceActivityIcon()
    {
        InitializeComponent();
        _levelBarScales = new Rectangle[] { LevelBar0, LevelBar1, LevelBar2, LevelBar3, LevelBar4 }
            .Select(bar => (ScaleTransform)bar.RenderTransform!).ToArray();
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
            if (recording) foreach (var scale in _levelBarScales) scale.ScaleY = 0.2;
            else SetLevel(0);
        }
        if (_processing == processing) return;
        _processing = processing;
        ProcessingRing.Visibility = processing ? Visibility.Visible : Visibility.Collapsed;
        UpdateRotation();
    }

    // A small equalizer cluster under the microphone: each bar follows the input
    // level with its own phase, smoothed toward its target on every update.
    internal void SetLevel(double level)
    {
        level = Math.Clamp(level, 0, 1);
        LevelBars.Visibility = _recording && level > 0.03 ? Visibility.Visible : Visibility.Collapsed;
        if (LevelBars.Visibility != Visibility.Visible) return;
        var phase = Environment.TickCount64 / 150.0;
        for (var i = 0; i < _levelBarScales.Length; i++)
        {
            var wave = 0.55 + 0.45 * Math.Sin(phase + i * 1.256);
            var target = Math.Clamp(0.18 + level * wave * 0.85, 0.15, 1.0);
            var scale = _levelBarScales[i];
            scale.ScaleY += (target - scale.ScaleY) * 0.55;
        }
    }

    private void UpdateRotation()
    {
        RingRotation.BeginAnimation(RotateTransform.AngleProperty, null);
        if (!_processing || !IsLoaded || !IsVisible || !SystemParameters.ClientAreaAnimation || SystemParameters.HighContrast) return;
        RingRotation.BeginAnimation(RotateTransform.AngleProperty,
            new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(1050)) { RepeatBehavior = RepeatBehavior.Forever });
    }
}
