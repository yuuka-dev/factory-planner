using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace YuukaDev.FactoryPlanner.Export;

/// <summary>仕事を，渡された順に，1 つずつ動かす係．</summary>
public interface IBackgroundWorker
{
    /// <summary>仕事を渡す．渡した順に，1 つずつ動かす．</summary>
    /// <param name="work">動かす仕事．</param>
    void Post(Action work);
}

/// <summary>
/// 専用のスレッド 1 本で，渡された仕事を順に動かす（ファイルの書き込みで，ゲームを待たせないため）．
/// スレッドはバックグラウンドなので，仕事が残っていても，ゲームの終了は止めない（残りは打ち切られる）．
/// </summary>
public sealed class SerialWorker : IBackgroundWorker, IDisposable
{
    private readonly object _gate = new();
    private readonly Queue<Action> _queue = new();
    private readonly Action<Exception> _onError;

    // _queue と下の 2 つは，_gate の lock の中で読み書きする．
    private bool _busy; // 取り出した仕事を動かしている最中か
    private bool _disposed;

    /// <summary>専用のスレッドを起こす．</summary>
    /// <param name="onError">仕事が出した例外の受け取り先．専用のスレッドで呼ぶ．</param>
    public SerialWorker(Action<Exception> onError)
    {
        _onError = onError ?? throw new ArgumentNullException(nameof(onError));
        new Thread(Run) { IsBackground = true, Name = "FactoryPlannerExport writer" }.Start();
    }

    /// <summary>仕事を渡して，すぐに戻る．<see cref="Dispose"/> のあとに渡した仕事は，何もせずに捨てる．</summary>
    /// <param name="work">動かす仕事．</param>
    public void Post(Action work)
    {
        if (work is null)
        {
            throw new ArgumentNullException(nameof(work));
        }

        lock (_gate)
        {
            if (!_disposed)
            {
                _queue.Enqueue(work);
                Monitor.PulseAll(_gate);
            }
        }
    }

    /// <summary>渡された仕事が，動いている最中のものも含めて，全部終わるまで待つ．テストと確かめのための入口．</summary>
    /// <param name="timeoutMilliseconds">待つ時間の上限（ミリ秒）．0 以下なら，待たずに，いまの状態を返す．</param>
    /// <returns>全部終わっていれば true．時間切れなら false．</returns>
    public bool WaitUntilIdle(int timeoutMilliseconds)
    {
        var watch = Stopwatch.StartNew();
        lock (_gate)
        {
            while (_busy || _queue.Count > 0)
            {
                var remaining = timeoutMilliseconds - watch.ElapsedMilliseconds;
                if (remaining <= 0)
                {
                    return false;
                }

                Monitor.Wait(_gate, (int)remaining);
            }

            return true;
        }
    }

    /// <summary>
    /// 新しい仕事の受け付けをやめて，待たずに戻る（ゲームの終了を止めないため）．
    /// すでに渡された仕事は，スレッドが済ませてから終わる．何回呼んでもよい．
    /// </summary>
    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            Monitor.PulseAll(_gate);
        }
    }

    private void Run()
    {
        while (true)
        {
            Action work;
            lock (_gate)
            {
                while (_queue.Count == 0)
                {
                    if (_disposed)
                    {
                        return;
                    }

                    Monitor.Wait(_gate);
                }

                work = _queue.Dequeue();
                _busy = true;
            }

            // 仕事は lock の外で動かす（動いている間も，Post と Dispose が戻れるように）．
            Execute(work);

            lock (_gate)
            {
                _busy = false;
                Monitor.PulseAll(_gate);
            }
        }
    }

    // 例外がスレッドの外へ出ると，以後の仕事が動かせないので，ここで全部受ける．
    private void Execute(Action work)
    {
        try
        {
            work();
        }
        catch (Exception e)
        {
            try
            {
                _onError(e);
            }
            catch (Exception)
            {
                // 受け取り先まで失敗したら，知らせる先が無い．次の仕事は動かす．
            }
        }
    }
}
