namespace YuukaDev.FactoryPlanner.Export;

/// <summary>
/// 同期の段まで待つ読み取りの頼み．1 つの頼みは，同期の段か，同期の段が来ないときの入力の段の，どちらかで 1 回だけ取れる．
/// </summary>
/// <remarks>lock は持たない．どのメンバーも，同じ 1 つのスレッドから呼ぶ．</remarks>
/// <typeparam name="T">頼みの中身．</typeparam>
public sealed class DeferredRead<T>
{
    /// <summary>
    /// 同期の段が来ないまま，入力の段がこの数だけ過ぎたら，入力の段で読む．
    /// それだけ長く同期が来ないのは，シミュレーションが進んでいないときなので，同期の段の外で読んでも安全．
    /// シミュレーションが進んでいれば，同期の段は 30 フレームよりずっと前に来る．
    /// </summary>
    public const int FallbackFrames = 30;

    private T _request = default!;
    private bool _pending;
    private int _frames;

    /// <summary>頼む．前の頼みが残っていれば置き換えて，フレームは数え直す．</summary>
    public void Request(T request)
    {
        _request = request;
        _pending = true;
        _frames = 0;
    }

    /// <summary>同期の段で呼ぶ．頼みがあれば取り出して true．</summary>
    public bool TryTakeOnSync(out T request) => TryTake(out request);

    /// <summary>
    /// 入力の段で，毎フレーム呼ぶ．頼みがあるまま <see cref="FallbackFrames"/> 回目になったら，取り出して true．
    /// </summary>
    public bool TryTakeOnFrame(out T request)
    {
        if (_pending && ++_frames >= FallbackFrames)
        {
            return TryTake(out request);
        }

        request = default!;
        return false;
    }

    /// <summary>頼みを取り下げる．</summary>
    public void Cancel() => TryTake(out _);

    // 読む前に取り下げる（読むのに失敗しても，繰り返さないように）
    private bool TryTake(out T request)
    {
        request = _request;
        var had = _pending;
        _request = default!;
        _pending = false;
        return had;
    }
}
