using System.Collections.Immutable;
using YuukaDev.FactoryPlanner.Core.Numerics;

namespace YuukaDev.FactoryPlanner.Core.Datasets;

// 割合は百分率（50 なら 50%）．

/// <summary>作物の 1 つ．</summary>
/// <param name="Id">作物の ID．</param>
/// <param name="Names">名前．</param>
/// <param name="ModId">作物を定義している MOD の ID．分からなければ null．</param>
/// <param name="Icon">アイコンのファイル名．無ければ null．</param>
/// <param name="IsUnlocked">解放済みか．分からなければ null．</param>
/// <param name="ProductId">とれる製品の ID．何もとれない作物（休ませる枠）は null．</param>
/// <param name="DaysToGrow">育つまでの日数（1 以上）．</param>
/// <param name="MinFertilityPercent">植え始めるのに要る肥沃度．</param>
/// <param name="RequiresGreenhouse">温室でしか育たないか．</param>
public sealed record Crop(string Id, LocalizedNames Names, string? ModId, string? Icon, bool? IsUnlocked,
    string? ProductId, int DaysToGrow, Rational MinFertilityPercent, bool RequiresGreenhouse);

/// <summary>ある農場で，ある作物を育てたときの値．</summary>
/// <param name="CropId">作物の ID．</param>
/// <param name="Yield">1 回の収穫の量（肥沃度 100% のとき）．</param>
/// <param name="WaterPerDay">水の消費（1 日あたり）．</param>
/// <param name="FertilityPercentPerDay">肥沃度の消費（1 日あたり）．</param>
public sealed record FarmCrop(string CropId, Rational Yield, Rational WaterPerDay, Rational FertilityPercentPerDay);

/// <summary>農場（畑か温室）の 1 つ．</summary>
/// <param name="Id">農場の ID．</param>
/// <param name="Names">名前．</param>
/// <param name="ModId">農場を足した MOD の ID．分からなければ null．</param>
/// <param name="Icon">アイコンのファイル名．無ければ null．</param>
/// <param name="IsUnlocked">解放済みか．分からなければ null．</param>
/// <param name="Workers">労働者の数．分からなければ null．</param>
/// <param name="BuildCost">1 つを建てるのに要る資材．分からなければ null．</param>
/// <param name="IsGreenhouse">温室か．</param>
/// <param name="HasIrrigationAndFertilizer">水やりと肥料に対応しているか．</param>
/// <param name="FertilityReplenishPercentPerDay">肥沃度が自然に戻る速さ（1 日あたり）．</param>
/// <param name="YieldMultiplierPercent">収量の倍率．</param>
/// <param name="DemandsMultiplierPercent">水と肥沃度の消費の倍率．</param>
/// <param name="WaterProductId">水の製品の ID．分からなければ null．</param>
/// <param name="RainWaterPerDay">雨で集まる水（1 日あたり）．</param>
/// <param name="EvaporationPerDay">蒸発する水（1 日あたり）．</param>
/// <param name="Crops">この農場で育てたときの，作物ごとの値．</param>
public sealed record Farm(string Id, LocalizedNames Names, string? ModId, string? Icon, bool? IsUnlocked, int? Workers,
    ImmutableArray<BuildCostItem>? BuildCost, bool IsGreenhouse, bool HasIrrigationAndFertilizer,
    Rational FertilityReplenishPercentPerDay, Rational YieldMultiplierPercent, Rational DemandsMultiplierPercent,
    string? WaterProductId, Rational RainWaterPerDay, Rational EvaporationPerDay, ImmutableArray<FarmCrop> Crops);

/// <summary>肥料の 1 つ．</summary>
/// <param name="ProductId">製品の ID．</param>
/// <param name="FertilityPercentPerQuantity">1 個で上がる肥沃度（0 より大きい）．</param>
/// <param name="MaxFertilityPercent">この肥料で上げられる肥沃度の上限．</param>
public sealed record Fertilizer(string ProductId, Rational FertilityPercentPerQuantity, Rational MaxFertilityPercent);

/// <summary>畜産の建物に出入りする製品 1 つの量．</summary>
/// <param name="ProductId">製品の ID．</param>
/// <param name="Amount">量．えさ・水・とれる製品は 1 匹あたり月あたり，と畜でとれる製品は 1 匹あたり．</param>
public sealed record AnimalFlow(string ProductId, Rational Amount);

/// <summary>畜産の建物の 1 つ．</summary>
/// <param name="Id">建物の ID．</param>
/// <param name="Names">名前．</param>
/// <param name="ModId">建物を足した MOD の ID．分からなければ null．</param>
/// <param name="Icon">アイコンのファイル名．無ければ null．</param>
/// <param name="IsUnlocked">解放済みか．分からなければ null．</param>
/// <param name="Workers">労働者の数．分からなければ null．</param>
/// <param name="BuildCost">1 つを建てるのに要る資材．分からなければ null．</param>
/// <param name="Capacity">飼える数（1 以上）．</param>
/// <param name="Food">えさ．</param>
/// <param name="Water">水．</param>
/// <param name="Produced">飼っている間にとれる製品．無ければ null．</param>
/// <param name="Carcass">と畜でとれる製品（量は 1 匹あたり）．</param>
/// <param name="BornPer100PerMonth">100 匹あたり月あたりに，生まれる数．</param>
public sealed record AnimalFarm(string Id, LocalizedNames Names, string? ModId, string? Icon, bool? IsUnlocked, int? Workers,
    ImmutableArray<BuildCostItem>? BuildCost, int Capacity, AnimalFlow Food, AnimalFlow Water, AnimalFlow? Produced,
    AnimalFlow Carcass, Rational BornPer100PerMonth);

/// <summary>データセットの，農場・作物・肥料・畜産の情報．</summary>
/// <param name="Crops">作物．</param>
/// <param name="Farms">農場．</param>
/// <param name="Fertilizers">肥料．</param>
/// <param name="AnimalFarms">畜産の建物．</param>
/// <param name="SameCropFertilityPenaltyPercent">同じ作物を続けたときの，肥沃度の消費の増加．分からなければ null．</param>
/// <param name="ReplenishAbove100Percent">肥沃度が 100% を超えているときの，自然に戻る速さの倍率．分からなければ null．</param>
/// <param name="CropSlots">作付けの枠の数．分からなければ null．</param>
/// <param name="YieldMultiplierPercent">収量の倍率（書き出したときの値）．</param>
/// <param name="WaterMultiplierPercent">水の消費の倍率（書き出したときの値）．</param>
public sealed record FarmingData(ImmutableArray<Crop> Crops, ImmutableArray<Farm> Farms, ImmutableArray<Fertilizer> Fertilizers,
    ImmutableArray<AnimalFarm> AnimalFarms, Rational? SameCropFertilityPenaltyPercent, Rational? ReplenishAbove100Percent,
    int? CropSlots, Rational YieldMultiplierPercent, Rational WaterMultiplierPercent)
{
    /// <summary>肥沃度が 100% を超えた分に応じて，作物の肥沃度の消費が増える倍率（百分率）．分からなければ null．</summary>
    public Rational? CropDemandAbove100Percent { get; init; }
}
