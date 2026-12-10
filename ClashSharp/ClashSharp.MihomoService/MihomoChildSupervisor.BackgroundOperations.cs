using ClashSharp.ServiceProtocol;

namespace ClashSharp.MihomoService;

internal sealed partial class MihomoChildSupervisor
{
    private void StartOutputPumps(IMihomoChildProcess process)
    {
        if (process.StandardOutput is TextReader output)
        {
            TrackBackgroundOperation("stdout", () => PumpOutputAsync(output, "stdout"));
        }

        if (process.StandardError is TextReader error)
        {
            TrackBackgroundOperation("stderr", () => PumpOutputAsync(error, "stderr"));
        }
    }

    private async Task PumpOutputAsync(TextReader reader, string category)
    {
        try
        {
            while (await reader.ReadLineAsync(_shutdownCancellation.Token).ConfigureAwait(false)
                is string line)
            {
                _runtimeLogs.Append(category, line);
            }
        }
        catch (OperationCanceledException) when (_shutdownCancellation.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
            _logs.Append(category, $"Output stream closed ({exception.GetType().Name}).");
        }
    }

    private void TrackBackgroundOperation(string operationName, Func<Task> operation)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operationName);
        ArgumentNullException.ThrowIfNull(operation);
        lock (_backgroundOperationsLock)
        {
            if (_backgroundOperationsSealed)
            {
                throw new InvalidOperationException(
                    "The mihomo service supervisor no longer accepts background operations.");
            }

            _backgroundOperations.RemoveWhere(static task => task.IsCompleted);
            Task trackedOperation = ObserveBackgroundOperationAsync(operationName, operation);
            _backgroundOperations.Add(trackedOperation);
        }
    }

    private async Task ObserveBackgroundOperationAsync(
        string operationName,
        Func<Task> operation)
    {
        try
        {
            await operation().ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (_shutdownCancellation.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            _logs.Append(
                "service",
                $"Background operation {operationName} failed ({exception.GetType().Name}).");
        }
    }

    private async Task SealAndDrainBackgroundOperationsAsync()
    {
        Task[] operations;
        lock (_backgroundOperationsLock)
        {
            _backgroundOperationsSealed = true;
            operations = _backgroundOperations.ToArray();
        }

        await Task.WhenAll(operations).ConfigureAwait(false);
        lock (_backgroundOperationsLock)
        {
            _backgroundOperations.Clear();
        }
    }
}
