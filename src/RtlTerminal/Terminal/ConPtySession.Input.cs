using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace RtlTerminal;

public sealed record TerminalInputResult(bool Success, bool MayHaveWritten, string? Error, bool EnterAttempted = false);
public sealed partial class ConPtySession
{
    private sealed record PendingInput(string Payload, bool Enter, CancellationToken Cancellation,
        TaskCompletionSource<TerminalInputResult> Completion);
    private readonly object _inputQueueGate = new();
    private readonly Queue<PendingInput> _inputQueue = new();
    private CancellationTokenSource? _inputStop;
    private int _queuedInputCharacters;
    private const int MaximumQueuedInputCharacters = 4 * 1024 * 1024;
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenThread(uint access, bool inherit, uint id);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool CancelSynchronousIo(IntPtr thread);

    public Task<TerminalInputResult> WriteInputAsync(string payload, bool enter, CancellationToken cancellation)
    {
        var result = new TaskCompletionSource<TerminalInputResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_inputQueueGate)
        {
            if (_disposed || _inputStop?.IsCancellationRequested == true || cancellation.IsCancellationRequested)
                return Task.FromResult(new TerminalInputResult(false, false, "The terminal input connection is closed or cancelled."));
            if (payload.Length > MaximumQueuedInputCharacters - _queuedInputCharacters || _inputQueue.Count >= 4096)
                return Task.FromResult(new TerminalInputResult(false, false, "Terminal input is busy. Wait for the current paste to finish."));
            _inputQueue.Enqueue(new(payload, enter, cancellation, result));
            _queuedInputCharacters += payload.Length;
            if (_inputStop is null)
            {
                _inputStop = new CancellationTokenSource();
                new Thread(ProcessInputQueue) { IsBackground = true, Name = "Terminal input writer" }.Start();
            }
            Monitor.Pulse(_inputQueueGate);
        }
        return result.Task;
    }

    private void ProcessInputQueue()
    {
        while (true)
        {
            PendingInput item;
            lock (_inputQueueGate)
            {
                while (_inputQueue.Count == 0 && !_inputStop!.IsCancellationRequested) Monitor.Wait(_inputQueueGate);
                if (_inputStop!.IsCancellationRequested)
                {
                    while (_inputQueue.TryDequeue(out var abandoned))
                        abandoned.Completion.TrySetResult(new(false, false, "The terminal input connection is closed."));
                    _queuedInputCharacters = 0;
                    _inputStop.Dispose();
                    return;
                }
                item = _inputQueue.Dequeue();
            }
            try { item.Completion.TrySetResult(WriteQueuedInput(item.Payload, item.Enter, item.Cancellation)); }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceWarning("Terminal input failed: {0}", ex.GetType().Name);
                item.Completion.TrySetResult(new(false, true, "The terminal input connection failed."));
            }
            finally { lock (_inputQueueGate) _queuedInputCharacters -= item.Payload.Length; }
        }
    }

    private TerminalInputResult WriteQueuedInput(string payload, bool enter, CancellationToken cancellation)
    {
            var attempted = false; var held = false; var entered = false;
            var thread = OpenThread(1, false, GetCurrentThreadId());
            var cancelGate = new object(); var finished = false;
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation, _inputStop!.Token);
            deadline.CancelAfter(TimeSpan.FromSeconds(15));
            using var timer = new Timer(_ =>
            {
                lock (cancelGate) if (!finished && deadline.IsCancellationRequested && thread != IntPtr.Zero) CancelSynchronousIo(thread);
            }, null, 50, 50);
            try
            {
                while (!(held = Monitor.TryEnter(_inputLock, 50))) deadline.Token.ThrowIfCancellationRequested();
                deadline.Token.ThrowIfCancellationRequested();
                var writer = _inputWriter ?? throw new IOException("The terminal input connection is closed.");
                if (thread == IntPtr.Zero) throw new IOException("Could not establish cancellable terminal input.");
                var bytes = Encoding.UTF8.GetBytes(payload);
                for (var offset = 0; offset < bytes.Length; offset += 16384)
                {
                    deadline.Token.ThrowIfCancellationRequested(); attempted = true;
                    writer.Write(bytes, offset, Math.Min(16384, bytes.Length - offset));
                }
                writer.Flush(); deadline.Token.ThrowIfCancellationRequested();
                if (enter)
                {
                    // Let bracketed-paste processing finish before the separate
                    // submit key, retaining the same input lock and cancellation.
                    if (deadline.Token.WaitHandle.WaitOne(TimeSpan.FromMilliseconds(200))) deadline.Token.ThrowIfCancellationRequested();
                    deadline.Token.ThrowIfCancellationRequested(); attempted = true; entered = true; writer.WriteByte(13); writer.Flush();
                }
                return new(true, attempted, null, entered);
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException)
            { return new(false, attempted, deadline.IsCancellationRequested ? "Terminal input timed out or was cancelled." : "The terminal input connection is closed.", entered); }
            finally
            {
                lock (cancelGate) { finished = true; if (thread != IntPtr.Zero) CloseHandle(thread); }
                if (held) Monitor.Exit(_inputLock);
            }
    }

    private void StopInputQueue()
    {
        lock (_inputQueueGate)
        {
            _inputStop?.Cancel();
            Monitor.PulseAll(_inputQueueGate);
        }
    }
}
