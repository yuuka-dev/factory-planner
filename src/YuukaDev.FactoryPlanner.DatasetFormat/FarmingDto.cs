using System;
using System.Collections.Generic;

namespace YuukaDev.FactoryPlanner.DatasetFormat;

/// <summary>農場・作物・肥料・畜産のデータ（<c>farming</c>）の入れ物．割合は百分率（50 なら 50%）．</summary>
public sealed class FarmingDto
{
    /// <summary>作物．</summary>
    public List<CropDto> Crops { get; } = new();

    /// <summary>農場（畑と温室）．</summary>
    public List<FarmDto> Farms { get; } = new();

    /// <summary>肥料．</summary>
    public List<FertilizerDto> Fertilizers { get; } = new();

    /// <summary>畜産の建物．</summary>
    public List<AnimalFarmDto> AnimalFarms { get; } = new();

    /// <summary>同じ作物を続けて植えたときの，肥沃度の消費の増加．分からなければ null（書かない）．</summary>
    public decimal? SameCropFertilityPenaltyPercent { get; set; }

    /// <summary>肥沃度が 100% を超えているときの，自然に戻る速さの倍率．分からなければ null（書かない）．</summary>
    public decimal? ReplenishAbove100Percent { get; set; }

    /// <summary>肥沃度が 100% を超えた分に応じて，作物の肥沃度の消費が増える倍率．分からなければ null（書かない）．</summary>
    public decimal? CropDemandAbove100Percent { get; set; }

    /// <summary>作付けの枠の数．分からなければ null（書かない）．</summary>
    public int? CropSlots { get; set; }

    /// <summary>収量の倍率（難易度の設定と布告で変わる，書き出したときの値）．</summary>
    public decimal YieldMultiplierPercent { get; set; } = 100m;

    /// <summary>水の消費の倍率（書き出したときの値）．</summary>
    public decimal WaterMultiplierPercent { get; set; } = 100m;
}

/// <summary>作物の 1 つ．</summary>
public sealed class CropDto
{
    /// <summary>作物の ID．</summary>
    public string Id { get; set; } = "";

    /// <summary>言語コードごとの名前．</summary>
    public SortedDictionary<string, string> Names { get; } = new(StringComparer.Ordinal);

    /// <summary>アイコンのファイル名．無ければ null（<c>icon</c> を書かない）．</summary>
    public string? Icon { get; set; }

    /// <summary>この作物を定義している MOD の ID．</summary>
    public string Mod { get; set; } = "";

    /// <summary>そのゲームで解放済みかどうか．</summary>
    public bool IsUnlocked { get; set; }

    /// <summary>とれる製品の ID．何もとれない作物（休ませる枠）は null（<c>product</c> を書かない）．</summary>
    public string? Product { get; set; }

    /// <summary>育つまでの日数．</summary>
    public int DaysToGrow { get; set; }

    /// <summary>植え始めるのに要る肥沃度．</summary>
    public decimal MinFertilityPercent { get; set; }

    /// <summary>温室でしか育たないか．</summary>
    public bool RequiresGreenhouse { get; set; }
}

/// <summary>農場の 1 つ．建物と共通の項目は <see cref="BuildingBaseDto"/>．</summary>
public sealed class FarmDto : BuildingBaseDto
{
    /// <summary>温室か．</summary>
    public bool IsGreenhouse { get; set; }

    /// <summary>水やりと肥料に対応しているか．</summary>
    public bool HasIrrigationAndFertilizer { get; set; }

    /// <summary>肥沃度が自然に戻る速さ（1 日あたり）．</summary>
    public decimal FertilityReplenishPercentPerDay { get; set; }

    /// <summary>収量の倍率．</summary>
    public decimal YieldMultiplierPercent { get; set; }

    /// <summary>水と肥沃度の消費の倍率．</summary>
    public decimal DemandsMultiplierPercent { get; set; }

    /// <summary>水の製品の ID．分からなければ null（<c>waterProduct</c> を書かない）．</summary>
    public string? WaterProduct { get; set; }

    /// <summary>雨で集まる水（1 日あたり）．</summary>
    public decimal RainWaterPerDay { get; set; }

    /// <summary>蒸発する水（1 日あたり）．</summary>
    public decimal EvaporationPerDay { get; set; }

    /// <summary>この農場で育てたときの，作物ごとの値．</summary>
    public List<FarmCropDto> Crops { get; } = new();
}

/// <summary>ある農場で，ある作物を育てたときの値．</summary>
public sealed class FarmCropDto
{
    /// <summary>作物の ID．</summary>
    public string Crop { get; set; } = "";

    /// <summary>1 回の収穫の量（肥沃度 100% のとき）．</summary>
    public decimal Yield { get; set; }

    /// <summary>水の消費（1 日あたり）．</summary>
    public decimal WaterPerDay { get; set; }

    /// <summary>肥沃度の消費（1 日あたり）．</summary>
    public decimal FertilityPercentPerDay { get; set; }
}

/// <summary>肥料の 1 つ．</summary>
public sealed class FertilizerDto
{
    /// <summary>製品の ID．</summary>
    public string Product { get; set; } = "";

    /// <summary>1 個で上がる肥沃度．</summary>
    public decimal FertilityPercentPerQuantity { get; set; }

    /// <summary>この肥料で上げられる肥沃度の上限．</summary>
    public decimal MaxFertilityPercent { get; set; }
}

/// <summary>畜産の建物の 1 つ．建物と共通の項目は <see cref="BuildingBaseDto"/>．</summary>
public sealed class AnimalFarmDto : BuildingBaseDto
{
    /// <summary>飼える数．</summary>
    public int Capacity { get; set; }

    /// <summary>えさ．</summary>
    public AnimalFlowDto Food { get; set; } = new();

    /// <summary>水．</summary>
    public AnimalFlowDto Water { get; set; } = new();

    /// <summary>飼っている間にとれる製品．無ければ null（<c>produced</c> を書かない）．</summary>
    public AnimalFlowDto? Produced { get; set; }

    /// <summary>と畜でとれる製品．</summary>
    public CarcassDto Carcass { get; set; } = new();

    /// <summary>100 匹あたり月あたりに，生まれる数．</summary>
    public decimal BornPer100PerMonth { get; set; }
}

/// <summary>畜産の建物で，飼っている間に出入りする製品 1 つの量．</summary>
public sealed class AnimalFlowDto
{
    /// <summary>製品の ID．</summary>
    public string Product { get; set; } = "";

    /// <summary>1 匹あたり月あたりの量．</summary>
    public decimal PerAnimalPerMonth { get; set; }
}

/// <summary>と畜でとれる製品．</summary>
public sealed class CarcassDto
{
    /// <summary>製品の ID．</summary>
    public string Product { get; set; } = "";

    /// <summary>1 匹あたりの量．</summary>
    public decimal PerAnimal { get; set; }
}
