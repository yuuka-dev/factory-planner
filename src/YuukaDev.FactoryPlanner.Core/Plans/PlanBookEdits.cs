namespace YuukaDev.FactoryPlanner.Core.Plans;

/// <summary>
/// タブの並びの編集．どの関数も，渡された並びは変えずに，新しい並びを返す．
/// 何も変わらないときは，渡された並びそのもの（同じインスタンス）を返す．
/// </summary>
public static class PlanBookEdits
{
    /// <summary>
    /// 右の端に，空の計画のタブを足す．
    /// ID は，消したタブのものを使い回さないように，毎回新しく作る（ファイルには書かない）．
    /// </summary>
    public static (PlanBook Book, string TabId) AddTab(PlanBook book, string name) => AddTab(book, name, Plan.Empty);

    /// <summary>右の端に，<paramref name="plan"/> を中身にしたタブを足す．ID の決まりは，空のタブを足すときと同じ．</summary>
    public static (PlanBook Book, string TabId) AddTab(PlanBook book, string name, Plan plan)
    {
        var id = "t" + Guid.NewGuid().ToString("N");
        return (new PlanBook(book.Tabs.Add(new PlanTab(id, name, plan))), id);
    }

    /// <summary>タブを消す．無い ID と，最後の 1 つは，何もしない．</summary>
    public static PlanBook RemoveTab(PlanBook book, string tabId)
    {
        var index = book.IndexOf(tabId);
        return index < 0 || book.Tabs.Count == 1 ? book : new PlanBook(book.Tabs.RemoveAt(index));
    }

    /// <summary>タブの名前を変える．無い ID は，何もしない．</summary>
    public static PlanBook RenameTab(PlanBook book, string tabId, string name)
    {
        var index = book.IndexOf(tabId);
        return index < 0 || book.Tabs[index].Name == name
            ? book
            : new PlanBook(book.Tabs.SetItem(index, book.Tabs[index] with { Name = name }));
    }

    /// <summary>タブの計画を入れ替える．ほかのタブは変わらない．無い ID と，同じインスタンスの計画は，何もしない．</summary>
    public static PlanBook SetPlan(PlanBook book, string tabId, Plan plan)
    {
        var index = book.IndexOf(tabId);
        return index < 0 || ReferenceEquals(book.Tabs[index].Plan, plan)
            ? book
            : new PlanBook(book.Tabs.SetItem(index, book.Tabs[index] with { Plan = plan }));
    }

    /// <summary>
    /// 元に戻す・やり直しで並びが <paramref name="before"/> から <paramref name="after"/> になったあとに，選ぶタブの ID．
    /// 同じタブかどうかは ID で，中身が変わったかは <see cref="PlanTab.Plan"/> のインスタンス（参照）で見る．
    /// </summary>
    /// <param name="activeId">それまで選んでいたタブの ID．</param>
    public static string ActiveAfter(PlanBook before, PlanBook after, string activeId)
    {
        // 1. 現れたタブ
        if (after.Tabs.Find(tab => before.FindTab(tab.Id) is null) is { } appeared)
        {
            return appeared.Id;
        }

        // 2. 中身が変わったタブ（選んでいるタブが変わったのなら，そのまま．ほかは，いちばん左）
        var changed = after.Tabs.FindAll(tab => !ReferenceEquals(tab.Plan, before.FindTab(tab.Id)!.Plan));
        if (!changed.IsEmpty)
        {
            return changed.Exists(tab => tab.Id == activeId) ? activeId : changed[0].Id;
        }

        // 3. 選んでいたタブが無くなったら，同じ位置のタブ（無ければ左隣）
        if (after.FindTab(activeId) is null)
        {
            return after.Tabs[Math.Clamp(before.IndexOf(activeId), 0, after.Tabs.Count - 1)].Id;
        }

        // 4. ほか（名前だけが変わったなど）は，切り替えない
        return activeId;
    }
}
