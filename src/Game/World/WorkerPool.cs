using System;
using System.Collections.Concurrent;
using System.Threading;
using Godot;

namespace PrimalFrontier.Game.World;

/// <summary>
/// Dedicated background threads for world generation and meshing. Jobs are plain delegates; the
/// main thread decides priority by only keeping a bounded number of jobs queued at a time.
/// </summary>
public sealed class WorkerPool : IDisposable
{
    private readonly BlockingCollection<Action> _queue = new(new ConcurrentQueue<Action>());
    private readonly Thread[] _threads;
    private int _busy;

    public int ThreadCount => _threads.Length;
    public int Queued => _queue.Count;
    public int Busy => Volatile.Read(ref _busy);

    public WorkerPool(int threads)
    {
        _threads = new Thread[Math.Max(1, threads)];
        for (int i = 0; i < _threads.Length; i++)
        {
            _threads[i] = new Thread(Run)
            {
                IsBackground = true,
                Name = $"WorldWorker{i}",
                Priority = ThreadPriority.BelowNormal,
            };
            _threads[i].Start();
        }
    }

    public static int DefaultThreadCount() => Math.Clamp(System.Environment.ProcessorCount - 2, 1, 8);

    public void Enqueue(Action job) => _queue.Add(job);

    private void Run()
    {
        try
        {
            foreach (var job in _queue.GetConsumingEnumerable())
            {
                Interlocked.Increment(ref _busy);
                try
                {
                    job();
                }
                catch (Exception e)
                {
                    GD.PushError($"[Worker] Job failed: {e}");
                }
                finally
                {
                    Interlocked.Decrement(ref _busy);
                }
            }
        }
        catch (ObjectDisposedException)
        {
        }
    }

    public void Dispose()
    {
        _queue.CompleteAdding();
        foreach (var t in _threads) t.Join(2000);
        _queue.Dispose();
    }
}
