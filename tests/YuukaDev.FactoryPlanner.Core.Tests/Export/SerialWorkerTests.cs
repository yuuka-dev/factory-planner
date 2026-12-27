namespace YuukaDev.FactoryPlanner.Core.Tests;

public class SerialWorkerTests
{
    // 渡した順に，呼び出し側とは別の，専用のスレッドで動く
    [Fact]
    public void Post_RunsInOrder_OnAnotherThread()
    {
        var errors = new List<Exception>();
        var order = new List<int>();
        var threadIds = new HashSet<int>();
        var isBackground = false;
        string? threadName = null;
        using var worker = new SerialWorker(errors.Add);

        for (var i = 0; i < 100; i++)
        {
            var number = i;
            worker.Post(() =>
            {
                order.Add(number);
                threadIds.Add(Environment.CurrentManagedThreadId);
                isBackground = Thread.CurrentThread.IsBackground;
                threadName = Thread.CurrentThread.Name;
            });
        }

        Assert.True(worker.WaitUntilIdle(5000));
        Assert.Equal(Enumerable.Range(0, 100), order);
        Assert.NotEqual(Environment.CurrentManagedThreadId, Assert.Single(threadIds));
        // 前面のスレッドだと，ゲームの終了を止めてしまう．
        Assert.True(isBackground);
        Assert.Equal("FactoryPlannerExport writer", threadName);
        Assert.Empty(errors);
    }

    // 仕事の例外は onError に渡り，次の仕事も動く
    [Fact]
    public void Post_ExceptionGoesToOnError_AndWorkContinues()
    {
        var errors = new List<Exception>();
        var ran = new List<int>();
        var failure = new InvalidOperationException("Sample_failure");
        using var worker = new SerialWorker(errors.Add);

        worker.Post(() => ran.Add(1));
        worker.Post(() => throw failure);
        worker.Post(() => ran.Add(3));

        Assert.True(worker.WaitUntilIdle(5000));
        Assert.Same(failure, Assert.Single(errors));
        Assert.Equal([1, 3], ran);
    }

    // onError 自身が例外を出しても，次の仕事は動く
    [Fact]
    public void OnErrorThrows_WorkContinues()
    {
        var ran = false;
        using var worker = new SerialWorker(_ => throw new InvalidOperationException("Sample_onError"));

        worker.Post(() => throw new InvalidOperationException("Sample_work"));
        worker.Post(() => ran = true);

        Assert.True(worker.WaitUntilIdle(5000));
        Assert.True(ran);
    }

    // Dispose のあとに渡した仕事は，例外も出さずに捨てる
    [Fact]
    public void Post_AfterDispose_IsIgnored()
    {
        var ran = false;
        var worker = new SerialWorker(_ => { });
        worker.Dispose();

        worker.Post(() => ran = true);

        Assert.True(worker.WaitUntilIdle(5000));
        Assert.False(ran);
    }

    // Dispose は待たずに戻る．すでに渡した仕事は，そのあとも済ませる
    [Fact]
    public void Dispose_DoesNotWait_AndFinishesPostedWork()
    {
        var cancel = TestContext.Current.CancellationToken;
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var finished = 0;
        var worker = new SerialWorker(_ => { });
        worker.Post(() =>
        {
            started.Set();
            release.Wait(5000, cancel);
            Interlocked.Increment(ref finished);
        });
        Assert.True(started.Wait(5000, cancel));
        for (var i = 0; i < 5; i++)
        {
            worker.Post(() => Interlocked.Increment(ref finished));
        }

        worker.Dispose();

        // Dispose が仕事の終わりを待っていたら，ここで 0 ではなくなる．
        Assert.Equal(0, Volatile.Read(ref finished));
        release.Set();
        Assert.True(worker.WaitUntilIdle(5000));
        Assert.Equal(6, Volatile.Read(ref finished));
    }

    // Dispose は 2 回呼んでもよい
    [Fact]
    public void Dispose_Twice_IsFine()
    {
        var worker = new SerialWorker(_ => { });

        worker.Dispose();
        worker.Dispose();
    }

    // 仕事が動いている間の WaitUntilIdle は時間切れになり，終われば true になる
    [Fact]
    public void WaitUntilIdle_TimesOut_WhileWorkRuns()
    {
        var cancel = TestContext.Current.CancellationToken;
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var worker = new SerialWorker(_ => { });
        worker.Post(() =>
        {
            started.Set();
            release.Wait(5000, cancel);
        });
        // 仕事が取り出されて動いている状態にする（待ち行列に残っているだけの状態と区別する）．
        Assert.True(started.Wait(5000, cancel));

        Assert.False(worker.WaitUntilIdle(50));
        release.Set();
        Assert.True(worker.WaitUntilIdle(5000));
    }
}
