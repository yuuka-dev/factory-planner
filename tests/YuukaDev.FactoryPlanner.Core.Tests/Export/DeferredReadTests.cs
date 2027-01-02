namespace YuukaDev.FactoryPlanner.Core.Tests;

public class DeferredReadTests
{
    // 頼んでいなければ，どちらの段でも取れない
    [Fact]
    public void Take_WithoutRequest_ReturnsNothing()
    {
        var read = new DeferredRead<string>();

        Assert.False(read.TryTakeOnSync(out _));
        for (var frame = 0; frame < DeferredRead<string>.FallbackFrames * 2; frame++)
        {
            Assert.False(read.TryTakeOnFrame(out _));
        }
    }

    // 同期の段が来れば，そこで 1 回だけ取れる．あとは，何フレームたっても取れない
    [Fact]
    public void Sync_TakesExactlyOnce()
    {
        var read = new DeferredRead<string>();
        read.Request("Sample_area");
        Assert.False(read.TryTakeOnFrame(out _));

        Assert.True(read.TryTakeOnSync(out var request));
        Assert.Equal("Sample_area", request);
        Assert.False(read.TryTakeOnSync(out _));
        for (var frame = 0; frame < DeferredRead<string>.FallbackFrames * 2; frame++)
        {
            Assert.False(read.TryTakeOnFrame(out _));
        }
    }

    // 同期の段が来なければ，30 フレーム目に取れる．そのあとに来た同期の段では取れない
    [Fact]
    public void Frames_TakeOnThirtiethFrameExactlyOnce()
    {
        var read = new DeferredRead<string>();
        read.Request("Sample_area");

        for (var frame = 1; frame < 30; frame++)
        {
            Assert.False(read.TryTakeOnFrame(out _));
        }

        Assert.True(read.TryTakeOnFrame(out var request));
        Assert.Equal("Sample_area", request);
        Assert.False(read.TryTakeOnFrame(out _));
        Assert.False(read.TryTakeOnSync(out _));
    }

    // 頼み直すと，新しい方だけが残り，フレームは数え直す．頼む前のフレームは数えない
    [Fact]
    public void Request_ReplacesAndRestartsCount()
    {
        var read = new DeferredRead<string>();
        for (var frame = 0; frame < 100; frame++)
        {
            read.TryTakeOnFrame(out _);
        }

        read.Request("Sample_old");
        for (var frame = 1; frame < 30; frame++)
        {
            Assert.False(read.TryTakeOnFrame(out _));
        }

        read.Request("Sample_new");
        for (var frame = 1; frame < 30; frame++)
        {
            Assert.False(read.TryTakeOnFrame(out _));
        }

        Assert.True(read.TryTakeOnFrame(out var request));
        Assert.Equal("Sample_new", request);
    }

    // 取り下げた頼みは，取れない
    [Fact]
    public void Cancel_DropsRequest()
    {
        var read = new DeferredRead<string>();
        read.Request("Sample_area");

        read.Cancel();

        Assert.False(read.TryTakeOnSync(out _));
        for (var frame = 0; frame < DeferredRead<string>.FallbackFrames * 2; frame++)
        {
            Assert.False(read.TryTakeOnFrame(out _));
        }
    }
}
