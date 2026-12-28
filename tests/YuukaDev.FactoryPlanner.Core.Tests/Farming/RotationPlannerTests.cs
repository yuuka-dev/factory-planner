using System.Diagnostics;
using YuukaDev.FactoryPlanner.Core.Chains;
using YuukaDev.FactoryPlanner.Core.Farming;

namespace YuukaDev.FactoryPlanner.Core.Tests;

/// <summary>輪作の組み合わせ（架空のデータ）．</summary>
public class RotationPlannerTests
{
    private static Crop MakeCrop(string id, int days) =>
        new(id, LocalizedNames.Empty, ModId: null, Icon: null, IsUnlocked: true, "P" + id, days,
            MinFertilityPercent: 0, RequiresGreenhouse: false);

    private static FarmCrop Row(string crop, int yield, decimal water, decimal fertility) =>
        new(crop, yield, Rational.FromDecimal(water), Rational.FromDecimal(fertility));

    private static Farm MakeFarm(params FarmCrop[] rows) =>
        new("F", LocalizedNames.Empty, ModId: null, Icon: null, IsUnlocked: true, Workers: 1, BuildCost: null,
            IsGreenhouse: false, HasIrrigationAndFertilizer: true, FertilityReplenishPercentPerDay: 2,
            YieldMultiplierPercent: 100, DemandsMultiplierPercent: 100, "Water", RainWaterPerDay: 0, EvaporationPerDay: 0,
            [.. rows]);

    private static FarmingData MakeData(IEnumerable<Crop> crops, int? slots = 4) =>
        new([.. crops], Farms: [], Fertilizers: [], AnimalFarms: [], SameCropFertilityPenaltyPercent: 50,
            ReplenishAbove100Percent: null, slots, YieldMultiplierPercent: 100, WaterMultiplierPercent: 100);

    // A は 30 日で 60，B は 30 日で 40，C は 60 日で 100．Z は何もとれない
    private static readonly FarmingData Data =
        MakeData([MakeCrop("A", 30), MakeCrop("B", 30), MakeCrop("C", 60), MakeCrop("D", 30), MakeCrop("Z", 30)]);

    private static readonly Farm Field = MakeFarm(Row("A", 60, 0.5m, 0.4m), Row("B", 40, 1, 0.8m), Row("C", 100, 1, 0.6m),
        Row("D", 50, 1, 1.2m), Row("Z", 0, 1, 0.2m));

    // 肥沃度 100% を保つ肥料．1 面あたり月あたりの量は，A が 60，B が 40，C が 50
    private static readonly Fertilizer Compost = new("Compost", 4, 100);

    private static RotationResult Plan(Fertilizer? fertilizer, params (string Crop, int PerMonth)[] demands) =>
        RotationPlanner.Plan(Data, Field, fertilizer,
            [.. demands.Select(demand => new RotationDemand(demand.Crop, demand.PerMonth))]);

    private static Rational Sum(IEnumerable<Rational> values) => values.Aggregate(Rational.Zero, (total, value) => total + value);

    // 需要の 0.1% まで（多くても 0.01 面ぶん）の不足は，足りているとみなす（ChainRounding）
    private static bool IsEnough(RotationCropRow row) =>
        row.Output >= row.Demand - ChainRounding.Tolerance(row.Demand, row.Demand / row.FieldsNeeded);

    // どんな結果でも成り立つこと
    private static void AssertConsistent(FarmingData data, Farm farm, Fertilizer? fertilizer, RotationResult result)
    {
        var total = ChainRounding.Built(Sum(result.Crops.Select(row => row.FieldsNeeded)));
        Assert.InRange(result.Fields.Length, (int)total, ((int)total * 2) + 3);

        foreach (var field in result.Fields)
        {
            Assert.InRange(field.CropIds.Length, 1, data.CropSlots ?? 4);
            var expected = FarmModel.Estimate(data, new FarmPlan(farm, field.CropIds, fertilizer))!;
            Assert.Equal(expected.Crops, field.Estimate.Crops);
            Assert.Equal(expected.FertilizerPerMonth, field.Estimate.FertilizerPerMonth);
            Assert.Equal(expected.WaterPerMonth, field.Estimate.WaterPerMonth);
        }

        foreach (var row in result.Crops)
        {
            var outputs = result.Fields.SelectMany(field => field.Estimate.Crops).Where(crop => crop.CropId == row.CropId).ToList();
            Assert.Equal(Sum(outputs.Select(crop => crop.PerMonth)), row.Output);
            Assert.Equal(Sum(outputs.Select(crop => crop.TimeShare)), row.FieldsActual);
        }

        Assert.Equal(Sum(result.Fields.Select(field => field.Estimate.FertilizerPerMonth)), result.FertilizerPerMonth);
        Assert.Equal(Sum(result.Fields.Select(field => field.Estimate.WaterPerMonth)), result.WaterPerMonth);
        Assert.Equal(result.Crops.All(IsEnough), result.IsSatisfied);
    }

    // ゲームの値の端数で，必要な面数が整数をわずかに超えても，面を足さない
    [Fact]
    public void TinyExcess_DoesNotAddAField()
    {
        // A は 1 面あたり月 60．需要 120.01 は 2.0002 面
        var result = RotationPlanner.Plan(Data, Field, Compost, [new RotationDemand("A", Rational.FromDecimal(120.01m))]);

        Assert.Equal(2, result.Fields.Length);
        Assert.True(result.IsSatisfied);
        Assert.True(Assert.Single(result.Crops).IsSatisfied);   // 行の判定も，全体と同じ決まり（画面の不足の印に使う）
        Assert.False(new RotationCropRow("A", 2, 2, 120, 119).IsSatisfied);
        Assert.True(new RotationCropRow("A", 2, 2, 120, 120).IsSatisfied);
        Assert.Equal(new Rational(120, 1), Assert.Single(result.Crops).Output);

        // 0.1% を超える分は，足す
        Assert.Equal(3, RotationPlanner.Plan(Data, Field, Compost, [new RotationDemand("A", Rational.FromDecimal(120.5m))]).Fields.Length);
    }

    // 大きい需要でも，0.01 面を超える不足は足す（0.1% は 0.15 面ぶん）
    [Fact]
    public void LargeDemand_ShortageAboveAHundredthOfAField_AddsAField()
    {
        // B は，肥料なしで続けて植えると 1 面 16．150 面で 2400
        Assert.Equal(150, Plan(null, ("B", 2400)).Fields.Length);

        var result = Plan(null, ("B", 2401));

        Assert.Equal(151, result.Fields.Length);
        Assert.True(result.IsSatisfied);
        AssertConsistent(Data, Field, null, result);
    }

    // 許す不足: 需要の 0.1% と，1 台（面）の量の 0.01 の，小さい方
    [Fact]
    public void Tolerance_IsTheSmallerOfTheTwo()
    {
        Assert.Equal(new Rational(1, 10), ChainRounding.Tolerance(100, 60));
        Assert.Equal(new Rational(3, 5), ChainRounding.Tolerance(30000, 60));
    }

    // 枠の中で同じ作物が隣り合う数（一巡してつながる向きも数える）．枠が 1 つなら数えない
    private static int Adjacent(ImmutableArray<string> crops) =>
        crops.Length < 2 ? 0 : Enumerable.Range(0, crops.Length).Count(i => crops[i] == crops[(i + 1) % crops.Length]);

    private static void AssertSame(RotationResult a, RotationResult b)
    {
        Assert.Equal(a.Fields.Select(field => string.Join(',', field.CropIds)), b.Fields.Select(field => string.Join(',', field.CropIds)));
        Assert.Equal(a.Crops, b.Crops);
        Assert.Equal((a.FertilizerPerMonth, a.WaterPerMonth, a.IsSatisfied), (b.FertilizerPerMonth, b.WaterPerMonth, b.IsSatisfied));
    }

    // 需要が空か，全部 0 以下なら空
    [Fact]
    public void NoDemand_IsEmpty()
    {
        foreach (var result in new[] { Plan(Compost), Plan(Compost, ("A", 0), ("B", -5)), RotationResult.Empty })
        {
            Assert.Empty(result.Fields);
            Assert.Empty(result.Crops);
            Assert.Equal(Rational.Zero, result.FertilizerPerMonth);
            Assert.Equal(Rational.Zero, result.WaterPerMonth);
            Assert.True(result.IsSatisfied);
        }
    }

    // 作物 1 つ: 必要な面数の切り上げだけ面ができ，どれもその作物だけ
    [Fact]
    public void SingleCrop_UsesCeilingOfFields()
    {
        var result = Plan(Compost, ("A", 150));

        Assert.True(result.IsSatisfied);
        Assert.Equal(3, result.Fields.Length);
        Assert.All(result.Fields, field => Assert.Equal(["A"], field.CropIds));
        Assert.Equal(new RotationCropRow("A", new Rational(5, 2), 3, 150, 180), Assert.Single(result.Crops));
        AssertConsistent(Data, Field, Compost, result);
    }

    // 2 つの作物は，面の中で交互に植える
    [Fact]
    public void TwoCrops_AlternateInEachField()
    {
        var result = Plan(Compost, ("A", 60), ("B", 40));

        Assert.True(result.IsSatisfied);
        Assert.Equal(2, result.Fields.Length);
        Assert.All(result.Fields, field => Assert.Equal(["A", "B"], field.CropIds));
        Assert.Equal([new RotationCropRow("A", 1, 1, 60, 60), new RotationCropRow("B", 1, 1, 40, 40)], result.Crops);
        AssertConsistent(Data, Field, Compost, result);
    }

    // 同じ作物の需要が 2 行あれば足す
    [Fact]
    public void DuplicateDemands_AreSummed()
    {
        AssertSame(Plan(Compost, ("A", 60), ("B", 40)), Plan(Compost, ("A", 30), ("B", 40), ("A", 30)));
    }

    // 農場で育てられない作物，データに無い作物，何もとれない作物の需要は無視して，ほかは計画する
    [Fact]
    public void UngrowableCrops_AreIgnored()
    {
        var farm = MakeFarm(Row("A", 60, 0.5m, 0.4m), Row("Z", 0, 1, 0.2m), Row("Gone", 10, 1, 1));

        var result = RotationPlanner.Plan(Data, farm, Compost,
            [new("B", 100), new("A", 60), new("Z", 10), new("Gone", 10), new("Nothing", 10)]);

        Assert.True(result.IsSatisfied);
        Assert.Equal(["A"], result.Crops.Select(row => row.CropId));
        Assert.Equal(["A"], Assert.Single(result.Fields).CropIds);
        Assert.Equal(RotationResult.Empty.Fields, RotationPlanner.Plan(Data, farm, Compost, [new("B", 100)]).Fields);
    }

    // 3 つの作物: 足りる組み合わせを見つける．同じ作物は隣り合わない
    [Theory]
    [InlineData(120, 40, 50)]
    [InlineData(600, 40, 50)]
    [InlineData(60, 400, 500)]
    [InlineData(7, 3, 900)]
    [InlineData(1000, 1000, 1000)]
    public void Fertilized_IsSatisfied(int a, int b, int c)
    {
        var result = Plan(Compost, ("A", a), ("B", b), ("C", c));

        Assert.True(result.IsSatisfied);
        Assert.All(result.Crops, row => Assert.True(IsEnough(row)));
        AssertConsistent(Data, Field, Compost, result);
    }

    // 同じ作物が半分以下なら，隣り合わない並びにする
    [Fact]
    public void SameCrops_AreNotAdjacentWhenAvoidable()
    {
        var result = Plan(Compost, ("A", 120), ("B", 40), ("C", 50));

        foreach (var field in result.Fields)
        {
            var most = field.CropIds.GroupBy(id => id).Max(group => group.Count());
            if (most * 2 <= field.CropIds.Length)
            {
                Assert.Equal(0, Adjacent(field.CropIds));
            }
        }
    }

    // 肥料なしでは，混ぜ方で肥沃度が変わる．足りると言うなら，本当に足りている
    [Theory]
    [InlineData(100, 80, 70)]
    [InlineData(500, 20, 30)]
    [InlineData(30, 300, 30)]
    [InlineData(1, 1, 1)]
    [InlineData(800, 600, 700)]
    public void Unfertilized_KeepsItsPromises(int a, int b, int c)
    {
        var result = Plan(null, ("A", a), ("B", b), ("C", c));

        AssertConsistent(Data, Field, null, result);
        Assert.Equal(Rational.Zero, result.FertilizerPerMonth);
    }

    // 1 つの作物だけを肥料なしで植えると，続けて植える分だけ収量が減る．足りるまで面を足す
    [Fact]
    public void Monoculture_WithoutFertilizer_AddsFieldsUntilSatisfied()
    {
        // B は，混ぜて植えた想定なら 100 − 0.8 ÷ 2 × 100 = 60% で 24（必要 10 面）．続けて植えると 40% で 16（15 面）
        var result = Plan(null, ("B", 240));

        Assert.True(result.IsSatisfied);
        Assert.Equal(15, result.Fields.Length);
        Assert.Equal(new RotationCropRow("B", 10, 15, 240, 240), Assert.Single(result.Crops));
        AssertConsistent(Data, Field, null, result);
    }

    // 上限（切り上げ × 2 + 3 面）まで足しても足りなければ，足りないと返す
    [Fact]
    public void BeyondTheFieldLimit_IsUnsatisfied()
    {
        // D は，混ぜて植えた想定なら 40% で 20（必要 10 面）．続けて植えると 10% で 5（40 面要る）
        var result = Plan(null, ("D", 200));

        Assert.False(result.IsSatisfied);
        Assert.Equal(23, result.Fields.Length);
        Assert.Equal(new RotationCropRow("D", 10, 23, 200, 115), Assert.Single(result.Crops));
        AssertConsistent(Data, Field, null, result);
    }

    // 枠の数はデータのもの（無ければ 4）
    [Theory]
    [InlineData(2)]
    [InlineData(null)]
    public void Slots_FollowData(int? slots)
    {
        var data = Data with { CropSlots = slots };

        var result = RotationPlanner.Plan(data, Field, Compost, [new("A", 100), new("B", 100), new("C", 100)]);

        Assert.True(result.IsSatisfied);
        AssertConsistent(data, Field, Compost, result);
    }

    // 作物の種類が，上限の面の枠より多ければ，足りないと返す
    [Fact]
    public void MoreCropsThanSlots_IsUnsatisfied()
    {
        var data = Data with { CropSlots = 1 };
        var farm = MakeFarm([.. Enumerable.Range(0, 6).Select(i => Row($"C{i}", 60, 1, 0.1m))]);
        data = data with { Crops = [.. Enumerable.Range(0, 6).Select(i => MakeCrop($"C{i}", 30))] };

        var result = RotationPlanner.Plan(data, farm, Compost, [.. Enumerable.Range(0, 6).Select(i => new RotationDemand($"C{i}", 1))]);

        // 必要な面は 1 に満たないので，上限は 5 面．6 作物は入らない
        Assert.False(result.IsSatisfied);
        Assert.Equal(5, result.Fields.Length);
    }

    // 桁外れの需要は，面を作らずに，足りないと返す（固まらない）
    [Fact]
    public void AbsurdDemand_ReturnsNoFields()
    {
        var result = RotationPlanner.Plan(Data, Field, Compost, [new("A", long.MaxValue)]);

        Assert.False(result.IsSatisfied);
        Assert.Empty(result.Fields);
        Assert.Equal(Rational.Zero, Assert.Single(result.Crops).Output);
    }

    // 同じ入力なら同じ結果．需要を並べる順にもよらない
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Plan_IsDeterministic(bool fertilized)
    {
        var fertilizer = fertilized ? Compost : null;

        var first = Plan(fertilizer, ("A", 370), ("B", 110), ("C", 230));

        AssertSame(first, Plan(fertilizer, ("A", 370), ("B", 110), ("C", 230)));
        AssertSame(first, Plan(fertilizer, ("C", 230), ("A", 370), ("B", 110)));
    }

    /// <summary>時間を測るテスト．負荷で値が揺れないように，ほかのテストと並列に走らせない．</summary>
    [CollectionDefinition(nameof(Timing), DisableParallelization = true)]
    [Collection(nameof(Timing))]
    public class Timing
    {
        // 需要 30 種類・面 200 でも 1 秒以内
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Plan_IsFastForManyCrops(bool fertilized)
        {
            var crops = Enumerable.Range(0, 30).Select(i => MakeCrop($"C{i:00}", 30 + (i % 5 * 15))).ToList();
            var farm = MakeFarm([.. Enumerable.Range(0, 30).Select(i => Row($"C{i:00}", 40 + i, 1, 0.1m + (i % 7 * 0.1m)))]);
            var data = MakeData(crops);
            var fertilizer = fertilized ? Compost : null;

            // 必要な面数の合計が 200 前後になる需要（作物ごとに 1 面あたりの量の 6.6 面ぶん）
            var demands = crops.Select(crop => new RotationDemand(crop.Id,
                FarmModel.Estimate(data, new FarmPlan(farm, [crop.Id], fertilizer, null, false))!.Crops[0].PerMonth
                * new Rational(66, 10))).ToList();

            var watch = Stopwatch.StartNew();
            var result = RotationPlanner.Plan(data, farm, fertilizer, demands);
            watch.Stop();

            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(1), $"{watch.ElapsedMilliseconds} ms");
            // 余裕の無い需要（30 作物が同じ 6.6 面ぶん）でも，面を足して足りるようにする．足しすぎない
            Assert.True(result.IsSatisfied);
            Assert.InRange(result.Fields.Length, 198, 240);
            Assert.Equal(30, result.Crops.Length);
            AssertConsistent(data, farm, fertilizer, result);
        }
    }
}
