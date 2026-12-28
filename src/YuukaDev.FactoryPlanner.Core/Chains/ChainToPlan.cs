using YuukaDev.FactoryPlanner.Core.Numerics;
using YuukaDev.FactoryPlanner.Core.Plans;

namespace YuukaDev.FactoryPlanner.Core.Chains;

/// <summary>ラインの計算の結果を，計画の箱と線にする．</summary>
public static class ChainToPlan
{
    private const double ColumnWidth = 340;     // 深さ 1 段ごとに，左へずらす幅
    private const double GapBelow = 300;        // いまある箱のいちばん下との間
    private const double RowHeight = 220;       // 同じ深さの中で，下へずらす幅

    // 割り切れない量を書くときの，小数の桁数
    private const int Decimals = 6;

    /// <summary>
    /// 建てる数が 1 以上の工程を箱にして，計画に足し，割り当てに沿って線を引く．箱は，いまある箱の下に置き，深いほど左にする．
    /// 機械のレシピの工程は機械の箱（台数 = 建てる数），それ以外は手入力の箱（量は月あたり．電力は入れない）になる．
    /// 計算できていない結果と，足す工程が無いときは，<paramref name="plan"/> そのものを返す．
    /// </summary>
    /// <param name="plan">足す先の計画．</param>
    /// <param name="result">ラインの計算の結果．</param>
    /// <param name="manualTitle">手入力の箱の題を，建物の ID から作る．無ければ ID をそのまま題にする．</param>
    public static Plan Append(Plan plan, ChainResult result, Func<string, string>? manualTitle = null)
    {
        var steps = result.Steps.Where(step => step.Built >= 1).ToList();
        if (!result.IsSolved || steps.Count == 0)
        {
            return plan;
        }

        var top = plan.Nodes.IsEmpty ? 0 : plan.Nodes.Max(node => node.Y) + GapBelow;
        var rows = new Dictionary<int, int>();      // 深さ → そこに置いた箱の数
        var boxes = new List<(ChainStep Step, string NodeId)>();
        foreach (var step in steps)
        {
            var row = rows.GetValueOrDefault(step.Depth);
            rows[step.Depth] = row + 1;
            (plan, var id) = AddNode(plan, step, -step.Depth * ColumnWidth, top + row * RowHeight, manualTitle);
            boxes.Add((step, id));
        }

        foreach (var (step, id) in boxes)
        {
            foreach (var productId in step.AssignedProductIds.Where(product => product != ChainProducts.Electricity))
            {
                // 「作る」は，この箱の出口から，使う箱の入口へ．「処理する」は，出す箱の出口から，この箱の入口へ
                var isMaking = step.Process.NetOf(productId).Sign > 0;
                foreach (var (other, otherId) in boxes)
                {
                    var rates = isMaking ? other.Process.Inputs : other.Process.Outputs;
                    if (!rates.Any(rate => rate.ProductId == productId))
                    {
                        continue;
                    }

                    var from = new PortRef(isMaking ? id : otherId, productId);
                    var to = new PortRef(isMaking ? otherId : id, productId);
                    if (PlanEdits.CanAddLink(plan, from, to))    // 自分への線と，同じ線は引かない
                    {
                        plan = PlanEdits.AddLink(plan, from, to);
                    }
                }
            }
        }

        return plan;
    }

    // 量を 10 進の数にする．割り切れないときは丸め，decimal に入らない大きさは上限で止める．
    // 正の量が丸めで 0 にならないようにする（0 の目標は，読むときに落ちる）
    internal static decimal ToDecimal(Rational value)
    {
        if (value.TryToExactDecimal(out var exact))
        {
            return exact;
        }

        // 大きい数は，小数の桁を減らすと入ることがある
        for (var decimals = Decimals; decimals >= 0; decimals--)
        {
            try
            {
                var rounded = value.ToDecimalRounded(decimals);
                return rounded == 0 && value.Sign > 0 ? new decimal(1, 0, 0, false, Decimals) : rounded;
            }
            catch (OverflowException)
            {
                // 次の桁数で試す
            }
        }

        return value.Sign > 0 ? decimal.MaxValue : decimal.MinValue;
    }

    private static (Plan Plan, string NodeId) AddNode(Plan plan, ChainStep step, double x, double y,
        Func<string, string>? manualTitle)
    {
        var key = step.Process.Key;
        if (step.Process.IsMachineRecipe)
        {
            var count = (int)Math.Min(step.Built, int.MaxValue);
            return PlanEdits.AddMachineNode(plan, key.BuildingId, key.RecipeId, count, x, y);
        }

        return PlanEdits.AddManualNode(plan, manualTitle?.Invoke(key.BuildingId) ?? key.BuildingId,
            ManualRows(step.Inputs), ManualRows(step.Outputs), x, y);
    }

    private static IEnumerable<ManualItem> ManualRows(IEnumerable<ChainFlow> flows) =>
        flows.Where(flow => flow.ProductId != ChainProducts.Electricity)
            .Select(flow => new ManualItem(flow.ProductId, ToDecimal(flow.PerMonth)));
}
