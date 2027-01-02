using System.Collections.Immutable;
using YuukaDev.FactoryPlanner.Core.Numerics;

namespace YuukaDev.FactoryPlanner.Core.Datasets;

/// <summary>集落の需要の区分．知らない値や，値が無いときは <see cref="Other"/>．</summary>
public enum PopNeedKind
{
    /// <summary>食料．</summary>
    Food,

    /// <summary>医療．</summary>
    Healthcare,

    /// <summary>それ以外（水・電力・物資など）．</summary>
    Other,
}

/// <summary>集落の需要の 1 つ．</summary>
/// <param name="Id">需要の ID．</param>
/// <param name="Names">名前．</param>
/// <param name="Kind">区分．</param>
/// <param name="Unity">満たすと得られる Unity．</param>
/// <param name="ConsumptionMultiplier">消費の倍率（難易度と布告で変わる）．消費の量はこれを掛けて使う．</param>
/// <param name="UnityMultiplier">Unity の倍率．</param>
public sealed record PopNeed(string Id, LocalizedNames Names, PopNeedKind Kind, Rational Unity,
    Rational ConsumptionMultiplier, Rational UnityMultiplier);

/// <summary>食料の区分の 1 つ．</summary>
/// <param name="Id">区分の ID．</param>
/// <param name="Names">名前．</param>
/// <param name="HasHealthBenefit">健康に効くか．</param>
public sealed record FoodCategory(string Id, LocalizedNames Names, bool HasHealthBenefit);

/// <summary>食料の 1 つ．</summary>
/// <param name="ProductId">製品の ID．</param>
/// <param name="CategoryId">区分の ID．</param>
/// <param name="PerHundredPopsPerMonth">100 人あたり月あたりの消費量（倍率を掛けていない値）．</param>
/// <param name="Unity">供給すると得られる Unity．</param>
public sealed record Food(string ProductId, string CategoryId, Rational PerHundredPopsPerMonth, Rational Unity);

/// <summary>集落の施設の，入れる製品か出す製品．</summary>
/// <param name="ProductId">製品の ID．</param>
/// <param name="PerPopPerMonth">1 人あたり月あたりの量（倍率を掛けていない値）．</param>
public sealed record SettlementFlow(string ProductId, Rational PerPopPerMonth);

/// <summary>集落の施設の 1 つ．需要を 1 つ満たす．</summary>
/// <param name="Id">施設の ID．</param>
/// <param name="Names">名前．</param>
/// <param name="ModId">施設を足した MOD の ID．分からなければ null．</param>
/// <param name="Icon">アイコンのファイル名．無ければ null．</param>
/// <param name="IsUnlocked">解放済みか．分からなければ null．</param>
/// <param name="NeedId">満たす需要の ID．</param>
/// <param name="Input">入れる製品．電力だけで動く施設では null．</param>
/// <param name="Output">出す製品．無ければ null．</param>
/// <param name="ElectricityKwPerPop">1 人あたりの電力（kW．倍率を掛けていない値）．使わなければ 0．</param>
public sealed record SettlementModule(string Id, LocalizedNames Names, string? ModId, string? Icon, bool? IsUnlocked,
    string NeedId, SettlementFlow? Input, SettlementFlow? Output, Rational ElectricityKwPerPop);

/// <summary>病院の 1 つ．</summary>
/// <param name="Id">病院の ID．</param>
/// <param name="Names">名前．</param>
/// <param name="ModId">病院を足した MOD の ID．分からなければ null．</param>
/// <param name="Icon">アイコンのファイル名．無ければ null．</param>
/// <param name="IsUnlocked">解放済みか．分からなければ null．</param>
/// <param name="NeedId">医療の需要の ID．</param>
/// <param name="SupplyProductIds">使える医療品の製品の ID．</param>
/// <param name="PerHundredPopsPerMonth">100 人あたり月あたりの消費量（倍率を掛けていない値）．</param>
public sealed record Hospital(string Id, LocalizedNames Names, string? ModId, string? Icon, bool? IsUnlocked,
    string NeedId, ImmutableArray<string> SupplyProductIds, Rational PerHundredPopsPerMonth);

/// <summary>住宅による，需要の消費の増加．</summary>
/// <param name="NeedId">需要の ID．</param>
/// <param name="Percent">増加率（百分率．10 なら 1.1 倍）．</param>
public sealed record NeedIncrease(string NeedId, Rational Percent);

/// <summary>住宅による，Unity の増加．</summary>
/// <param name="NeedIds">条件になる需要の ID．</param>
/// <param name="Percent">増加率（百分率）．</param>
public sealed record UnityIncrease(ImmutableArray<string> NeedIds, Rational Percent);

/// <summary>住宅の段階の 1 つ．</summary>
/// <param name="Id">住宅の ID．</param>
/// <param name="Names">名前．</param>
/// <param name="ModId">住宅を足した MOD の ID．分からなければ null．</param>
/// <param name="Icon">アイコンのファイル名．無ければ null．</param>
/// <param name="IsUnlocked">解放済みか．分からなければ null．</param>
/// <param name="Capacity">収容人数．分からなければ 0．</param>
/// <param name="NeedsIncreases">需要ごとの消費の増加．</param>
/// <param name="UnityIncreases">Unity の増加．</param>
public sealed record Housing(string Id, LocalizedNames Names, string? ModId, string? Icon, bool? IsUnlocked,
    int Capacity, ImmutableArray<NeedIncrease> NeedsIncreases, ImmutableArray<UnityIncrease> UnityIncreases);

/// <summary>データセットの，集落の情報．</summary>
/// <param name="Needs">需要．</param>
/// <param name="FoodCategories">食料の区分．</param>
/// <param name="Foods">食料．</param>
/// <param name="Modules">施設．</param>
/// <param name="Hospitals">病院．</param>
/// <param name="Housing">住宅の段階．</param>
/// <param name="LandfillProductId">ごみの製品の ID．分からなければ null．</param>
/// <param name="LandfillPerPopPerMonth">1 人あたり月あたりのごみの量．分からなければ null．</param>
/// <param name="CurrentPopulation">書き出したときの人口（全集落の合計．0〜<see cref="MaxPopulation"/>）．分からなければ null．</param>
public sealed record SettlementData(ImmutableArray<PopNeed> Needs, ImmutableArray<FoodCategory> FoodCategories,
    ImmutableArray<Food> Foods, ImmutableArray<SettlementModule> Modules, ImmutableArray<Hospital> Hospitals,
    ImmutableArray<Housing> Housing, string? LandfillProductId, Rational? LandfillPerPopPerMonth,
    long? CurrentPopulation = null)
{
    /// <summary>扱う人口の上限．</summary>
    public const long MaxPopulation = 1_000_000_000;
}
