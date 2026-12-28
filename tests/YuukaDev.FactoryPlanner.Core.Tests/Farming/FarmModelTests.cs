using YuukaDev.FactoryPlanner.Core.Farming;

namespace YuukaDev.FactoryPlanner.Core.Tests;

/// <summary>農場の式（架空の数字を手で計算した値と突き合わせる）．</summary>
public class FarmModelTests
{
    private static Rational R(decimal value) => Rational.FromDecimal(value);

    private static Rational Q(long numerator, long denominator) => new(numerator, denominator);

    private static Crop MakeCrop(string id, int days, string? product = null) =>
        new(id, LocalizedNames.Empty, ModId: null, Icon: null, IsUnlocked: true, product ?? "P" + id, days,
            MinFertilityPercent: 0, RequiresGreenhouse: false);

    private static FarmCrop Row(string crop, decimal yield, decimal water, decimal fertility) =>
        new(crop, R(yield), R(water), R(fertility));

    // 作物: A（40 日），B（60 日），G（肥沃度を戻す．50 日），H（消費なし．30 日）
    private static readonly FarmCrop[] Rows =
    [
        Row("A", 100, 0.5m, 0.8m), Row("B", 90, 1.0m, 1.2m), Row("G", 0, 0.2m, -0.6m), Row("H", 10, 0, 0),
    ];

    // 農場の倍率（130 と 140）は，行の値にすでに掛かっているので，式では使わない
    private static Farm MakeFarm(int replenish = 2, bool irrigation = true, params FarmCrop[] rows) =>
        new("F", LocalizedNames.Empty, ModId: null, Icon: null, IsUnlocked: true, Workers: 1, BuildCost: null,
            IsGreenhouse: false, irrigation, replenish, YieldMultiplierPercent: 130, DemandsMultiplierPercent: 140,
            "Water", RainWaterPerDay: 7, EvaporationPerDay: 3, [.. rows.Length > 0 ? rows : Rows]);

    // p = 25%，a = 150%，m = 200%，収量の倍率 120%，水の倍率 80%
    private static readonly FarmingData Data = new(
        [MakeCrop("A", 40), MakeCrop("B", 60), MakeCrop("G", 50), MakeCrop("H", 30)],
        Farms: [], Fertilizers: [], AnimalFarms: [],
        SameCropFertilityPenaltyPercent: 25, ReplenishAbove100Percent: 150, CropSlots: 4,
        YieldMultiplierPercent: 120, WaterMultiplierPercent: 80)
    {
        CropDemandAbove100Percent = 200,
    };

    // 定数の無いデータ（p = 0・a = 1・m = 0 として計算する）．倍率は 100
    private static readonly FarmingData Plain = Data with
    {
        SameCropFertilityPenaltyPercent = null, ReplenishAbove100Percent = null, CropSlots = null,
        CropDemandAbove100Percent = null, YieldMultiplierPercent = 100, WaterMultiplierPercent = 100,
    };

    // 1 個で肥沃度が 4 上がり 90% まで／5 上がり 150% まで
    private static readonly Fertilizer Weak = new("Weak", 4, 90);
    private static readonly Fertilizer Strong = new("Strong", 5, 150);

    private static FarmEstimate Estimate(string crops, Fertilizer? fertilizer = null, Rational? target = null,
        bool penalty = false, Farm? farm = null, FarmingData? data = null) =>
        Assert.IsType<FarmEstimate>(FarmModel.Estimate(data ?? Data,
            new FarmPlan(farm ?? MakeFarm(), [.. crops.Select(crop => crop.ToString())], fertilizer, target, penalty)));

    // 枠 1 つ: つり合い 100 − 0.8 ÷ 2 × 100 = 60．収量 100 × 0.6 × 1.2 × 30 ÷ 40．水 0.5 × 30 × 0.8
    [Fact]
    public void SingleSlot_NoFertilizer()
    {
        var estimate = Estimate("A");

        Assert.Equal((Rational)40, estimate.RotationDays);
        Assert.Equal(R(0.8m), estimate.AverageConsumptionPercentPerDay);
        Assert.Equal((Rational)60, estimate.NaturalEquilibriumPercent);
        Assert.Equal((Rational)60, estimate.FertilityPercent);
        Assert.Equal(Rational.Zero, estimate.FertilityNeededPercentPerDay);
        Assert.Equal(Rational.Zero, estimate.FertilizerPerMonth);
        Assert.Equal((Rational)12, estimate.WaterPerMonth);
        Assert.Equal([new FarmCropOutput("A", "PA", 54, 1)], estimate.Crops);
    }

    // 枠 1 つは，いつも同じ作物が続く扱い（消費が 1.25 倍）．数えないこともできる
    [Fact]
    public void SingleSlot_CountsAsSameCropInARow()
    {
        var estimate = Estimate("A", penalty: true);

        Assert.Equal((Rational)1, estimate.AverageConsumptionPercentPerDay);
        Assert.Equal((Rational)50, estimate.NaturalEquilibriumPercent);
        Assert.Equal((Rational)45, Assert.Single(estimate.Crops).PerMonth);
        // 既定は，数える
        Assert.True(new FarmPlan(MakeFarm(), ["A"], null).SameCropPenalty);
    }

    // 違う作物の並びは，増加が無い．消費は日数で重みを付けた平均．収量と水は一巡の日数で割る
    [Fact]
    public void Rotation_AveragesByDays()
    {
        var estimate = Estimate("AB", penalty: true);

        Assert.Equal((Rational)100, estimate.RotationDays);
        Assert.Equal(R(1.04m), estimate.AverageConsumptionPercentPerDay);
        Assert.Equal((Rational)48, estimate.FertilityPercent);
        Assert.Equal(R(19.2m), estimate.WaterPerMonth);
        Assert.Equal(
            [new FarmCropOutput("A", "PA", R(17.28m), R(0.4m)), new FarmCropOutput("B", "PB", R(15.552m), R(0.6m))],
            estimate.Crops);
    }

    // 同じ作物が続く枠だけ増える．一巡してつながる向きも数える
    [Theory]
    [InlineData("AAB")]
    [InlineData("ABA")]
    [InlineData("BAA")]
    public void SameCropInARow_IsPenalizedAlsoAcrossTheEnd(string crops)
    {
        var estimate = Estimate(crops, penalty: true);

        // (0.8 × 40 + 0.8 × 1.25 × 40 + 1.2 × 60) ÷ 140 = 36/35
        Assert.Equal(Q(36, 35), estimate.AverageConsumptionPercentPerDay);
        Assert.Equal(Q(340, 7), estimate.FertilityPercent);
        var a = estimate.Crops.Single(row => row.CropId == "A");
        Assert.Equal(Q(1224, 49), a.PerMonth);
        Assert.Equal(Q(4, 7), a.TimeShare);
    }

    // 作物ごとの行は，作付けに最初に出た順
    [Fact]
    public void CropRows_AreInFirstAppearanceOrder()
    {
        Assert.Equal(["B", "A", "H"], Estimate("BABH").Crops.Select(row => row.CropId));
    }

    // 目標 100 以下の肥料: 要る肥沃度 = 0.8 − (100 − 90) × 2 ÷ 100 = 0.6．量 = 0.6 × 30 ÷ 4
    [Fact]
    public void Fertilizer_TargetUpTo100()
    {
        var estimate = Estimate("A", Weak);

        Assert.Equal((Rational)60, estimate.NaturalEquilibriumPercent);
        Assert.Equal((Rational)90, estimate.FertilityPercent);
        Assert.Equal(R(0.6m), estimate.FertilityNeededPercentPerDay);
        Assert.Equal(R(4.5m), estimate.FertilizerPerMonth);
        Assert.Equal((Rational)81, Assert.Single(estimate.Crops).PerMonth);
    }

    // 目標 100 超: 0.8 × (1 + 2 × 0.5) + (150 − 100) × 2 ÷ 100 × 1.5 = 3.1．量 = 3.1 × 30 ÷ 5
    [Fact]
    public void Fertilizer_TargetAbove100()
    {
        var estimate = Estimate("A", Strong);

        Assert.Equal((Rational)150, estimate.FertilityPercent);
        Assert.Equal(R(3.1m), estimate.FertilityNeededPercentPerDay);
        Assert.Equal(R(18.6m), estimate.FertilizerPerMonth);
        Assert.Equal((Rational)135, Assert.Single(estimate.Crops).PerMonth);
    }

    // 目標は肥料の上限で切る．つり合い以下の目標は，肥料が要らない
    [Theory]
    [InlineData(200, 150, "18.6")]
    [InlineData(80, 80, "2.4")]
    [InlineData(60, 60, "0")]
    [InlineData(10, 60, "0")]
    [InlineData(-5, 60, "0")]
    public void Fertilizer_TargetIsClamped(int target, int fertility, string perMonth)
    {
        var estimate = Estimate("A", Strong, target);

        Assert.Equal((Rational)fertility, estimate.FertilityPercent);
        Assert.Equal(R(decimal.Parse(perMonth, CultureInfo.InvariantCulture)), estimate.FertilizerPerMonth);
    }

    // 肥沃度を戻す作物: 消費が負なら，つり合いは 100 を超える．続けて植えても増えない
    [Fact]
    public void RestoringCrop_PushesEquilibriumAbove100()
    {
        var estimate = Estimate("G", penalty: true);

        // 100 + 0.6 ÷ (2 × 1.5) × 100 = 120
        Assert.Equal(R(-0.6m), estimate.AverageConsumptionPercentPerDay);
        Assert.Equal((Rational)120, estimate.NaturalEquilibriumPercent);
        Assert.Equal((Rational)120, estimate.FertilityPercent);
    }

    // 戻す作物に肥料を足す: −0.6 + (150 − 100) × 2 ÷ 100 × 1.5 = 0.9
    [Fact]
    public void RestoringCrop_WithFertilizer()
    {
        var estimate = Estimate("G", Strong);

        Assert.Equal(R(0.9m), estimate.FertilityNeededPercentPerDay);
        Assert.Equal(R(5.4m), estimate.FertilizerPerMonth);
    }

    // 使う作物と戻す作物の並び: 増える分（m）は，使う分にだけ掛かる
    [Fact]
    public void MixedRotation_AppliesExtraDemandToPositivePartOnly()
    {
        var natural = Estimate("AG", penalty: true);
        var fertilized = Estimate("AG", Strong, penalty: true);

        // c̄ = (0.8 × 40 − 0.6 × 50) ÷ 90 = 1/45
        Assert.Equal(Q(1, 45), natural.AverageConsumptionPercentPerDay);
        Assert.Equal(Q(890, 9), natural.NaturalEquilibriumPercent);
        // 32/90 × 2 − 30/90 + 1.5 = 169/90
        Assert.Equal(Q(169, 90), fertilized.FertilityNeededPercentPerDay);
        Assert.Equal(Q(169, 15), fertilized.FertilizerPerMonth);
    }

    // 肥料に対応しない農場は，肥料を無いものとして扱い，水は 0
    [Fact]
    public void FarmWithoutIrrigation_HasNoFertilizerAndNoWater()
    {
        var estimate = Estimate("A", Strong, farm: MakeFarm(irrigation: false));

        Assert.Equal((Rational)60, estimate.FertilityPercent);
        Assert.Equal(Rational.Zero, estimate.FertilizerPerMonth);
        Assert.Equal(Rational.Zero, estimate.WaterPerMonth);
        Assert.Equal((Rational)54, Assert.Single(estimate.Crops).PerMonth);
    }

    // 定数の無いデータは p = 0・a = 1・m = 0
    [Fact]
    public void MissingConstants_UseNeutralValues()
    {
        var single = Estimate("A", penalty: true, data: Plain);
        Assert.Equal((Rational)60, single.FertilityPercent);
        Assert.Equal((Rational)45, Assert.Single(single.Crops).PerMonth);
        Assert.Equal((Rational)15, single.WaterPerMonth);

        // 0.8 + 50 × 2 ÷ 100 × 1 = 1.8
        Assert.Equal(R(1.8m), Estimate("A", Strong, data: Plain).FertilityNeededPercentPerDay);
        Assert.Equal((Rational)130, Estimate("G", data: Plain).NaturalEquilibriumPercent);
    }

    // 自然に戻る速さが 0 のときは，0 で割らない
    [Theory]
    [InlineData("A", 0)]
    [InlineData("H", 100)]
    [InlineData("G", 100)]
    public void NoReplenishment_EquilibriumIsZeroOrFull(string crop, int equilibrium)
    {
        var estimate = Estimate(crop, farm: MakeFarm(replenish: 0));

        Assert.Equal((Rational)equilibrium, estimate.NaturalEquilibriumPercent);
    }

    // 戻る速さが 0 でも，肥料の量は出る: 0.8 × 2
    [Fact]
    public void NoReplenishment_WithFertilizer()
    {
        Assert.Equal(R(1.6m), Estimate("A", Strong, farm: MakeFarm(replenish: 0)).FertilityNeededPercentPerDay);
    }

    // 100% 超の戻る速さの倍率が 0 でも 0 で割らない．要る肥沃度が負になったら 0
    [Fact]
    public void ZeroReplenishAbove100_NeverNegativeFertilizer()
    {
        var data = Data with { ReplenishAbove100Percent = 0 };

        Assert.Equal((Rational)100, Estimate("G", data: data).NaturalEquilibriumPercent);
        var fertilized = Estimate("G", Strong, data: data);
        Assert.Equal((Rational)150, fertilized.FertilityPercent);
        Assert.Equal(Rational.Zero, fertilized.FertilityNeededPercentPerDay);
        Assert.Equal(Rational.Zero, fertilized.FertilizerPerMonth);
    }

    // 1 個で上がる肥沃度が 0 以下の肥料は，無いものとして扱う
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void UselessFertilizer_IsIgnored(int perQuantity)
    {
        var estimate = Estimate("A", new Fertilizer("Bad", perQuantity, 150));

        Assert.Equal((Rational)60, estimate.FertilityPercent);
        Assert.Equal(Rational.Zero, estimate.FertilizerPerMonth);
    }

    // 作付けが空，農場の行に無い作物，データに無い作物，一巡の日数が 0 は null
    [Fact]
    public void UnusablePlans_AreNull()
    {
        var farm = MakeFarm(rows: [Row("A", 1, 1, 1), Row("Gone", 1, 1, 1), Row("Zero", 1, 1, 1)]);
        var data = Data with { Crops = [.. Data.Crops, MakeCrop("Zero", 0)] };
        FarmEstimate? Try(ImmutableArray<string> crops) => FarmModel.Estimate(data, new FarmPlan(farm, crops, null));

        Assert.Null(Try([]));
        Assert.Null(Try(default));
        Assert.Null(Try(["A", "B"]));       // B は農場の行に無い
        Assert.Null(Try(["Gone"]));         // データに無い
        Assert.Null(Try(["Zero"]));         // 日数が 0
        Assert.NotNull(Try(["A"]));
    }
}
