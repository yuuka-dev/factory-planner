using System;
using System.Collections.Generic;

namespace YuukaDev.FactoryPlanner.DatasetFormat;

/// <summary>
/// 集落のデータ（<c>settlement</c>）の入れ物．量は，倍率を掛けていない基準の値で，
/// 倍率は需要ごと（<see cref="PopNeedDto.ConsumptionMultiplier"/>）に別に持つ．
/// </summary>
public sealed class SettlementDto
{
    /// <summary>需要．</summary>
    public List<PopNeedDto> Needs { get; } = new();

    /// <summary>食料の区分．</summary>
    public List<FoodCategoryDto> FoodCategories { get; } = new();

    /// <summary>食料．</summary>
    public List<FoodDto> Foods { get; } = new();

    /// <summary>需要を満たす施設．</summary>
    public List<SettlementModuleDto> Modules { get; } = new();

    /// <summary>病院．</summary>
    public List<HospitalDto> Hospitals { get; } = new();

    /// <summary>住宅（段階ごと）．</summary>
    public List<HousingDto> Housing { get; } = new();

    /// <summary>ごみの製品の ID．分からなければ null（<c>landfillProduct</c> を書かない）．</summary>
    public string? LandfillProduct { get; set; }

    /// <summary>1 人あたり月あたりの，基本のごみの量．分からなければ null（<c>landfillPerPopPerMonth</c> を書かない）．</summary>
    public decimal? LandfillPerPopPerMonth { get; set; }

    /// <summary>書き出したときの人口（全集落の合計）．分からなければ null（<c>currentPopulation</c> を書かない）．</summary>
    public long? CurrentPopulation { get; set; }
}

/// <summary>需要の 1 つ．</summary>
public sealed class PopNeedDto
{
    /// <summary>需要の ID．</summary>
    public string Id { get; set; } = "";

    /// <summary>言語コードごとの名前．</summary>
    public SortedDictionary<string, string> Names { get; } = new(StringComparer.Ordinal);

    /// <summary>種類（<see cref="DatasetFields"/> の <c>NeedKind…</c>）．</summary>
    public string Kind { get; set; } = "";

    /// <summary>満たしたときの Unity（基準の値）．</summary>
    public decimal Unity { get; set; }

    /// <summary>消費の倍率（1 が等倍）．</summary>
    public decimal ConsumptionMultiplier { get; set; } = 1m;

    /// <summary>Unity の倍率（1 が等倍）．</summary>
    public decimal UnityMultiplier { get; set; } = 1m;
}

/// <summary>食料の区分の 1 つ．</summary>
public sealed class FoodCategoryDto
{
    /// <summary>区分の ID．</summary>
    public string Id { get; set; } = "";

    /// <summary>言語コードごとの名前．</summary>
    public SortedDictionary<string, string> Names { get; } = new(StringComparer.Ordinal);

    /// <summary>健康に効く区分か．</summary>
    public bool HasHealthBenefit { get; set; }
}

/// <summary>食料の 1 つ．</summary>
public sealed class FoodDto
{
    /// <summary>製品の ID．</summary>
    public string Product { get; set; } = "";

    /// <summary>区分の ID．</summary>
    public string Category { get; set; } = "";

    /// <summary>100 人あたり月あたりの消費量（基準の値）．</summary>
    public decimal PerHundredPopsPerMonth { get; set; }

    /// <summary>供給したときの Unity（基準の値）．</summary>
    public decimal Unity { get; set; }
}

/// <summary>需要を満たす施設の 1 つ．</summary>
public sealed class SettlementModuleDto
{
    /// <summary>施設の ID．</summary>
    public string Id { get; set; } = "";

    /// <summary>言語コードごとの名前．</summary>
    public SortedDictionary<string, string> Names { get; } = new(StringComparer.Ordinal);

    /// <summary>アイコンのファイル名．無ければ null（<c>icon</c> を書かない）．</summary>
    public string? Icon { get; set; }

    /// <summary>この施設を定義している MOD の ID．</summary>
    public string Mod { get; set; } = "";

    /// <summary>そのゲームで解放済みかどうか．</summary>
    public bool IsUnlocked { get; set; }

    /// <summary>満たす需要の ID．</summary>
    public string Need { get; set; } = "";

    /// <summary>入れる製品と量．入れる物が電力なら null（<see cref="ElectricityKwPerPop"/> に入れる）．</summary>
    public SettlementFlowDto? Input { get; set; }

    /// <summary>出す製品と量．出さなければ null．</summary>
    public SettlementFlowDto? Output { get; set; }

    /// <summary>1 人あたりの電力（kW）．0 なら <c>electricityKwPerPop</c> を書かない．</summary>
    public decimal ElectricityKwPerPop { get; set; }
}

/// <summary>施設が入れるか出す，製品 1 つの量．</summary>
public sealed class SettlementFlowDto
{
    /// <summary>製品の ID．</summary>
    public string Product { get; set; } = "";

    /// <summary>1 人あたり月あたりの量（基準の値）．</summary>
    public decimal PerPopPerMonth { get; set; }
}

/// <summary>病院の 1 つ．</summary>
public sealed class HospitalDto
{
    /// <summary>病院の ID．</summary>
    public string Id { get; set; } = "";

    /// <summary>言語コードごとの名前．</summary>
    public SortedDictionary<string, string> Names { get; } = new(StringComparer.Ordinal);

    /// <summary>アイコンのファイル名．無ければ null（<c>icon</c> を書かない）．</summary>
    public string? Icon { get; set; }

    /// <summary>この病院を定義している MOD の ID．</summary>
    public string Mod { get; set; } = "";

    /// <summary>そのゲームで解放済みかどうか．</summary>
    public bool IsUnlocked { get; set; }

    /// <summary>満たす需要の ID．</summary>
    public string Need { get; set; } = "";

    /// <summary>使える医療品の製品の ID．</summary>
    public List<string> Supplies { get; } = new();

    /// <summary>100 人あたり月あたりの，医療品の消費量（基準の値）．</summary>
    public decimal PerHundredPopsPerMonth { get; set; }
}

/// <summary>住宅の 1 つ（段階ごと）．</summary>
public sealed class HousingDto
{
    /// <summary>住宅の ID．</summary>
    public string Id { get; set; } = "";

    /// <summary>言語コードごとの名前．</summary>
    public SortedDictionary<string, string> Names { get; } = new(StringComparer.Ordinal);

    /// <summary>アイコンのファイル名．無ければ null（<c>icon</c> を書かない）．</summary>
    public string? Icon { get; set; }

    /// <summary>この住宅を定義している MOD の ID．</summary>
    public string Mod { get; set; } = "";

    /// <summary>そのゲームで解放済みかどうか．</summary>
    public bool IsUnlocked { get; set; }

    /// <summary>収容人数．</summary>
    public int Capacity { get; set; }

    /// <summary>需要ごとの，消費の増加率．</summary>
    public List<NeedIncreaseDto> NeedsIncreases { get; } = new();

    /// <summary>満たした需要の組み合わせごとの，Unity の増加率．</summary>
    public List<UnityIncreaseDto> UnityIncreases { get; } = new();
}

/// <summary>住宅による，需要 1 つの消費の増加．</summary>
public sealed class NeedIncreaseDto
{
    /// <summary>需要の ID．</summary>
    public string Need { get; set; } = "";

    /// <summary>増加率（百分率．10 なら 10% 増し）．</summary>
    public decimal Percent { get; set; }
}

/// <summary>住宅による，Unity の増加（挙げた需要を全部満たしたとき）．</summary>
public sealed class UnityIncreaseDto
{
    /// <summary>満たす必要のある需要の ID．</summary>
    public List<string> Needs { get; } = new();

    /// <summary>増加率（百分率）．</summary>
    public decimal Percent { get; set; }
}
