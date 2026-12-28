using YuukaDev.FactoryPlanner.Core.Numerics;
using YuukaDev.FactoryPlanner.Core.Plans;

namespace YuukaDev.FactoryPlanner.Core.Chains;

/// <summary>ラインの計算の結果を，計画の箱と線にする．</summary>
public static class ChainToPlan
{
    private const double ColumnWidth = 340;     // 列の間隔
    private const double GapBelow = 300;        // いまある箱のいちばん下との間
    private const double RowHeight = 220;       // 同じ列の中で，下へずらす幅

    // 割り切れない量を書くときの，小数の桁数
    private const int Decimals = 6;

    /// <summary>
    /// 建てる数が 1 以上の工程を箱にして，計画に足し，線を引く．箱は，いまある箱の下に置く．列は線の向きに沿って決め，作る箱が左，使う箱が右（目標の箱はできるだけ右）．
    /// 線が輪になるときは，戻る線が右から左へ向く．
    /// 線は，足した箱どうしで，入力の製品を出す箱の全部から引く（副産物も含む．電力は引かない）．
    /// 機械のレシピの工程は機械の箱（台数 = 建てる数），それ以外は手入力の箱（量は月あたり．電力は入れない）になる．
    /// 計算できていない結果と，足す工程が無いときは，<paramref name="plan"/> そのものを返す．
    /// </summary>
    /// <param name="plan">足す先の計画．</param>
    /// <param name="result">ラインの計算の結果．</param>
    /// <param name="manualTitle">手入力の箱の題を，工程（建物とレシピの ID）から作る．無ければ建物の ID をそのまま題にする．</param>
    public static Plan Append(Plan plan, ChainResult result, Func<ProcessKey, string>? manualTitle = null)
    {
        var steps = result.Steps.Where(step => step.Built >= 1).ToList();
        if (!result.IsSolved || steps.Count == 0)
        {
            return plan;
        }

        var links = Links(steps);
        var places = Places(steps, links);
        var top = plan.Nodes.IsEmpty ? 0 : plan.Nodes.Max(node => node.Y) + GapBelow;
        var rows = new Dictionary<int, int>();      // 列 → そこに置いた箱の数
        var ids = new string[steps.Count];
        for (var i = 0; i < steps.Count; i++)
        {
            var row = rows.GetValueOrDefault(places[i]);
            rows[places[i]] = row + 1;
            (plan, ids[i]) = AddNode(plan, steps[i], places[i] * ColumnWidth, top + row * RowHeight, manualTitle);
        }

        foreach (var (maker, user, productId) in links)
        {
            var from = new PortRef(ids[maker], productId);
            var to = new PortRef(ids[user], productId);
            if (PlanEdits.CanAddLink(plan, from, to))    // 同じ線は引かない
            {
                plan = PlanEdits.AddLink(plan, from, to);
            }
        }

        return plan;
    }

    // 引く線（番号は steps の中の位置）: 入力の製品を出す箱の全部（割り当てた工程も，副産物として出す工程も）から引く．
    // 自分へは引かない．順は，使う側の箱 → その入力の製品 → 出す側の箱
    private static List<(int Maker, int User, string ProductId)> Links(List<ChainStep> steps)
    {
        var links = new List<(int Maker, int User, string ProductId)>();
        for (var user = 0; user < steps.Count; user++)
        {
            foreach (var productId in steps[user].Process.Inputs.Select(rate => rate.ProductId)
                .Where(product => product != ChainProducts.Electricity))
            {
                for (var maker = 0; maker < steps.Count; maker++)
                {
                    if (maker != user && steps[maker].Process.Outputs.Any(rate => rate.ProductId == productId))
                    {
                        links.Add((maker, user, productId));
                    }
                }
            }
        }

        return links;
    }

    // 箱ごとの列．いちばん右が 0 で，左へ行くほど小さい．
    // 列は，左の端からの，線をたどったいちばん長い道のり．目標の箱（深さ 0）は，先につながる箱が入る範囲で右へ寄せる．
    // 線の無い箱は，深さのぶん左に置く
    private static int[] Places(List<ChainStep> steps, List<(int Maker, int User, string ProductId)> links)
    {
        var makers = steps.Select(_ => new List<int>()).ToArray();    // 箱 → その箱へ線を引く箱
        var linked = new bool[steps.Count];
        foreach (var (maker, user, _) in links)
        {
            makers[user].Add(maker);
            linked[maker] = linked[user] = true;
        }

        var (order, forward) = BreakCycles(makers);
        var columns = new int[steps.Count];
        foreach (var box in order)
        {
            columns[box] = forward[box].Select(maker => columns[maker] + 1).DefaultIfEmpty(0).Max();
        }

        var last = columns.Max();
        var heights = new int[steps.Count];     // 右の端の箱までの，いちばん長い道のり
        foreach (var box in Enumerable.Reverse(order))
        {
            foreach (var maker in forward[box])
            {
                heights[maker] = Math.Max(heights[maker], heights[box] + 1);
            }
        }

        // 目標の箱を右へ寄せると，その先の箱も右へずれる（右の端は超えない）
        foreach (var box in order)
        {
            var start = steps[box].Depth == 0 ? last - heights[box] : columns[box];
            columns[box] = forward[box].Select(maker => columns[maker] + 1).Append(start).Max();
        }

        return [.. steps.Select((step, box) => linked[box] ? columns[box] - last : -step.Depth)];
    }

    // 輪を切る: 箱の順に，線を使う側から作る側へ深さ優先でたどり，たどっている途中の箱へ戻る線を外す．
    // 目標の箱が先に並ぶので，輪の中では，目標の箱から出る線が「戻る線」になる．
    // Order は作る側が必ず先になる並び，Forward は残した線（箱 → その箱へ線を引く箱）
    private static (List<int> Order, List<int>[] Forward) BreakCycles(List<int>[] makers)
    {
        var order = new List<int>();
        var forward = makers.Select(_ => new List<int>()).ToArray();
        var state = new int[makers.Length];     // 0: まだ，1: たどっている途中，2: 終わった
        for (var box = 0; box < makers.Length; box++)
        {
            Walk(box);
        }

        return (order, forward);

        void Walk(int box)
        {
            if (state[box] != 0)
            {
                return;
            }

            state[box] = 1;
            foreach (var maker in makers[box])
            {
                if (state[maker] == 1)
                {
                    continue;   // 戻る線
                }

                Walk(maker);
                forward[box].Add(maker);
            }

            state[box] = 2;
            order.Add(box);
        }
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
        Func<ProcessKey, string>? manualTitle)
    {
        var key = step.Process.Key;
        if (step.Process.IsMachineRecipe)
        {
            var count = (int)Math.Min(step.Built, int.MaxValue);
            return PlanEdits.AddMachineNode(plan, key.BuildingId, key.RecipeId, count, x, y);
        }

        return PlanEdits.AddManualNode(plan, manualTitle?.Invoke(key) ?? key.BuildingId,
            ManualRows(step.Inputs), ManualRows(step.Outputs), x, y);
    }

    private static IEnumerable<ManualItem> ManualRows(IEnumerable<ChainFlow> flows) =>
        flows.Where(flow => flow.ProductId != ChainProducts.Electricity)
            .Select(flow => new ManualItem(flow.ProductId, ToDecimal(flow.PerMonth)));
}
