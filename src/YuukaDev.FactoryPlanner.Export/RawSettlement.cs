using System.Collections.Generic;

namespace YuukaDev.FactoryPlanner.Export;

/// <summary>
/// ゲームから読んだままの，集落のデータ（需要・食料・施設・病院・住宅）．ゲームの型には依存しない．
/// 量は，倍率を掛けていない基準の値．倍率は <see cref="RawPopNeed.ConsumptionMultiplier"/> に別に持つ．
/// </summary>
public sealed class RawSettlement
{
    /// <summary>需要．</summary>
    public List<RawPopNeed> Needs { get; } = new();

    /// <summary>食料の区分．</summary>
    public List<RawFoodCategory> FoodCategories { get; } = new();

    /// <summary>食料．</summary>
    public List<RawFood> Foods { get; } = new();

    /// <summary>需要を満たす施設．</summary>
    public List<RawSettlementModule> Modules { get; } = new();

    /// <summary>病院．</summary>
    public List<RawHospital> Hospitals { get; } = new();

    /// <summary>住宅（段階ごと）．</summary>
    public List<RawHousing> Housing { get; } = new();

    /// <summary>ごみの製品の ID．読めなければ null．</summary>
    public string? LandfillProductId { get; set; }

    /// <summary>1 人あたり月あたりの，基本のごみの量．読めなければ null．</summary>
    public decimal? LandfillPerPopPerMonth { get; set; }

    /// <summary>書き出したときの人口（全集落の合計）．読めなければ null．</summary>
    public long? CurrentPopulation { get; set; }
}

/// <summary>需要の 1 つ．</summary>
public sealed class RawPopNeed
{
    /// <summary>需要の ID．</summary>
    public string Id { get; set; } = "";

    /// <summary>表示言語での名前．</summary>
    public string Name { get; set; } = "";

    /// <summary>英語の名前．取れなければ null．</summary>
    public string? EnglishName { get; set; }

    /// <summary>種類（<c>food</c>，<c>healthcare</c>，<c>other</c>）．</summary>
    public string Kind { get; set; } = "";

    /// <summary>満たしたときの Unity（基準の値）．</summary>
    public decimal Unity { get; set; }

    /// <summary>消費の倍率（1 が等倍）．難易度の設定と布告で変わる，書き出したときの値．</summary>
    public decimal ConsumptionMultiplier { get; set; } = 1m;

    /// <summary>Unity の倍率（1 が等倍）．書き出したときの値．</summary>
    public decimal UnityMultiplier { get; set; } = 1m;
}

/// <summary>食料の区分の 1 つ．</summary>
public sealed class RawFoodCategory
{
    /// <summary>区分の ID．</summary>
    public string Id { get; set; } = "";

    /// <summary>表示言語での名前．</summary>
    public string Name { get; set; } = "";

    /// <summary>英語の名前．取れなければ null．</summary>
    public string? EnglishName { get; set; }

    /// <summary>健康に効く区分か．</summary>
    public bool HasHealthBenefit { get; set; }
}

/// <summary>食料の 1 つ．</summary>
public sealed class RawFood
{
    /// <summary>製品の ID．</summary>
    public string ProductId { get; set; } = "";

    /// <summary>区分の ID．</summary>
    public string CategoryId { get; set; } = "";

    /// <summary>100 人あたり月あたりの消費量（基準の値）．</summary>
    public decimal PerHundredPopsPerMonth { get; set; }

    /// <summary>供給したときの Unity（基準の値）．</summary>
    public decimal Unity { get; set; }
}

/// <summary>需要を満たす施設の 1 つ．</summary>
public sealed class RawSettlementModule
{
    /// <summary>施設の ID．</summary>
    public string Id { get; set; } = "";

    /// <summary>この施設を定義している MOD の ID．</summary>
    public string ModId { get; set; } = "";

    /// <summary>アイコンの場所（ゲームの中のパス）．無ければ null．</summary>
    public string? IconPath { get; set; }

    /// <summary>解放済みか．</summary>
    public bool IsUnlocked { get; set; }

    /// <summary>表示言語での名前．</summary>
    public string Name { get; set; } = "";

    /// <summary>英語の名前．取れなければ null．</summary>
    public string? EnglishName { get; set; }

    /// <summary>満たす需要の ID．</summary>
    public string NeedId { get; set; } = "";

    /// <summary>入れる製品の ID．</summary>
    public string InputProductId { get; set; } = "";

    /// <summary>入れる製品が電力か（真なら，量の単位は kW）．</summary>
    public bool InputIsElectricity { get; set; }

    /// <summary>1 人あたり月あたりの消費量（基準の値）．</summary>
    public decimal InputPerPopPerMonth { get; set; }

    /// <summary>出す製品の ID．無ければ null．</summary>
    public string? OutputProductId { get; set; }

    /// <summary>1 人あたり月あたりの産出量（基準の値）．</summary>
    public decimal OutputPerPopPerMonth { get; set; }
}

/// <summary>病院の 1 つ．</summary>
public sealed class RawHospital
{
    /// <summary>病院の ID．</summary>
    public string Id { get; set; } = "";

    /// <summary>この病院を定義している MOD の ID．</summary>
    public string ModId { get; set; } = "";

    /// <summary>アイコンの場所（ゲームの中のパス）．無ければ null．</summary>
    public string? IconPath { get; set; }

    /// <summary>解放済みか．</summary>
    public bool IsUnlocked { get; set; }

    /// <summary>表示言語での名前．</summary>
    public string Name { get; set; } = "";

    /// <summary>英語の名前．取れなければ null．</summary>
    public string? EnglishName { get; set; }

    /// <summary>満たす需要の ID．</summary>
    public string NeedId { get; set; } = "";

    /// <summary>使える医療品の製品の ID．</summary>
    public List<string> SupplyProductIds { get; } = new();

    /// <summary>100 人あたり月あたりの，医療品の消費量（基準の値）．</summary>
    public decimal PerHundredPopsPerMonth { get; set; }
}

/// <summary>住宅の 1 つ（段階ごと）．</summary>
public sealed class RawHousing
{
    /// <summary>住宅の ID．</summary>
    public string Id { get; set; } = "";

    /// <summary>この住宅を定義している MOD の ID．</summary>
    public string ModId { get; set; } = "";

    /// <summary>アイコンの場所（ゲームの中のパス）．無ければ null．</summary>
    public string? IconPath { get; set; }

    /// <summary>解放済みか．</summary>
    public bool IsUnlocked { get; set; }

    /// <summary>表示言語での名前．</summary>
    public string Name { get; set; } = "";

    /// <summary>英語の名前．取れなければ null．</summary>
    public string? EnglishName { get; set; }

    /// <summary>収容人数．</summary>
    public int Capacity { get; set; }

    /// <summary>需要ごとの，消費の増加率．</summary>
    public List<RawNeedIncrease> NeedsIncreases { get; } = new();

    /// <summary>満たした需要の組み合わせごとの，Unity の増加率．</summary>
    public List<RawUnityIncrease> UnityIncreases { get; } = new();
}

/// <summary>住宅による，需要 1 つの消費の増加．</summary>
public sealed class RawNeedIncrease
{
    /// <summary>需要の ID．</summary>
    public string NeedId { get; set; } = "";

    /// <summary>増加率（百分率．10 なら 10% 増し）．</summary>
    public decimal Percent { get; set; }
}

/// <summary>住宅による，Unity の増加（挙げた需要を全部満たしたとき）．</summary>
public sealed class RawUnityIncrease
{
    /// <summary>満たす必要のある需要の ID．</summary>
    public List<string> NeedIds { get; } = new();

    /// <summary>増加率（百分率）．</summary>
    public decimal Percent { get; set; }
}
