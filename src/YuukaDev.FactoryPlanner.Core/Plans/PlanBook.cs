using System.Collections.Immutable;

namespace YuukaDev.FactoryPlanner.Core.Plans;

/// <summary>タブ 1 つ（計画 1 つと，その名前）．</summary>
/// <param name="Id">タブの ID．並びの中で重ならない．履歴をまたいで同じタブを見分けるのに使う．</param>
/// <param name="Name">タブの名前．空のこともある．</param>
/// <param name="Plan">タブの中身の計画．</param>
public sealed record PlanTab(string Id, string Name, Plan Plan);

/// <summary>タブの並び．タブは 1 つ以上で，ID が重ならない．中身は変えられない．編集は，<see cref="PlanBookEdits"/> が新しい並びを返す．</summary>
public sealed record PlanBook
{
    /// <summary>ファイルを読んだときや，新しく始めたときの，最初のタブの ID．</summary>
    public const string FirstTabId = "t1";

    /// <summary>タブの並びから作る．</summary>
    /// <exception cref="ArgumentException">タブが無いか，ID が重なっている．</exception>
    public PlanBook(ImmutableList<PlanTab> tabs)
    {
        if (tabs.IsEmpty)
        {
            throw new ArgumentException("タブが 1 つもありません．", nameof(tabs));
        }

        if (tabs.Select(tab => tab.Id).Distinct(StringComparer.Ordinal).Count() != tabs.Count)
        {
            throw new ArgumentException("タブの ID が重なっています．", nameof(tabs));
        }

        Tabs = tabs;
    }

    /// <summary>左からの順のタブ．</summary>
    public ImmutableList<PlanTab> Tabs { get; }

    /// <summary>名前の無い，空の計画のタブ 1 つ．いつも同じインスタンス．</summary>
    public static PlanBook Empty { get; } = Single(Plan.Empty);

    /// <summary>名前の無いタブ 1 つ（ID は <see cref="FirstTabId"/>）．</summary>
    public static PlanBook Single(Plan plan) => new([new PlanTab(FirstTabId, "", plan)]);

    /// <summary>ID が一致するタブ．無ければ null．</summary>
    public PlanTab? FindTab(string id) => Tabs.Find(tab => tab.Id == id);

    /// <summary>ID が一致するタブの位置（0 から）．無ければ -1．</summary>
    public int IndexOf(string id) => Tabs.FindIndex(tab => tab.Id == id);
}
