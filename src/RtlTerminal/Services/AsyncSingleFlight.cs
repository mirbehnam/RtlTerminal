namespace RtlTerminal;

/// <summary>Shares bounded operations, with independent caller cancellation and no orphaned work.</summary>
internal sealed class AsyncSingleFlight<T>
{
    private sealed class Flight
    {
        internal readonly CancellationTokenSource Stop = new();
        internal Task<T> Task = null!;
        internal int Readers;
    }
    private readonly object gate = new();
    private readonly Dictionary<string, Flight> flights = new(StringComparer.Ordinal);
    internal async Task<T> RunAsync(string key, Func<CancellationToken, Task<T>> work, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Flight flight;
        lock (gate)
        {
            if (!flights.TryGetValue(key, out flight!) || flight.Stop.IsCancellationRequested)
            {
                flight = new Flight();
                flights[key] = flight;
                var captured = flight;
                flight.Task = Task.Run(async () =>
                {
                    try { return await work(captured.Stop.Token).ConfigureAwait(false); }
                    finally
                    {
                        lock (gate)
                        {
                            if (flights.GetValueOrDefault(key) == captured) flights.Remove(key);
                            if (captured.Readers == 0) captured.Stop.Dispose();
                        }
                    }
                });
                _ = flight.Task.ContinueWith(task => System.Diagnostics.Trace.TraceWarning("Shared operation failed: {0}", task.Exception?.GetBaseException().GetType().Name),
                    CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            }
            flight.Readers++;
        }
        try { return await flight.Task.WaitAsync(ct).ConfigureAwait(false); }
        finally
        {
            lock (gate)
            {
                if (--flight.Readers == 0)
                {
                    if (!flight.Task.IsCompleted) flight.Stop.Cancel();
                    else flight.Stop.Dispose();
                }
            }
        }
    }
}
