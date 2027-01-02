using YuukaDev.FactoryPlanner.Core.Datasets;
using YuukaDev.FactoryPlanner.Core.Plans;

namespace YuukaDev.FactoryPlanner.Core.Imports;

/// <summary>取り込みを計画にした結果．</summary>
/// <param name="Plan">箱と線を置いて並べた計画．</param>
/// <param name="Boxes">置いた箱の数．</param>
/// <param name="Links">置いた線の数．</param>
/// <param name="DroppedBoxes">データセットに無くて捨てた箱の数．</param>
/// <param name="DroppedLinks">置けなくて捨てた線の数．</param>
public sealed record ImportResult(Plan Plan, int Boxes, int Links, int DroppedBoxes, int DroppedLinks);

/// <summary>取り込み（<see cref="FactoryImport"/>）を，計画（箱と線）にする．データセットと合わない箱と線は捨てる．</summary>
public static class ImportToPlan
{
    /// <summary>
    /// 新しい計画を組み立てて，<see cref="PlanLayout.Arrange"/> で並べる．集落とラインの入力は空のまま．
    /// 同じ入力なら，同じ計画になる（箱の ID も同じ）．
    /// </summary>
    /// <param name="import">読み込んだ取り込み．</param>
    /// <param name="dataset">開いているデータセット．</param>
    /// <param name="sizeOf">箱の大きさ（並べるのに使う）．</param>
    public static ImportResult Build(FactoryImport import, Dataset dataset,
        Func<PlanNode, (double Width, double Height)> sizeOf)
    {
        var plan = Plan.Empty;

        // 取り込みの中の箱の番号 → 置けた箱の ID と，そのレシピ
        var placed = new Dictionary<int, (string NodeId, Recipe Recipe)>();
        for (var i = 0; i < import.Boxes.Length; i++)
        {
            var box = import.Boxes[i];
            if (dataset.FindBuilding(box.BuildingId)?.FindRecipe(box.RecipeId) is not { } recipe)
            {
                continue;
            }

            // 台数の上限は，計画ファイルが読める上限（int の最大）と同じなので，そのまま入る
            (plan, var nodeId) = PlanEdits.AddMachineNode(plan, box.BuildingId, box.RecipeId, box.Count, 0, 0);
            placed.Add(i, (nodeId, recipe));
        }

        var links = 0;
        foreach (var link in import.Links)
        {
            if (!placed.TryGetValue(link.From, out var source) || !placed.TryGetValue(link.To, out var target)
                || !source.Recipe.Outputs.Any(item => item.ProductId == link.ProductId)
                || !target.Recipe.Inputs.Any(item => item.ProductId == link.ProductId))
            {
                continue;
            }

            var from = new PortRef(source.NodeId, link.ProductId);
            var to = new PortRef(target.NodeId, link.ProductId);
            if (PlanEdits.CanAddLink(plan, from, to))
            {
                plan = PlanEdits.AddLink(plan, from, to);
                links++;
            }
        }

        plan = PlanEdits.MoveNodes(plan, PlanLayout.Arrange(plan, sizeOf));
        return new ImportResult(plan, placed.Count, links,
            import.Boxes.Length - placed.Count, import.Links.Length - links);
    }
}
