using System.Windows.Threading;

namespace RtlTerminal;

// Capture and delivery are separate. A slow recognizer never pauses the microphone
// or allows multiple writes to the same terminal session to race.
internal sealed class VoiceTypingSession
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private readonly Queue<short[]> _pending = new();
    private readonly VoiceTranscript _transcript = new();
    private readonly CancellationTokenSource _cancellation = new();
    private readonly Func<bool> _hasTarget;
    private readonly Func<short[], CancellationToken, Task<string>> _recognize;
    private readonly Func<string, CancellationToken, Task<bool>> _insert;
    private readonly bool _streaming;
    private readonly Func<short[], CancellationToken, Task<(int Erase, string Write, string Preview, string? Language)>>? _recognizeStream;
    private readonly Func<int, string, CancellationToken, Task<bool>>? _insertStream;
    private readonly List<short[]> _streamBuffer = new();
    private VoiceRecording? _recording;
    private bool _working, _finished;
    private int _cursor;
    internal bool Recording => _recording is not null;
    internal event Action<bool>? RecordingChanged;
    internal event Action<double>? LevelChanged;
    internal event Action<string, string?>? PreviewChanged;
    internal event Action<string?>? Completed;

    internal VoiceTypingSession(Func<bool> hasTarget, Func<short[], CancellationToken, Task<string>> recognize,
        Func<string, CancellationToken, Task<bool>> insert, bool streaming = false,
        Func<short[], CancellationToken, Task<(int Erase, string Write, string Preview, string? Language)>>? recognizeStream = null,
        Func<int, string, CancellationToken, Task<bool>>? insertStream = null)
    {
        _hasTarget = hasTarget;
        _recognize = recognize;
        _insert = insert;
        _streaming = streaming;
        _recognizeStream = recognizeStream;
        _insertStream = insertStream;
        _timer.Tick += (_, _) => Poll();
    }

    internal void Start()
    {
        _recording = new VoiceRecording();
        _cursor = 0;
        _timer.Start();
        RecordingChanged?.Invoke(true);
    }

    private short[] NextChunk(VoiceRecording recording)
    {
        var total = recording.SampleCount;
        if (total <= _cursor) return [];
        var chunk = recording.Copy(_cursor, total - _cursor);
        _cursor = total;
        return chunk;
    }

    private void Poll()
    {
        if (!_hasTarget()) { Stop(flush: false); return; }
        try
        {
            if (_recording!.Poll()) Stop();
            else if (_streaming)
            {
                var chunk = NextChunk(_recording);
                if (chunk.Length > 0) EnqueueOne(chunk);
            }
            else Enqueue(_recording.TakeSegments());
            LevelChanged?.Invoke(Math.Sqrt(_recording?.InputLevel ?? 0));
        }
        catch (Exception ex) { Stop(flush: false, error: ex.Message); }
    }

    internal void Stop(bool flush = true, string? error = null)
    {
        if (_finished) return;
        _timer.Stop();
        if (!flush)
        {
            _cancellation.Cancel();
            _pending.Clear();
            _streamBuffer.Clear();
        }
        if (_recording is { } recording)
        {
            _recording = null;
            using (recording)
            {
                if (flush)
                {
                    try
                    {
                        recording.Stop();
                        if (_streaming)
                        {
                            var chunk = NextChunk(recording);
                            if (chunk.Length > 0) EnqueueOne(chunk);
                            EnqueueOne([]); // signals the stream's final pass
                        }
                        else foreach (var pcm in recording.TakeSegments(final: true)) _pending.Enqueue(pcm);
                    }
                    catch (Exception ex) { error ??= ex.Message; }
                }
            }
            RecordingChanged?.Invoke(false);
            LevelChanged?.Invoke(0);
        }
        if (error is not null) _error ??= error;
        if (!_working) _ = ProcessAsync();
    }

    private string? _error;

    private void Enqueue(IEnumerable<short[]> segments)
    {
        foreach (var pcm in segments) _pending.Enqueue(pcm);
        if (!_working && _pending.Count > 0) _ = ProcessAsync();
    }

    // Streaming audio is merged into one pending chunk: a slow worker must not
    // leave a backlog of stale snapshots that are then replayed as bursts.
    private void EnqueueOne(short[] pcm)
    {
        if (pcm.Length == 0)
        {
            _streamBuffer.Add(pcm);
        }
        else
        {
            var index = _streamBuffer.FindLastIndex(chunk => chunk.Length > 0);
            if (index >= 0) _streamBuffer[index] = _streamBuffer[index].Concat(pcm).ToArray();
            else _streamBuffer.Add(pcm);
        }
        if (!_working) _ = ProcessAsync();
    }

    private async Task ProcessAsync()
    {
        _working = true;
        try
        {
            while (true)
            {
                short[] pcm;
                if (_streaming)
                {
                    if (_streamBuffer.Count == 0) break;
                    pcm = _streamBuffer[0];
                    _streamBuffer.RemoveAt(0);
                }
                else if (!_pending.TryDequeue(out pcm!)) break;
                if (_cancellation.IsCancellationRequested || !_hasTarget()) { Stop(flush: false); break; }
                if (_streaming)
                {
                    var (erase, write, preview, language) = await _recognizeStream!(pcm, _cancellation.Token);
                    if (_cancellation.IsCancellationRequested || !_hasTarget()) { Stop(flush: false); break; }
                    PreviewChanged?.Invoke(preview, language);
                    if (erase == 0 && write.Length == 0) continue;
                    if (!await _insertStream!(erase, write, _cancellation.Token))
                    {
                        Stop(flush: false);
                        break;
                    }
                    continue;
                }
                var text = (await _recognize(pcm, _cancellation.Token)).Trim();
                if (_cancellation.IsCancellationRequested || !_hasTarget()) { Stop(flush: false); break; }
                var delta = _transcript.Append(text);
                if (delta.Length == 0) continue;
                if (!await _insert(delta, _cancellation.Token))
                {
                    Stop(flush: false);
                    break;
                }
            }
        }
        catch (OperationCanceledException) when (_cancellation.IsCancellationRequested) { }
        catch (Exception ex) { Stop(flush: false, error: ex.Message); }
        finally
        {
            _working = false;
            if (!Recording && !_finished)
            {
                _finished = true;
                _cancellation.Dispose();
                Completed?.Invoke(_error);
            }
        }
    }
}
