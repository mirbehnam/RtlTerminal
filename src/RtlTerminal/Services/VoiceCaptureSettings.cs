namespace RtlTerminal;

internal readonly record struct VoiceCaptureSettings(int PauseMilliseconds, int ThresholdDb)
{
    internal static readonly int[] PauseChoices = [500, 1000, 1500, 2000, 3000];
    internal const int MinimumThresholdDb = -70;
    internal const int MaximumThresholdDb = -25;
    internal static readonly VoiceCaptureSettings Default = new(1500, -37);

    internal VoiceCaptureSettings Validated() => new(
        PauseChoices.Contains(PauseMilliseconds) ? PauseMilliseconds : Default.PauseMilliseconds,
        Math.Clamp(ThresholdDb, MinimumThresholdDb, MaximumThresholdDb));
}
