using System.Threading;

namespace ClashSharp.Model;

/// <summary>One measurement batch. Workers increment completed rows, the UI samples them without queuing per-node callbacks.</summary>
internal sealed class ProxyLatencyProgress
{
    private int _completed;
    private int _total;

    internal int Total => Volatile.Read(ref _total);

    internal int Completed => Volatile.Read(ref _completed);

    internal void Begin(int total) => Volatile.Write(ref _total, total);

    internal void CompleteRows(int count) => Interlocked.Add(ref _completed, count);
}
