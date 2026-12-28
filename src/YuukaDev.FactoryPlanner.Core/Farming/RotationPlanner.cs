using System.Collections.Immutable;
using System.Numerics;
using YuukaDev.FactoryPlanner.Core.Chains;
using YuukaDev.FactoryPlanner.Core.Datasets;
using YuukaDev.FactoryPlanner.Core.Numerics;

namespace YuukaDev.FactoryPlanner.Core.Farming;

/// <summary>作物の需要: その作物の製品が，月あたりに要る量．</summary>
/// <param name="CropId">作物の ID．</param>
/// <param name="PerMonth">月あたりの量．</param>
public sealed record RotationDemand(string CropId, Rational PerMonth);

/// <summary>面の 1 つ．</summary>
/// <param name="CropIds">枠の順の作物の ID（使わない枠は詰める）．</param>
/// <param name="Estimate">この作付けの見積もり．</param>
public sealed record RotationField(ImmutableArray<string> CropIds, FarmEstimate Estimate);

/// <summary>作物ごとの過不足．</summary>
/// <param name="CropId">作物の ID．</param>
/// <param name="FieldsNeeded">必要な面数（ほかの作物と混ぜて植えた想定の，1 面あたりの量で割ったもの）．</param>
/// <param name="FieldsActual">実際の面数（各面の，この作物の日数の割合の合計）．</param>
/// <param name="Demand">需要（月あたり）．</param>
/// <param name="Output">できる量（月あたり）．</param>
public sealed record RotationCropRow(string CropId, Rational FieldsNeeded, Rational FieldsActual, Rational Demand, Rational Output)
{
    /// <summary>
    /// できる量が，需要に足りているか．端数の許す不足（<see cref="ChainRounding.Tolerance"/>）までは，足りている扱い．
    /// 組み合わせ全体の <see cref="RotationResult.IsSatisfied"/> と同じ決まり．
    /// </summary>
    public bool IsSatisfied =>
        Output >= Demand - ChainRounding.Tolerance(Demand, FieldsNeeded.Sign > 0 ? Demand / FieldsNeeded : Demand);
}

/// <summary>輪作の組み合わせ．</summary>
/// <param name="Fields">面ごとの作付け（同じ作付けの面は続く）．</param>
/// <param name="Crops">作物ごとの過不足（作物の ID の順）．</param>
/// <param name="FertilizerPerMonth">肥料の量の合計（月あたり）．</param>
/// <param name="WaterPerMonth">水の量の合計（月あたり）．</param>
/// <param name="IsSatisfied">どの作物も，できる量が需要以上か．</param>
public sealed record RotationResult(ImmutableArray<RotationField> Fields, ImmutableArray<RotationCropRow> Crops,
    Rational FertilizerPerMonth, Rational WaterPerMonth, bool IsSatisfied)
{
    /// <summary>需要が無いときの結果．</summary>
    public static RotationResult Empty { get; } = new([], [], Rational.Zero, Rational.Zero, true);
}

/// <summary>
/// 1 種類の農場と肥料について，作物の需要から面ごとの作付けを決める（設計書「5 段目: 輪作の組み合わせ」）．
/// 発見的な方法で，面の数は「必要な面数の合計の切り上げ」から始め，足りるまで足す（上限は，切り上げ × 2 + 3）．
/// </summary>
public static class RotationPlanner
{
    private const int DefaultSlots = 4;
    private const int MaxSlots = 16;        // データの枠の数が桁外れでも，固まらないように
    private const int SingleSteps = 3;      // 切り上げから，ここまでは 1 面ずつ足して確かめる
    private const int SpareFields = 3;      // 面数の上限は，切り上げ × 2 + この数
    private const int MaxFields = 1000;     // これより多くの面が要る需要は，面を作らずに「足りない」と返す

    /// <summary>
    /// 作付けを決める．農場で育てられない作物と，データに無い作物の需要は無視する．同じ作物の需要は足す．
    /// 上限の面数でも足りないときは，<see cref="RotationResult.IsSatisfied"/> が偽で，いちばん足りている組み合わせを返す．
    /// </summary>
    public static RotationResult Plan(FarmingData data, Farm farm, Fertilizer? fertilizer,
        IReadOnlyList<RotationDemand> demands)
    {
        var crops = Wanted(data, farm, fertilizer, demands);
        if (crops.Count == 0)
        {
            return RotationResult.Empty;
        }

        var minimum = ChainRounding.Built(Sum(crops.Select(crop => crop.Needed)));
        if (minimum > MaxFields)
        {
            return ToResult(crops, []);
        }

        var builder = new Builder(data, farm, fertilizer, crops, Math.Clamp(data.CropSlots ?? DefaultSlots, 1, MaxSlots));
        var layout = Search(builder, (int)minimum, ((int)minimum * 2) + SpareFields);
        return ToResult(crops, layout.Fields.Select(mix => mix.Field));
    }

    // 足りる面数を，lowest から highest の間で探す．どの面数でも足りなければ，いちばん足りている組み合わせ．
    // 上限まで 1 面ずつ解くと遅いので，はじめの数面の先は，足す幅を倍にして探し，見つけたら間を二分して面を減らす
    private static Layout Search(Builder builder, int lowest, int highest)
    {
        Layout? best = null;
        Layout Attempt(int count)
        {
            var layout = builder.Allocate(count);
            builder.Improve(layout);
            if (best is null || layout.Deficit < best.Deficit)
            {
                best = layout;
            }

            return layout;
        }

        var failed = lowest - 1;    // 足りないと分かった，いちばん大きい面数
        var step = 1;
        while (failed < highest)
        {
            var count = Math.Min(failed + step, highest);
            var layout = Attempt(count);
            if (!layout.Deficit.IsZero)
            {
                failed = count;
                step = count < lowest + SingleSteps ? 1 : step * 2;
                continue;
            }

            while (count - failed > 1)
            {
                var middle = failed + ((count - failed) / 2);
                var smaller = Attempt(middle);
                if (smaller.Deficit.IsZero)
                {
                    (count, layout) = (middle, smaller);
                }
                else
                {
                    failed = middle;
                }
            }

            return layout;
        }

        return best!;
    }

    // 計画する作物（作物の ID の順）．需要が正で，その作物だけの 1 面から何かとれるもの
    private static List<Wish> Wanted(FarmingData data, Farm farm, Fertilizer? fertilizer, IReadOnlyList<RotationDemand> demands)
    {
        var crops = new List<Wish>();
        foreach (var group in demands.Where(demand => demand.PerMonth.Sign > 0)
                     .GroupBy(demand => demand.CropId, StringComparer.Ordinal)
                     .OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            // 必要な面数は，ラインの作物の工程と同じ出し方（同じ作物が続かない想定の 1 面）で数える
            var alone = FarmModel.Estimate(data, new FarmPlan(farm, [group.Key], fertilizer, TargetPercent: null,
                SameCropPenalty: false));
            if (alone is null || alone.Crops[0].PerMonth.Sign <= 0)
            {
                continue;
            }

            var demand = Sum(group.Select(item => item.PerMonth));
            var perField = alone.Crops[0].PerMonth;
            var days = data.Crops.First(crop => crop.Id == group.Key).DaysToGrow;
            crops.Add(new Wish(group.Key, days, demand, perField, demand / perField));
        }

        return crops;
    }

    private static RotationResult ToResult(List<Wish> crops, IEnumerable<RotationField> planned)
    {
        // 面の並びは，作付けの中身の順にする（同じ作付けの面が続く）
        ImmutableArray<RotationField> fields =
            [.. planned.OrderBy(field => string.Join('\0', field.CropIds), StringComparer.Ordinal)];
        var outputs = fields.SelectMany(field => field.Estimate.Crops).ToLookup(output => output.CropId, StringComparer.Ordinal);
        ImmutableArray<RotationCropRow> rows =
        [
            .. crops.Select(crop => new RotationCropRow(crop.CropId, crop.Needed,
                Sum(outputs[crop.CropId].Select(output => output.TimeShare)), crop.Demand,
                Sum(outputs[crop.CropId].Select(output => output.PerMonth)))),
        ];
        return new RotationResult(fields, rows,
            Sum(fields.Select(field => field.Estimate.FertilizerPerMonth)),
            Sum(fields.Select(field => field.Estimate.WaterPerMonth)),
            rows.All(row => row.IsSatisfied));
    }

    private static Rational Sum(IEnumerable<Rational> values) =>
        values.Aggregate(Rational.Zero, (total, value) => total + value);

    // 計画する作物の 1 つ．PerField は，その作物だけの 1 面の月あたりの量
    private sealed record Wish(string CropId, int Days, Rational Demand, Rational PerField, Rational Needed)
    {
        // 足りない量を面数にしたもの．足りていれば 0
        public Rational Shortfall(Rational output) => Goal > output ? (Goal - output) / PerField : Rational.Zero;

        // 足りたとみなす量．需要の 0.1% まで（多くても 0.01 面ぶん）の不足は，数えない（ラインの台数の切り上げと同じ決まり）
        public Rational Goal => Demand - ChainRounding.Tolerance(Demand, PerField);
    }

    // 作付け 1 通りと，その見積もり．Slots は枠の作物の番号（番号の順．同じ番号は枠の数だけ並ぶ）．
    // 同じ中身の作付けは 1 つだけ作るので，同じかどうかは参照で比べる
    private sealed class Mix(int[] slotCrops, RotationField field, ImmutableArray<(int Crop, Rational PerMonth)> outputs)
    {
        public int[] Slots { get; } = slotCrops;

        public RotationField Field { get; } = field;

        public ImmutableArray<(int Crop, Rational PerMonth)> Outputs { get; } = outputs;
    }

    // 全部の面の作付けと，そのときの作物ごとの量．Deficit は，足りない面数の合計
    private sealed class Layout(List<Mix> fields, Rational[] outputs, Rational deficit)
    {
        public List<Mix> Fields { get; } = fields;

        public Rational[] Outputs { get; } = outputs;

        public Rational Deficit { get; set; } = deficit;
    }

    private sealed class Builder(FarmingData data, Farm farm, Fertilizer? fertilizer, List<Wish> crops, int slots)
    {
        // 同じ中身の作付けは，1 回だけ見積もる
        private readonly Dictionary<string, Mix> _mixes = new(StringComparer.Ordinal);

        // 入れ替えの候補は，配置に関係なく同じなので，1 回だけ作る
        private readonly Dictionary<(Mix From, int Source, int Target), Mix[]> _moves = [];

        // 枠を「必要な面数 ÷ 育つ日数」に比例させて配り，どの面にも色々な作物が入るように並べる
        public Layout Allocate(int count)
        {
            var total = count * slots;
            var weights = crops.Select(crop => (double)crop.Needed.Numerator / (double)crop.Needed.Denominator / crop.Days)
                .ToArray();
            var shares = new int[crops.Count];
            if (crops.Count >= total)
            {
                // 枠が足りないときは，重みの大きい作物から 1 枠ずつ
                foreach (var i in Enumerable.Range(0, crops.Count).OrderByDescending(i => weights[i]).Take(total))
                {
                    shares[i] = 1;
                }
            }
            else
            {
                Array.Fill(shares, 1);
                for (var rest = total - crops.Count; rest > 0; rest--)
                {
                    // 比例配分（サン=ラグ方式）: 重み ÷ (2 × いまの枠 + 1) がいちばん大きい作物に，次の枠を渡す
                    var next = 0;
                    for (var i = 1; i < crops.Count; i++)
                    {
                        if (weights[i] / (2 * shares[i] + 1) > weights[next] / (2 * shares[next] + 1))
                        {
                            next = i;
                        }
                    }

                    shares[next]++;
                }
            }

            // 作物ごとに続けた枠の列を，面へ 1 枠ずつ順に配る
            var perField = Enumerable.Range(0, count).Select(_ => new List<int>(slots)).ToArray();
            var slot = 0;
            for (var i = 0; i < crops.Count; i++)
            {
                for (var n = 0; n < shares[i]; n++)
                {
                    perField[slot++ % count].Add(i);
                }
            }

            var fields = perField.Select(Get).ToList();
            var outputs = new Rational[crops.Count];
            foreach (var (crop, amount) in fields.SelectMany(mix => mix.Outputs))
            {
                outputs[crop] += amount;
            }

            return new Layout(fields, outputs, Sum(crops.Select((crop, i) => crop.Shortfall(outputs[i]))));
        }

        // 足りない作物がある間，余っている作物の枠を入れ替える．足りない面数の合計が減る手だけを使うので，必ず止まる
        public void Improve(Layout layout)
        {
            var limit = layout.Fields.Count * slots * 2 + 20;
            for (var step = 0; step < limit && !layout.Deficit.IsZero; step++)
            {
                if (!ImproveOnce(layout))
                {
                    return;
                }
            }
        }

        // いちばん足りない作物へ，いちばん余っている作物の枠を回す．できなければ次の作物を試す．手が無ければ false
        private bool ImproveOnce(Layout layout)
        {
            var lacking = Enumerable.Range(0, crops.Count)
                .Select(i => (Crop: i, Shortfall: crops[i].Shortfall(layout.Outputs[i])))
                .Where(row => row.Shortfall.Sign > 0)
                .OrderByDescending(row => row.Shortfall)
                .Select(row => row.Crop)
                .ToList();
            var bySurplus = Enumerable.Range(0, crops.Count)
                .OrderByDescending(i => (layout.Outputs[i] - crops[i].Demand) / crops[i].PerField)
                .ToList();
            var inUse = layout.Fields.Distinct().ToList();
            var useless = new HashSet<(Mix From, Mix To)>();     // 良くならないと分かった組は，計算し直さない

            foreach (var target in lacking)
            {
                foreach (var source in bySurplus)
                {
                    if (source == target)
                    {
                        continue;
                    }

                    (Mix From, Mix To, Rational Change)? best = null;
                    foreach (var from in inUse.Where(mix => mix.Slots.Contains(source)))
                    {
                        if (!_moves.TryGetValue((from, source, target), out var moves))
                        {
                            moves = [.. Moves(from, source, target).Distinct()];
                            _moves.Add((from, source, target), moves);
                        }

                        foreach (var to in moves)
                        {
                            if (useless.Contains((from, to)))
                            {
                                continue;
                            }

                            var change = Change(layout, from, to);
                            if (change.Sign >= 0)
                            {
                                useless.Add((from, to));
                            }
                            else if (best is null || change < best.Value.Change)
                            {
                                best = (from, to, change);
                            }
                        }
                    }

                    if (best is { } move)
                    {
                        ApplyWhileImproving(layout, move.From, move.To);
                        return true;
                    }
                }
            }

            return false;
        }

        // from の作付けから作れる別の作付け: source の枠を target に替える，source の枠を減らす，target の枠を足す．
        // 枠を詰めた作付けは，枠の数まで繰り返した形からも作る（A だけ → A A A B など）
        private IEnumerable<Mix> Moves(Mix from, int source, int target)
        {
            for (var scale = 1; scale * from.Slots.Length <= slots; scale++)
            {
                var full = from.Slots.SelectMany(crop => Enumerable.Repeat(crop, scale)).ToList();
                var without = full.ToList();
                without.Remove(source);

                yield return Get([.. without, target]);
                if (without.Count > 0)
                {
                    yield return Get(without);
                }

                if (full.Count < slots)
                {
                    yield return Get([.. full, target]);
                }
            }
        }

        // 面 1 つを from から to にしたときの，足りない面数の合計の変化（負なら良くなる）
        private Rational Change(Layout layout, Mix from, Mix to)
        {
            var change = Rational.Zero;
            foreach (var crop in from.Slots.Union(to.Slots))
            {
                var before = layout.Outputs[crop];
                var after = before - Amount(from, crop) + Amount(to, crop);
                change += crops[crop].Shortfall(after) - crops[crop].Shortfall(before);
            }

            return change;
        }

        // 同じ作付けの面を，良くなる間は続けて替える（面が多いときの回数を減らす）
        private void ApplyWhileImproving(Layout layout, Mix from, Mix to)
        {
            for (var i = 0; i < layout.Fields.Count; i++)
            {
                if (!ReferenceEquals(layout.Fields[i], from))
                {
                    continue;
                }

                var change = Change(layout, from, to);
                if (change.Sign >= 0)
                {
                    return;
                }

                foreach (var (crop, amount) in from.Outputs)
                {
                    layout.Outputs[crop] -= amount;
                }

                foreach (var (crop, amount) in to.Outputs)
                {
                    layout.Outputs[crop] += amount;
                }

                layout.Fields[i] = to;
                layout.Deficit += change;
            }
        }

        private static Rational Amount(Mix mix, int crop)
        {
            foreach (var output in mix.Outputs)
            {
                if (output.Crop == crop)
                {
                    return output.PerMonth;
                }
            }

            return Rational.Zero;
        }

        // 作付けの中身から，見積もりを引く．枠の比が同じものは，短い形にそろえる（A B A B は A B と同じ量になる）
        private Mix Get(IReadOnlyList<int> slotCrops)
        {
            var counts = slotCrops.GroupBy(crop => crop).Select(group => (Crop: group.Key, Count: group.Count())).ToList();
            var divisor = counts.Aggregate(0, (current, item) => GreatestCommonDivisor(current, item.Count));
            var reduced = counts.OrderBy(item => item.Crop)
                .SelectMany(item => Enumerable.Repeat(item.Crop, item.Count / divisor))
                .ToArray();
            var key = string.Join(',', reduced);
            if (_mixes.TryGetValue(key, out var cached))
            {
                return cached;
            }

            var ids = Arrange(reduced).Select(crop => crops[crop].CropId).ToImmutableArray();
            // 計画する作物は，どれも 1 面で見積もれたものなので，ここは null にならない
            var estimate = FarmModel.Estimate(data, new FarmPlan(farm, ids, fertilizer))!;
            var outputs = estimate.Crops
                .Select(output => (Crop: reduced.First(crop => crops[crop].CropId == output.CropId), output.PerMonth))
                .ToImmutableArray();
            var mix = new Mix(reduced, new RotationField(ids, estimate), outputs);
            _mixes.Add(key, mix);
            return mix;
        }

        // 同じ作物が隣り合わない順にする: 枠の多い作物から，1 つ飛ばしに置き，残りを間に置く．
        // 半分を超える作物があるときは，避けられない分だけ隣り合う
        private static int[] Arrange(int[] slotCrops)
        {
            var ordered = slotCrops.GroupBy(crop => crop)
                .OrderByDescending(group => group.Count())
                .ThenBy(group => group.Key)
                .SelectMany(group => group)
                .ToList();
            var arranged = new int[ordered.Count];
            var next = 0;
            foreach (var start in new[] { 0, 1 })
            {
                for (var position = start; position < arranged.Length; position += 2)
                {
                    arranged[position] = ordered[next++];
                }
            }

            return arranged;
        }

        private static int GreatestCommonDivisor(int a, int b) => b == 0 ? a : GreatestCommonDivisor(b, a % b);
    }
}

/// <summary>ある農場と肥料の組の作付け．</summary>
/// <param name="Farm">農場．</param>
/// <param name="Fertilizer">肥料．使わなければ null．</param>
/// <param name="Rotation">作付け．</param>
public sealed record FarmRotationGroup(Farm Farm, Fertilizer? Fertilizer, RotationResult Rotation);

/// <summary>ラインの結果から，農場と肥料の組ごとに，作付けを決める．</summary>
public static class FarmRotations
{
    /// <summary>
    /// 結果の工程のうち，農場の作物の工程を，農場と肥料の組でまとめ，作物の製品の出力を需要にして作付けを決める．
    /// 並びは，農場の ID → 肥料の製品の ID（肥料なしが先）．作物の工程が無ければ空．
    /// </summary>
    public static ImmutableArray<FarmRotationGroup> FromChain(Dataset dataset, ChainResult result)
    {
        if (dataset.Farming is not { } data)
        {
            return [];
        }

        var rows = new List<(Farm Farm, Fertilizer? Fertilizer, RotationDemand Demand)>();
        foreach (var step in result.Steps)
        {
            if (step.Process.IsMachineRecipe
                || !FarmProcesses.TryParseCrop(step.Process.Key.RecipeId, out var cropId, out var fertilizerId)
                || data.Farms.FirstOrDefault(candidate => candidate.Id == step.Process.Key.BuildingId) is not { } farm
                || data.Crops.FirstOrDefault(candidate => candidate.Id == cropId)?.ProductId is not { } productId)
            {
                continue;
            }

            var fertilizer = data.Fertilizers.FirstOrDefault(candidate => candidate.ProductId == fertilizerId);
            if (fertilizerId is not null && fertilizer is null)
            {
                continue;
            }

            var amount = step.Outputs.Where(flow => flow.ProductId == productId)
                .Aggregate(Rational.Zero, (total, flow) => total + flow.PerMonth);
            rows.Add((farm, fertilizer, new RotationDemand(cropId, amount)));
        }

        return
        [
            .. rows.GroupBy(row => (FarmId: row.Farm.Id, FertilizerId: row.Fertilizer?.ProductId))
                .OrderBy(group => group.Key.FarmId, StringComparer.Ordinal)
                .ThenBy(group => group.Key.FertilizerId, StringComparer.Ordinal)   // null（肥料なし）が先
                .Select(group => new FarmRotationGroup(group.First().Farm, group.First().Fertilizer,
                    RotationPlanner.Plan(data, group.First().Farm, group.First().Fertilizer,
                        [.. group.Select(row => row.Demand)])))
                .Where(group => !group.Rotation.Crops.IsEmpty),
        ];
    }
}
