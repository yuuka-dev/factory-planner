using System.Collections.Generic;

namespace YuukaDev.FactoryPlanner.Export;

/// <summary>
/// ゲームから読んだままの，農場・作物・肥料・畜産のデータ．ゲームの型には依存しない．
/// 割合は百分率（50 なら 50%）．量は，難易度の倍率を掛けていない値．倍率は別に持つ．
/// </summary>
public sealed class RawFarming
{
    /// <summary>作物．</summary>
    public List<RawCrop> Crops { get; } = new();

    /// <summary>農場（畑と温室）．</summary>
    public List<RawFarm> Farms { get; } = new();

    /// <summary>肥料．</summary>
    public List<RawFertilizer> Fertilizers { get; } = new();

    /// <summary>畜産の建物．</summary>
    public List<RawAnimalFarm> AnimalFarms { get; } = new();

    /// <summary>同じ作物を続けて植えたときの，肥沃度の消費の増加（百分率）．読めなければ null．</summary>
    public decimal? SameCropFertilityPenaltyPercent { get; set; }

    /// <summary>肥沃度が 100% を超えているときの，自然に戻る速さの倍率（百分率）．読めなければ null．</summary>
    public decimal? ReplenishAbove100Percent { get; set; }

    /// <summary>肥沃度が 100% を超えた分に応じて，作物の肥沃度の消費が増える倍率（百分率）．読めなければ null．</summary>
    public decimal? CropDemandAbove100Percent { get; set; }

    /// <summary>作付けの枠の数．読めなければ null．</summary>
    public int? CropSlots { get; set; }

    /// <summary>収量の倍率（百分率）．難易度の設定と布告で変わる，書き出したときの値．</summary>
    public decimal YieldMultiplierPercent { get; set; } = 100m;

    /// <summary>水の消費の倍率（百分率）．書き出したときの値．</summary>
    public decimal WaterMultiplierPercent { get; set; } = 100m;
}

/// <summary>作物の 1 つ．</summary>
public sealed class RawCrop
{
    /// <summary>作物の ID．</summary>
    public string Id { get; set; } = "";

    /// <summary>この作物を定義している MOD の ID．</summary>
    public string ModId { get; set; } = "";

    /// <summary>アイコンの場所（ゲームの中のパス）．無ければ null．</summary>
    public string? IconPath { get; set; }

    /// <summary>解放済みか．</summary>
    public bool IsUnlocked { get; set; }

    /// <summary>表示言語での名前．</summary>
    public string Name { get; set; } = "";

    /// <summary>英語の名前．取れなければ null．</summary>
    public string? EnglishName { get; set; }

    /// <summary>とれる製品の ID．何もとれない作物（休ませる枠）は null．</summary>
    public string? ProductId { get; set; }

    /// <summary>育つまでの日数．</summary>
    public int DaysToGrow { get; set; }

    /// <summary>植え始めるのに要る肥沃度（百分率）．</summary>
    public decimal MinFertilityPercent { get; set; }

    /// <summary>温室でしか育たないか．</summary>
    public bool RequiresGreenhouse { get; set; }
}

/// <summary>農場の 1 つ．</summary>
public sealed class RawFarm
{
    /// <summary>建物としての項目（ID・名前・MOD・アイコン・解放・労働者・建設コスト）．レシピは持たない．</summary>
    public RawBuilding Building { get; set; } = new RawBuilding();

    /// <summary>温室か．</summary>
    public bool IsGreenhouse { get; set; }

    /// <summary>水やりと肥料に対応しているか．</summary>
    public bool HasIrrigationAndFertilizer { get; set; }

    /// <summary>肥沃度が自然に戻る速さ（1 日あたり．百分率）．</summary>
    public decimal FertilityReplenishPercentPerDay { get; set; }

    /// <summary>収量の倍率（百分率）．</summary>
    public decimal YieldMultiplierPercent { get; set; }

    /// <summary>水と肥沃度の消費の倍率（百分率）．</summary>
    public decimal DemandsMultiplierPercent { get; set; }

    /// <summary>水の製品の ID．読めなければ null．</summary>
    public string? WaterProductId { get; set; }

    /// <summary>雨で集まる水（1 日あたり）．</summary>
    public decimal RainWaterPerDay { get; set; }

    /// <summary>蒸発する水（1 日あたり）．</summary>
    public decimal EvaporationPerDay { get; set; }

    /// <summary>この農場で育てたときの，作物ごとの値（ゲームが農場の倍率を掛けたもの）．</summary>
    public List<RawFarmCrop> Crops { get; } = new();
}

/// <summary>ある農場で，ある作物を育てたときの値．</summary>
public sealed class RawFarmCrop
{
    /// <summary>作物の ID．</summary>
    public string CropId { get; set; } = "";

    /// <summary>1 回の収穫の量（肥沃度 100% のとき）．</summary>
    public decimal Yield { get; set; }

    /// <summary>水の消費（1 日あたり）．</summary>
    public decimal WaterPerDay { get; set; }

    /// <summary>肥沃度の消費（1 日あたり．百分率）．</summary>
    public decimal FertilityPercentPerDay { get; set; }
}

/// <summary>肥料の 1 つ．</summary>
public sealed class RawFertilizer
{
    /// <summary>製品の ID．</summary>
    public string ProductId { get; set; } = "";

    /// <summary>1 個で上がる肥沃度（百分率）．</summary>
    public decimal FertilityPercentPerQuantity { get; set; }

    /// <summary>この肥料で上げられる肥沃度の上限（百分率）．</summary>
    public decimal MaxFertilityPercent { get; set; }
}

/// <summary>畜産の建物の 1 つ．</summary>
public sealed class RawAnimalFarm
{
    /// <summary>建物としての項目（ID・名前・MOD・アイコン・解放・労働者・建設コスト）．レシピは持たない．</summary>
    public RawBuilding Building { get; set; } = new RawBuilding();

    /// <summary>飼える数．</summary>
    public int Capacity { get; set; }

    /// <summary>えさの製品の ID．</summary>
    public string FoodProductId { get; set; } = "";

    /// <summary>1 匹あたり月あたりの，えさの量．</summary>
    public decimal FoodPerAnimalPerMonth { get; set; }

    /// <summary>水の製品の ID．</summary>
    public string WaterProductId { get; set; } = "";

    /// <summary>1 匹あたり月あたりの，水の量．</summary>
    public decimal WaterPerAnimalPerMonth { get; set; }

    /// <summary>飼っている間にとれる製品（卵など）の ID．無ければ null．</summary>
    public string? ProducedProductId { get; set; }

    /// <summary>1 匹あたり月あたりの，とれる量．</summary>
    public decimal ProducedPerAnimalPerMonth { get; set; }

    /// <summary>と畜でとれる製品の ID．</summary>
    public string CarcassProductId { get; set; } = "";

    /// <summary>1 匹あたりの，と畜でとれる量．</summary>
    public decimal CarcassPerAnimal { get; set; }

    /// <summary>100 匹あたり月あたりに，生まれる数．</summary>
    public decimal BornPer100PerMonth { get; set; }
}
