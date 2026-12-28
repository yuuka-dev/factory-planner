using System.Collections.Immutable;
using YuukaDev.FactoryPlanner.Core.Datasets;
using YuukaDev.FactoryPlanner.Core.Numerics;

namespace YuukaDev.FactoryPlanner.Core.Settlements;

/// <summary>Unity の内訳の行の種類．需要を満たした分と，食料の種類の分．</summary>
public enum UnityRowKind { Need, FoodVariety }

/// <summary>Unity の内訳の 1 行．</summary>
/// <param name="Kind">種類．</param>
/// <param name="NeedId">需要の ID．食料の種類の行では null．</param>
/// <param name="Unity">得られる Unity．</param>
public sealed record UnityRow(UnityRowKind Kind, string? NeedId, Rational Unity);

/// <summary>Unity の内訳（目安）．人口には比例せず，全員が満たされているときの値．</summary>
/// <param name="HousingBonusPercent">住宅の増加率（百分率）．</param>
/// <param name="Rows">需要の行（需要の ID の順）と，食料の種類の行．</param>
/// <param name="Total">行の合計．</param>
public sealed record UnityBreakdown(Rational HousingBonusPercent, ImmutableArray<UnityRow> Rows, Rational Total)
{
    /// <summary>何も無い内訳．</summary>
    public static UnityBreakdown Empty { get; } = new(Rational.Zero, [], Rational.Zero);
}

/// <summary>集落の入力から，Unity の内訳を出す．</summary>
public static class SettlementUnity
{
    /// <summary>
    /// 内訳を出す．人口は見ない．入力が空なら <see cref="UnityBreakdown.Empty"/>．
    /// 満たしている需要: 食料の需要（食料の区分の最初の 1 つ）は，データにある食料を 1 つ以上選んでいる．
    /// 医療は，病院と，その病院で使える医療品を選んでいる．ほかの需要は，その需要の施設を選んでいる．
    /// </summary>
    public static UnityBreakdown Calculate(SettlementData data, SettlementInput input)
    {
        if (input.IsEmpty)
        {
            return UnityBreakdown.Empty;
        }

        var needs = new Dictionary<string, PopNeed>(StringComparer.Ordinal);
        foreach (var need in data.Needs)
        {
            needs.TryAdd(need.Id, need);    // 同じ ID は，先にある方（消費の計算と同じ）
        }

        var foodNeed = data.Needs.FirstOrDefault(need => need.Kind == PopNeedKind.Food);
        var foods = input.FoodProductIds
            .Select(id => data.Foods.FirstOrDefault(food => food.ProductId == id))
            .OfType<Food>()
            .ToList();
        var satisfied = SatisfiedNeeds(data, input, needs, foodNeed, foods.Count > 0);

        var bonus = HousingBonus(data, input, satisfied);
        var factor = Rational.One + bonus / 100;
        var rows = satisfied.Order(StringComparer.Ordinal)
            .Select(id => new UnityRow(UnityRowKind.Need, id, needs[id].Unity * needs[id].UnityMultiplier * factor))
            .ToList();

        // 食料の種類の分には，住宅の増加率を掛けない
        var variety = Sum(foods.Select(food => food.Unity)) * (foodNeed?.UnityMultiplier ?? Rational.One);
        rows.Add(new UnityRow(UnityRowKind.FoodVariety, null, variety));
        rows.RemoveAll(row => row.Unity.IsZero);

        return new UnityBreakdown(bonus, [.. rows], Sum(rows.Select(row => row.Unity)));
    }

    // 満たしている需要の ID（どれもデータにあるもの）
    private static HashSet<string> SatisfiedNeeds(SettlementData data, SettlementInput input,
        Dictionary<string, PopNeed> needs, PopNeed? foodNeed, bool hasFood)
    {
        var satisfied = new HashSet<string>(StringComparer.Ordinal);
        if (foodNeed is not null && hasFood)
        {
            satisfied.Add(foodNeed.Id);
        }

        foreach (var (needId, moduleId) in input.ModuleByNeed)
        {
            // 食料と医療の需要は，施設では満たさない
            if (needs.TryGetValue(needId, out var need) && need != foodNeed && need.Kind != PopNeedKind.Healthcare
                && data.Modules.FirstOrDefault(module => module.Id == moduleId)?.NeedId == needId)
            {
                satisfied.Add(needId);
            }
        }

        if (data.Hospitals.FirstOrDefault(candidate => candidate.Id == input.HospitalId) is { } hospital
            && input.MedicalProductId is { } supply && hospital.SupplyProductIds.Contains(supply)
            && needs.ContainsKey(hospital.NeedId))
        {
            satisfied.Add(hospital.NeedId);
        }

        return satisfied;
    }

    // 条件の需要が全部満たされている増加の，いちばん大きい値．住宅が無ければ 0
    private static Rational HousingBonus(SettlementData data, SettlementInput input, HashSet<string> satisfied)
    {
        var housing = data.Housing.FirstOrDefault(house => house.Id == input.HousingId);
        return (housing?.UnityIncreases ?? [])
            .Where(increase => increase.NeedIds.All(satisfied.Contains))
            .Select(increase => increase.Percent)
            .DefaultIfEmpty(Rational.Zero)
            .Max();
    }

    private static Rational Sum(IEnumerable<Rational> values) =>
        values.Aggregate(Rational.Zero, (total, value) => total + value);
}
