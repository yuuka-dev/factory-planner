using System.Diagnostics;
using System.Windows.Threading;

namespace YuukaDev.FactoryPlanner.App.Tests;

/// <summary>
/// <see cref="Sta.Run(Action)"/> の中で，ディスパッチャを回しながら待つ（ほかのスレッドから戻される知らせを受けるため）．
/// </summary>
internal static class Pump
{
    /// <summary><paramref name="done"/> が true になるか，<paramref name="limit"/>（既定は 10 秒）がたつまで回す．</summary>
    /// <returns>true になったら true．</returns>
    public static bool Until(Func<bool> done, TimeSpan? limit = null)
    {
        var watch = Stopwatch.StartNew();
        while (!done())
        {
            if (watch.Elapsed > (limit ?? TimeSpan.FromSeconds(10)))
            {
                return false;
            }

            For(TimeSpan.FromMilliseconds(20));
        }

        return true;
    }

    /// <summary>指定の時間だけ回す．</summary>
    public static void For(TimeSpan duration)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = duration };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }
}
