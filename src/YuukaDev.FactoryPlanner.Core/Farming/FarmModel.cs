using System.Collections.Immutable;
using YuukaDev.FactoryPlanner.Core.Datasets;
using YuukaDev.FactoryPlanner.Core.Numerics;

namespace YuukaDev.FactoryPlanner.Core.Farming;

/// <summary>1 面の農場の作付け．</summary>
/// <param name="Farm">農場．</param>
/// <param name="CropIds">枠の順の作物の ID（1 つ以上）．</param>
/// <param name="Fertilizer">肥料．null なら肥料なし．</param>
/// <param name="TargetPercent">肥料で保つ肥沃度の目標（百分率）．null なら，肥料の上限．</param>
/// <param name="SameCropPenalty">同じ作物が続く枠の，肥沃度の消費の増加を数えるか．</param>
public sealed record FarmPlan(Farm Farm, ImmutableArray<string> CropIds, Fertilizer? Fertilizer, Rational? TargetPercent = null,
    bool SameCropPenalty = true);

/// <summary>作付けの中の，1 つの作物の見積もり．</summary>
/// <param name="CropId">作物の ID．</param>
/// <param name="ProductId">とれる製品の ID．何もとれない作物は null．</param>
/// <param name="PerMonth">月あたりの収量．</param>
/// <param name="TimeShare">この作物の日数の割合（0〜1）．</param>
public sealed record FarmCropOutput(string CropId, string? ProductId, Rational PerMonth, Rational TimeShare);

/// <summary>1 面の農場の見積もり．割合は百分率．</summary>
/// <param name="RotationDays">一巡の日数．</param>
/// <param name="AverageConsumptionPercentPerDay">肥沃度の平均の消費（1 日あたり．戻す作物が多ければ負）．</param>
/// <param name="NaturalEquilibriumPercent">肥料を使わないときに落ち着く肥沃度．</param>
/// <param name="FertilityPercent">実際の肥沃度．</param>
/// <param name="FertilityNeededPercentPerDay">肥料で足す肥沃度（1 日あたり）．</param>
/// <param name="FertilizerPerMonth">肥料の量（月あたり）．</param>
/// <param name="WaterPerMonth">水の量（月あたり．雨と蒸発は数えない）．</param>
/// <param name="Crops">作物ごとの行．作付けに最初に出た順．</param>
public sealed record FarmEstimate(Rational RotationDays, Rational AverageConsumptionPercentPerDay, Rational NaturalEquilibriumPercent,
    Rational FertilityPercent, Rational FertilityNeededPercentPerDay, Rational FertilizerPerMonth, Rational WaterPerMonth,
    ImmutableArray<FarmCropOutput> Crops);

/// <summary>農場の収量・水・肥料の式（設計書「3 段目: 農場と作物 — 計算」）．</summary>
public static class FarmModel
{
    /// <summary>1 か月の日数．</summary>
    public const int DaysPerMonth = 30;

    /// <summary>作付けが空・作物が農場の行に無い・作物がデータに無い・一巡の日数が 0 のときは null．</summary>
    public static FarmEstimate? Estimate(FarmingData data, FarmPlan plan)
    {
        if (plan.CropIds.IsDefaultOrEmpty || Slots(data, plan) is not { } slots)
        {
            return null;
        }

        var rotationDays = slots.Aggregate(Rational.Zero, (total, slot) => total + slot.Crop.DaysToGrow);
        if (rotationDays.Sign <= 0)
        {
            return null;
        }

        // 消費は，使う分（正）と戻す分（負）に分けて持つ
        var penalty = plan.SameCropPenalty ? Ratio(data.SameCropFertilityPenaltyPercent, Rational.Zero) : Rational.Zero;
        var used = Rational.Zero;
        var restored = Rational.Zero;
        for (var i = 0; i < slots.Count; i++)
        {
            var consumption = slots[i].Row.FertilityPercentPerDay;

            // 前の枠は，一巡してつながる．枠が 1 つなら，自分自身になる
            if (consumption.Sign > 0 && slots[(i + slots.Count - 1) % slots.Count].Crop.Id == slots[i].Crop.Id)
            {
                consumption *= Rational.One + penalty;
            }

            if (consumption.Sign > 0)
            {
                used += consumption * slots[i].Crop.DaysToGrow;
            }
            else
            {
                restored += consumption * slots[i].Crop.DaysToGrow;
            }
        }

        used /= rotationDays;
        restored /= rotationDays;
        var average = used + restored;

        var replenish = Max(plan.Farm.FertilityReplenishPercentPerDay, Rational.Zero);
        var aboveReplenish = Ratio(data.ReplenishAbove100Percent, Rational.One);
        var equilibrium = Equilibrium(average, replenish, aboveReplenish);

        var fertility = equilibrium;
        var needed = Rational.Zero;
        var fertilizerPerMonth = Rational.Zero;
        if (plan.Farm.HasIrrigationAndFertilizer && plan.Fertilizer is { FertilityPercentPerQuantity.Sign: > 0 } fertilizer)
        {
            var target = plan.TargetPercent ?? fertilizer.MaxFertilityPercent;
            target = Max(target > fertilizer.MaxFertilityPercent ? fertilizer.MaxFertilityPercent : target, Rational.Zero);
            if (target > equilibrium)
            {
                fertility = target;
                if (target <= 100)
                {
                    needed = average - (100 - target) * replenish / 100;
                }
                else
                {
                    var over = (target - 100) / 100;
                    var extraDemand = Ratio(data.CropDemandAbove100Percent, Rational.Zero);
                    needed = used * (Rational.One + extraDemand * over) + restored + over * replenish * aboveReplenish;
                }

                needed = Max(needed, Rational.Zero);
                fertilizerPerMonth = needed * DaysPerMonth / fertilizer.FertilityPercentPerQuantity;
            }
        }

        return new FarmEstimate(rotationDays, average, equilibrium, fertility, needed, fertilizerPerMonth,
            Water(data, plan.Farm, slots, rotationDays), Outputs(data, slots, rotationDays, fertility));
    }

    // 枠ごとの作物と，農場の行．どちらかが無い枠があれば null
    private static List<(Crop Crop, FarmCrop Row)>? Slots(FarmingData data, FarmPlan plan)
    {
        var slots = new List<(Crop Crop, FarmCrop Row)>(plan.CropIds.Length);
        foreach (var id in plan.CropIds)
        {
            var row = plan.Farm.Crops.FirstOrDefault(candidate => candidate.CropId == id);
            var crop = data.Crops.FirstOrDefault(candidate => candidate.Id == id);
            if (row is null || crop is null)
            {
                return null;
            }

            slots.Add((crop, row));
        }

        return slots;
    }

    // 肥料を使わないときに落ち着く肥沃度．戻る速さが 0 のときは，0 で割らずに 0 か 100 にする
    private static Rational Equilibrium(Rational average, Rational replenish, Rational aboveReplenish)
    {
        if (average.Sign >= 0)
        {
            if (replenish.Sign > 0)
            {
                return Max(100 - average / replenish * 100, Rational.Zero);
            }

            return average.Sign > 0 ? Rational.Zero : 100;
        }

        var above = replenish * aboveReplenish;
        return above.Sign > 0 ? 100 + -average / above * 100 : 100;
    }

    // 水やりに対応していない農場は 0（雨まかせ）
    private static Rational Water(FarmingData data, Farm farm, List<(Crop Crop, FarmCrop Row)> slots, Rational rotationDays)
    {
        if (!farm.HasIrrigationAndFertilizer)
        {
            return Rational.Zero;
        }

        var total = slots.Aggregate(Rational.Zero, (sum, slot) => sum + slot.Row.WaterPerDay * slot.Crop.DaysToGrow);
        return total / rotationDays * DaysPerMonth * data.WaterMultiplierPercent / 100;
    }

    // 作物ごとに 1 行（最初に出た順）．収量は肥沃度に比例する．農場の倍率は，行の値にすでに掛かっている
    private static ImmutableArray<FarmCropOutput> Outputs(FarmingData data, List<(Crop Crop, FarmCrop Row)> slots,
        Rational rotationDays, Rational fertility) =>
        [.. slots.GroupBy(slot => slot.Crop.Id, StringComparer.Ordinal).Select(group =>
        {
            var (crop, row) = group.First();
            var count = group.Count();
            return new FarmCropOutput(
                crop.Id,
                crop.ProductId,
                row.Yield * fertility / 100 * data.YieldMultiplierPercent / 100 * count * DaysPerMonth / rotationDays,
                (Rational)count * crop.DaysToGrow / rotationDays);
        })];

    // 百分率の定数を割合にする．無ければ fallback（割合）
    private static Rational Ratio(Rational? percent, Rational fallback) => percent is { } value ? value / 100 : fallback;

    private static Rational Max(Rational a, Rational b) => a > b ? a : b;
}
