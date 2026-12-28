using System.Diagnostics;
using System.Runtime.ExceptionServices;

namespace Folikon.Core.Tests;

/// <summary>Runs code as it would run on a busy server.</summary>
internal static class Limits
{
    private const int UsualStack = 1024 * 1024;

    /// <summary>Runs something on a thread, and fails if it needs too much time or memory.</summary>
    /// <param name="action">What to run.</param>
    /// <param name="megabytes">The most memory it may use at the same time.</param>
    /// <param name="seconds">The most time it may need. This leaves some for computers that are slow or busy.</param>
    public static void Check(Action action, double megabytes = 150, double seconds = 10)
    {
        GC.Collect();
        var (most, before, isDone) = (0L, InUse(), false);
        var watcher = new Thread(() =>
        {
            while (!Volatile.Read(ref isDone))
            {
                // Only what is really in use counts, not what is waiting to be cleaned up. Everything else stops for this, so there have to be breaks.
                var start = Stopwatch.GetTimestamp();
                GC.Collect();
                most = Math.Max(most, InUse() - before);
                Thread.Sleep(TimeSpan.FromMilliseconds(5) + 4 * Stopwatch.GetElapsedTime(start));
            }
        });
        var clock = Stopwatch.StartNew();
        watcher.Start();
        var failure = OnStack(UsualStack, action);
        var elapsed = clock.Elapsed;
        Volatile.Write(ref isDone, true);
        watcher.Join();
        failure?.Throw();
        TestContext.Current.TestOutputHelper?.WriteLine($"{elapsed.TotalSeconds:0.00} s, {most / 1e6:0} MB");
        Assert.True(elapsed < TimeSpan.FromSeconds(seconds), $"Took {elapsed}.");
        Assert.True(most < megabytes * 1e6, $"Used {most / 1e6:0} MB.");
    }

    /// <summary>
    /// The memory that was still in use at the end of the last complete collection. GC.GetTotalMemory also counts what was added
    /// since then, which doubled the result on a computer with few cores.
    /// </summary>
    public static long InUse()
    {
        var last = GC.GetGCMemoryInfo(GCKind.FullBlocking);
        return last.HeapSizeBytes - last.FragmentedBytes;
    }

    /// <summary>Runs something on a thread with this stack. Returns the error, if there is one.</summary>
    public static ExceptionDispatchInfo? OnStack(int size, Action action)
    {
        ExceptionDispatchInfo? failure = null;
        var worker = new Thread(() => { try { action(); } catch (Exception e) { failure = ExceptionDispatchInfo.Capture(e); } }, size);
        worker.Start();
        worker.Join();
        return failure;
    }
}
