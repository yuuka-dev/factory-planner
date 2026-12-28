using System.Collections.Immutable;
using YuukaDev.FactoryPlanner.Core.Datasets;
using YuukaDev.FactoryPlanner.Core.Farming;
using YuukaDev.FactoryPlanner.Core.Numerics;

namespace YuukaDev.FactoryPlanner.Core.Chains;

/// <summary>
/// 農場と畜産を，自動で組む工程にする．建物の ID は農場（畜産の建物）の ID で，台数は「面」「棟」の数になる．
/// </summary>
public static class FarmProcesses
{
    /// <summary>畜産の工程の，レシピの ID．</summary>
    public const string AnimalsRecipeId = "animals";

    private const string CropPrefix = "crop:";
    private const string FertilizerMark = "+fert:";

    /// <summary>作物の工程の，レシピの ID．"crop:作物の ID"，肥料つきは "crop:作物の ID+fert:肥料の製品の ID"．</summary>
    public static string CropRecipeId(string cropId, string? fertilizerProductId) =>
        fertilizerProductId is null ? CropPrefix + cropId : CropPrefix + cropId + FertilizerMark + fertilizerProductId;

    /// <summary>レシピの ID が作物の工程の形なら真で，作物と肥料の ID を返す．</summary>
    public static bool TryParseCrop(string recipeId, out string cropId, out string? fertilizerProductId)
    {
        cropId = "";
        fertilizerProductId = null;
        if (!recipeId.StartsWith(CropPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var rest = recipeId[CropPrefix.Length..];
        var mark = rest.IndexOf(FertilizerMark, StringComparison.Ordinal);
        var crop = mark < 0 ? rest : rest[..mark];
        var fertilizer = mark < 0 ? null : rest[(mark + FertilizerMark.Length)..];
        if (crop.Length == 0 || fertilizer is { Length: 0 })
        {
            return false;
        }

        cropId = crop;
        fertilizerProductId = fertilizer;
        return true;
    }

    /// <summary>
    /// 農場と畜産の工程．並びは，農場の順 → 作物の順 → 肥料なし → 肥料の順で，続けて畜産の順．
    /// 農場の情報が無ければ空．
    /// </summary>
    public static ImmutableArray<ChainProcess> Build(Dataset dataset)
    {
        if (dataset.Farming is not { } data)
        {
            return [];
        }

        var processes = ImmutableArray.CreateBuilder<ChainProcess>();
        foreach (var farm in data.Farms)
        {
            // 肥料なしが先．肥料に対応していない農場は，肥料なしだけ
            var fertilizers = farm.HasIrrigationAndFertilizer
                ? data.Fertilizers.Where(f => f.FertilityPercentPerQuantity.Sign > 0).Prepend(null).ToList()
                : [null];
            foreach (var crop in data.Crops)
            {
                if (crop.ProductId is not { } productId || !farm.Crops.Any(row => row.CropId == crop.Id))
                {
                    continue;
                }

                foreach (var fertilizer in fertilizers)
                {
                    if (CropProcess(data, farm, crop, productId, fertilizer) is { } process)
                    {
                        processes.Add(process);
                    }
                }
            }
        }

        foreach (var animal in data.AnimalFarms)
        {
            if (AnimalProcess(animal) is { } process)
            {
                processes.Add(process);
            }
        }

        return processes.ToImmutable();
    }

    /// <summary>
    /// いま選択に入っている作物の工程を，その農場・肥料の工程に入れ替える（その組が無い作物は，そのまま）．
    /// <paramref name="farmId"/> が null なら農場は替えない．<paramref name="fertilizerChange"/> が偽なら肥料は替えない
    /// （真のとき，<paramref name="fertilizerProductId"/> が null なら肥料なしにする）．何も変わらなければ，<paramref name="input"/> そのもの．
    /// </summary>
    public static ChainInput ReplaceFarm(ChainInput input, Dataset dataset, string? farmId, bool fertilizerChange,
        string? fertilizerProductId)
    {
        var processes = Build(dataset).ToDictionary(process => process.Key);
        var choices = input.Choices;
        foreach (var (productId, key) in input.Choices)
        {
            // 同じ形の ID を持つ，機械のレシピは替えない
            if (!TryParseCrop(key.RecipeId, out var cropId, out var current)
                || dataset.FindBuilding(key.BuildingId)?.FindRecipe(key.RecipeId) is not null)
            {
                continue;
            }

            var next = new ProcessKey(farmId ?? key.BuildingId,
                CropRecipeId(cropId, fertilizerChange ? fertilizerProductId : current));

            // 新しい工程が，選択の製品を作りも使いもしないなら，替えない（ラインで「使えない選択」になる）
            if (next != key && processes.TryGetValue(next, out var process) && !process.NetOf(productId).IsZero)
            {
                choices = choices.SetItem(productId, next);
            }
        }

        return ReferenceEquals(choices, input.Choices) ? input : input with { Choices = choices };
    }

    // その作物だけを，ほかの作物と混ぜて植えた（同じ作物が続かない）ものとして，1 面あたりの量を出す．収量が 0 なら null
    private static ChainProcess? CropProcess(FarmingData data, Farm farm, Crop crop, string productId, Fertilizer? fertilizer)
    {
        var plan = new FarmPlan(farm, [crop.Id], fertilizer, TargetPercent: null, SameCropPenalty: false);
        if (FarmModel.Estimate(data, plan) is not { } estimate || estimate.Crops[0].PerMonth is not { Sign: > 0 } amount)
        {
            return null;
        }

        var inputs = Rates((farm.WaterProductId, estimate.WaterPerMonth), (fertilizer?.ProductId, estimate.FertilizerPerMonth));

        // 解放: 農場か作物が未解放なら未解放．そうでなくて，どちらかが不明なら不明
        var isUnlocked = farm.IsUnlocked == false || crop.IsUnlocked == false ? false : farm.IsUnlocked & crop.IsUnlocked;
        return new ChainProcess(new ProcessKey(farm.Id, CropRecipeId(crop.Id, fertilizer?.ProductId)), inputs,
            Rates((productId, amount)), farm.Workers, farm.BuildCost, isUnlocked, IsMachineRecipe: false);
    }

    // 満杯で，生まれた分だけと畜する状態．何も出ないなら null
    private static ChainProcess? AnimalProcess(AnimalFarm farm)
    {
        Rational capacity = farm.Capacity;
        var outputs = Rates(
            (farm.Carcass.ProductId, capacity * farm.BornPer100PerMonth / 100 * farm.Carcass.Amount),
            (farm.Produced?.ProductId, capacity * (farm.Produced?.Amount ?? Rational.Zero)));
        if (outputs.IsEmpty)
        {
            return null;
        }

        var inputs = Rates((farm.Food.ProductId, capacity * farm.Food.Amount), (farm.Water.ProductId, capacity * farm.Water.Amount));
        return new ChainProcess(new ProcessKey(farm.Id, AnimalsRecipeId), inputs, outputs, farm.Workers, farm.BuildCost,
            farm.IsUnlocked, IsMachineRecipe: false);
    }

    // 製品の無いものと，量が 0 以下のものを除く．同じ製品は足して 1 つにする（並びは最初に出た順）
    private static ImmutableArray<ChainRate> Rates(params (string? ProductId, Rational PerMonth)[] flows) =>
        [.. flows.Where(flow => flow.ProductId is not null && flow.PerMonth.Sign > 0)
            .GroupBy(flow => flow.ProductId!, StringComparer.Ordinal)
            .Select(group => new ChainRate(group.Key,
                group.Aggregate(Rational.Zero, (total, flow) => total + flow.PerMonth)))];
}
