namespace YuukaDev.FactoryPlanner.App.Tests;

/// <summary>
/// テストで，計画を短く作るための補助．中身は Core の <see cref="PlanEdits"/> を呼ぶだけ．
/// </summary>
public static class Plans
{
    /// <summary>機械の箱を足す．</summary>
    /// <param name="plan">もとの計画．</param>
    /// <param name="buildingId">建物の ID．</param>
    /// <param name="recipeId">レシピの ID．</param>
    /// <param name="count">台数．</param>
    /// <param name="x">置く場所（横）．</param>
    /// <param name="y">置く場所（縦）．</param>
    /// <returns>足したあとの計画と，足した箱の ID．</returns>
    public static (Plan Plan, string Id) Machine(Plan plan, string buildingId, string recipeId, int count = 1,
        double x = 0, double y = 0)
    {
        var (next, id) = PlanEdits.AddMachineNode(plan, buildingId, recipeId, count, x, y);
        return (next, id);
    }

    /// <summary>
    /// 手入力の箱を足す．出力と入力は，<c>"Sample_Ore:60, Sample_Fuel:2.5"</c> の形（製品の ID と，月あたりの量．空なら無し）．
    /// </summary>
    /// <param name="plan">もとの計画．</param>
    /// <param name="title">箱の題．</param>
    /// <param name="outputs">出力．</param>
    /// <param name="inputs">入力．</param>
    /// <param name="x">置く場所（横）．</param>
    /// <param name="y">置く場所（縦）．</param>
    /// <returns>足したあとの計画と，足した箱の ID．</returns>
    public static (Plan Plan, string Id) Manual(Plan plan, string title, string outputs = "", string inputs = "",
        double x = 0, double y = 0)
    {
        var (next, id) = PlanEdits.AddManualNode(plan, title, Items(inputs), Items(outputs), x, y);
        return (next, id);
    }

    /// <summary>箱 <paramref name="fromId"/> の出口から，箱 <paramref name="toId"/> の入口へ，製品 <paramref name="productId"/> の線を足す．</summary>
    /// <param name="plan">もとの計画．</param>
    /// <param name="fromId">出す側の箱の ID．</param>
    /// <param name="toId">受ける側の箱の ID．</param>
    /// <param name="productId">製品の ID．</param>
    /// <returns>足したあとの計画．</returns>
    public static Plan Link(Plan plan, string fromId, string toId, string productId) =>
        PlanEdits.AddLink(plan, new PortRef(fromId, productId), new PortRef(toId, productId));

    /// <summary><c>"ID:量, ID:量"</c> の形を，行の並びにする．</summary>
    private static ImmutableList<ManualItem> Items(string text)
    {
        var items = ImmutableList.CreateBuilder<ManualItem>();
        foreach (var part in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var pair = part.Split(':', StringSplitOptions.TrimEntries);
            if (pair.Length != 2)
            {
                throw new ArgumentException($"「製品の ID:量」の形ではありません: {part}", nameof(text));
            }

            items.Add(new ManualItem(pair[0], decimal.Parse(pair[1], CultureInfo.InvariantCulture)));
        }

        return items.ToImmutable();
    }
}
