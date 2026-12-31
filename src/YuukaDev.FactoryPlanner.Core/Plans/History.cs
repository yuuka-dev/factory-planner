namespace YuukaDev.FactoryPlanner.Core.Plans;

/// <summary>
/// 元に戻す・やり直しの履歴．画面の編集は，すべてここを通る．
/// 値は変えられないものとして，履歴はインスタンスの並びで持つ（写しは作らない）．
/// 同じ値かどうかは，中身ではなく，インスタンス（参照）で見る．
/// </summary>
/// <typeparam name="T">積む値の型．中身を変えられない型にする．</typeparam>
public sealed class History<T>
    where T : class
{
    // どちらも，いまの値にいちばん近いものが上．数の上限は付けない．
    private readonly Stack<T> _undo = new();
    private readonly Stack<T> _redo = new();

    // 最後に「保存した」と印を付けた値．
    private T _saved;

    /// <summary><paramref name="initial"/> を，いまの値（保存した状態）として始める．</summary>
    public History(T initial)
    {
        Current = initial;
        _saved = initial;
    }

    /// <summary>
    /// <see cref="Current"/>・<see cref="CanUndo"/>・<see cref="CanRedo"/>・<see cref="IsDirty"/> のどれかが変わったときに，
    /// 1 回の操作につき 1 回上がる．
    /// </summary>
    public event EventHandler? Changed;

    /// <summary>いまの値．</summary>
    public T Current { get; private set; }

    /// <summary>元に戻せるか．</summary>
    public bool CanUndo => _undo.Count > 0;

    /// <summary>やり直せるか．</summary>
    public bool CanRedo => _redo.Count > 0;

    /// <summary>いまの値が，最後に「保存した」と印を付けた値と違うか．</summary>
    public bool IsDirty => !ReferenceEquals(Current, _saved);

    /// <summary>
    /// 編集した後の値を，1 回の操作として積む（元に戻す 1 回で，この呼び出しの前に戻る）．やり直しの履歴は捨てる．
    /// <paramref name="next"/> がいまの値と同じインスタンスなら，何もしない．
    /// </summary>
    public void Apply(T next)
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

    /// <summary>1 回ぶん前の値に戻す．戻せなければ，何もせずに false．</summary>
    public bool Undo() => Step(_undo, _redo);

    /// <summary>元に戻した操作を，1 回ぶんやり直す．やり直せなければ，何もせずに false．</summary>
    public bool Redo() => Step(_redo, _undo);

    /// <summary>いまの値を「保存した」とする．</summary>
    public void MarkSaved()
    {
        if (!IsDirty)
        {
            return;
        }

        _saved = Current;
        RaiseChanged();
    }

    /// <summary>新規・開く: 履歴を空にし，<paramref name="value"/> を，いまの値（保存した状態）にする．</summary>
    public void Reset(T value)
    {
        var changed = !ReferenceEquals(value, Current) || CanUndo || CanRedo || IsDirty;
        _undo.Clear();
        _redo.Clear();
        Current = value;
        _saved = value;
        if (changed)
        {
            RaiseChanged();
        }
    }

    // from の上の値をいまの値にして，それまでの値を to に積む（元に戻す・やり直しは，向きが違うだけ）．
    private bool Step(Stack<T> from, Stack<T> to)
    {
        if (!from.TryPop(out var value))
        {
            return false;
        }

        to.Push(Current);
        Current = value;
        RaiseChanged();
        return true;
    }

    private void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);
}
