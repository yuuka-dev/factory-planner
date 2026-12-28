using System.Collections.ObjectModel;

namespace YuukaDev.FactoryPlanner.App.Mvvm;

/// <summary>画面に結び付けた一覧を，作り直した並びに合わせる．</summary>
internal static class CollectionSync
{
    /// <summary>
    /// 一覧の中身を，<paramref name="items"/> の並びに合わせる．同じインスタンスは残し，要らないものを外し，並べ替え，足りないものを差し込む．
    /// 全部を入れ直すと，画面の部品が作り直されるため．<paramref name="items"/> に，同じインスタンスを 2 回入れないこと．
    /// </summary>
    internal static void Reconcile<T>(ObservableCollection<T> target, IReadOnlyList<T> items)
        where T : class
    {
        var wanted = items.ToHashSet();
        for (var i = target.Count - 1; i >= 0; i--)
        {
            if (!wanted.Contains(target[i]))
            {
                target.RemoveAt(i);
            }
        }

        for (var i = 0; i < items.Count; i++)
        {
            if (i < target.Count && ReferenceEquals(target[i], items[i]))
            {
                continue;
            }

            var current = target.IndexOf(items[i]);
            if (current < 0)
            {
                target.Insert(i, items[i]);
            }
            else
            {
                target.Move(current, i);
            }
        }
    }
}
