namespace YuukaDev.FactoryPlanner.Core.Plans;

/// <summary>
/// 計画の，元に戻す・やり直しの履歴．画面の編集は，すべてここを通る．
/// 計画は変えられない値なので，履歴は計画のインスタンスの並びで持つ（写しは作らない）．
/// 同じ計画かどうかは，中身ではなく，インスタンス（参照）で見る．
/// </summary>
public sealed class PlanHistory
{
    // どちらも，いまの計画にいちばん近いものが上．数の上限は付けない．
    private readonly Stack<Plan> _undo = new();
    private readonly Stack<Plan> _redo = new();

    // 最後に「保存した」と印を付けた計画．
    private Plan _saved;

    /// <summary><paramref name="initial"/> を，いまの計画（保存した状態）として始める．</summary>
    public PlanHistory(Plan initial)
    {
        Current = initial;
        _saved = initial;
    }

    /// <summary>
    /// <see cref="Current"/>・<see cref="CanUndo"/>・<see cref="CanRedo"/>・<see cref="IsDirty"/> のどれかが変わったときに，
    /// 1 回の操作につき 1 回上がる．
    /// </summary>
    public event EventHandler? Changed;

    /// <summary>いまの計画．</summary>
    public Plan Current { get; private set; }

    /// <summary>元に戻せるか．</summary>
    public bool CanUndo => _undo.Count > 0;

    /// <summary>やり直せるか．</summary>
    public bool CanRedo => _redo.Count > 0;

    /// <summary>いまの計画が，最後に「保存した」と印を付けた計画と違うか．</summary>
    public bool IsDirty => !ReferenceEquals(Current, _saved);

    /// <summary>
    /// 編集した後の計画を，1 回の操作として積む（元に戻す 1 回で，この呼び出しの前に戻る）．やり直しの履歴は捨てる．
    /// <paramref name="next"/> がいまの計画と同じインスタンスなら，何もしない．
    /// </summary>
    public void Apply(Plan next)
    {
        if (ReferenceEquals(next, Current))
        {
            return;
        }

        _undo.Push(Current);
        _redo.Clear();
        Current = next;
        RaiseChanged();
    }

    /// <summary>1 回ぶん前の計画に戻す．戻せなければ，何もせずに false．</summary>
    public bool Undo() => Step(_undo, _redo);

    /// <summary>元に戻した操作を，1 回ぶんやり直す．やり直せなければ，何もせずに false．</summary>
    public bool Redo() => Step(_redo, _undo);

    /// <summary>いまの計画を「保存した」とする．</summary>
    public void MarkSaved()
    {
        if (!IsDirty)
        {
            return;
        }

        _saved = Current;
        RaiseChanged();
    }

    /// <summary>新規・開く: 履歴を空にし，<paramref name="plan"/> を，いまの計画（保存した状態）にする．</summary>
    public void Reset(Plan plan)
    {
        var changed = !ReferenceEquals(plan, Current) || CanUndo || CanRedo || IsDirty;
        _undo.Clear();
        _redo.Clear();
        Current = plan;
        _saved = plan;
        if (changed)
        {
            RaiseChanged();
        }
    }

    // from の上の計画をいまの計画にして，それまでの計画を to に積む（元に戻す・やり直しは，向きが違うだけ）．
    private bool Step(Stack<Plan> from, Stack<Plan> to)
    {
        if (!from.TryPop(out var plan))
        {
            return false;
        }

        to.Push(Current);
        Current = plan;
        RaiseChanged();
        return true;
    }

    private void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);
}
