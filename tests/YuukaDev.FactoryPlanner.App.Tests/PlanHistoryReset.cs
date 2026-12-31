namespace YuukaDev.FactoryPlanner.App.Tests;

/// <summary>テストで，計画 1 つを，名前の無いタブ 1 つの並びにして履歴に入れるための補助．</summary>
internal static class PlanHistoryReset
{
    /// <summary>履歴を空にし，<paramref name="plan"/> だけを持つ並びを，いまの値（保存した状態）にする．</summary>
    public static void Reset(this History<PlanBook> history, Plan plan) => history.Reset(PlanBook.Single(plan));
}
