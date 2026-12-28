using YuukaDev.FactoryPlanner.Core.Settlements;

namespace YuukaDev.FactoryPlanner.Core.Tests;

public class SettlementCalculatorTests
{
    private static Rational R(decimal value) => Rational.FromDecimal(value);

    private static PopNeed Need(string id, PopNeedKind kind = PopNeedKind.Other, decimal multiplier = 1) =>
        new(id, LocalizedNames.Empty, kind, Unity: 1, R(multiplier), UnityMultiplier: 1);

    private static SettlementModule Module(string id, string need, SettlementFlow? input = null, SettlementFlow? output = null,
        decimal kw = 0) =>
        new(id, LocalizedNames.Empty, ModId: null, Icon: null, IsUnlocked: true, need, input, output, R(kw));

    // 住宅．増加率は ("需要の ID", 百分率) の組で書く
    private static Housing House(string id, params (string Need, int Percent)[] increases) =>
        new(id, LocalizedNames.Empty, ModId: null, Icon: null, IsUnlocked: true, Capacity: 100,
            [.. increases.Select(increase => new NeedIncrease(increase.Need, increase.Percent))], UnityIncreases: []);

    // 架空の集落．食料は 3 つ（主食の区分に 2 つ，たんぱく質の区分に 1 つ）
    private static readonly SettlementData Data = new(
        Needs:
        [
            Need("Food", PopNeedKind.Food), Need("Goods"), Need("Health", PopNeedKind.Healthcare, multiplier: 2),
            Need("Power"), Need("Water", multiplier: 1.25m),
        ],
        FoodCategories: [],
        Foods:
        [
            new Food("Bean", "Protein", R(2.5m), 0),
            new Food("Grain", "Staple", 4, 0),
            new Food("Root", "Staple", 6, 0),
        ],
        Modules:
        [
            Module("PowerPost", "Power", kw: 0.3m),
            Module("Shop", "Goods", input: new SettlementFlow("Goods", R(0.012m))),
            Module("WaterPost", "Water", new SettlementFlow("Water", R(0.05m)), new SettlementFlow("Sewage", R(0.04m))),
        ],
        Hospitals:
        [
            new Hospital("Clinic", LocalizedNames.Empty, ModId: null, Icon: null, IsUnlocked: true, "Health", ["Salve", "Tonic"], R(0.6m)),
        ],
        Housing: [House("Hut"), House("Villa", ("Food", 50), ("Health", 5), ("Power", 20), ("Water", 10))],
        LandfillProductId: "Trash",
        LandfillPerPopPerMonth: R(0.02m));

    private static SettlementInput Input(long population, string? housing = null, string[]? foods = null,
        (string Need, string Module)[]? modules = null, string? hospital = null, string? medical = null) =>
        new(population, housing,
            ImmutableSortedSet.Create(StringComparer.Ordinal, foods ?? []),
            (modules ?? []).ToImmutableSortedDictionary(pair => pair.Need, pair => pair.Module, StringComparer.Ordinal),
            hospital, medical);

    private static SettlementResult Calculate(SettlementInput input) => SettlementCalculator.Calculate(Data, input);

    private static void AssertEmpty(SettlementResult result)
    {
        Assert.Empty(result.Consumption);
        Assert.Empty(result.Production);
        Assert.Equal(Rational.Zero, result.ElectricityKw);
        Assert.Empty(result.UnknownIds);
    }

    // 食料は，区分の数で人口を等分し，区分の中では食料の数で等分する
    [Fact]
    public void Food_IsSplitByCategoryThenByFood()
    {
        var result = Calculate(Input(1000, foods: ["Root", "Bean", "Grain"]));

        Assert.Equal(
            [new SettlementConsumption("Bean", "Food", R(12.5m)), new SettlementConsumption("Grain", "Food", 10),
                new SettlementConsumption("Root", "Food", 15)],
            result.Consumption);
        Assert.Empty(result.UnknownIds);
    }

    // 食料を選んでいない区分は，区分の数に入れない
    [Fact]
    public void Food_CategoriesWithoutSelectionAreNotCounted()
    {
        var result = Calculate(Input(1000, foods: ["Grain", "Root"]));

        Assert.Equal(
            [new SettlementConsumption("Grain", "Food", 20), new SettlementConsumption("Root", "Food", 30)],
            result.Consumption);
    }

    // データに無い食料は，区分の数にも，区分の中の数にも入れない
    [Fact]
    public void Food_UnknownFoodsDoNotTakeAShare()
    {
        var result = Calculate(Input(1000, foods: ["Grain", "Nothing"]));

        Assert.Equal([new SettlementConsumption("Grain", "Food", 40)], result.Consumption);
        Assert.Equal(["Nothing"], result.UnknownIds);
    }

    // 食料の需要がデータに無ければ，係数は 1 で，需要の ID は空
    [Fact]
    public void Food_WithoutFoodNeed_UsesFactorOne()
    {
        var data = Data with { Needs = [Need("Water")] };

        var result = SettlementCalculator.Calculate(data, Input(1000, housing: "Villa", foods: ["Grain"]));

        Assert.Equal([new SettlementConsumption("Grain", "", 40)], result.Consumption);
    }

    // 施設は，入れる量・出す量・電力に，需要の倍率が掛かる
    [Fact]
    public void Modules_ApplyConsumptionMultiplier()
    {
        var result = Calculate(Input(1000, modules: [("Water", "WaterPost"), ("Power", "PowerPost")]));

        Assert.Equal([new SettlementConsumption("Water", "Water", R(62.5m))], result.Consumption);
        Assert.Equal(
            [new SettlementProduction("Sewage", "Water", 50), new SettlementProduction("Trash", null, 20)],
            result.Production);
        Assert.Equal((Rational)300, result.ElectricityKw);
    }

    // 住宅の増加率は，施設・病院・食料のどれにも掛かる
    [Fact]
    public void Housing_IncreasesEveryNeed()
    {
        var result = Calculate(Input(1000, "Villa", ["Grain"], [("Water", "WaterPost"), ("Power", "PowerPost")],
            "Clinic", "Tonic"));

        Assert.Equal(
            [new SettlementConsumption("Grain", "Food", 60), new SettlementConsumption("Tonic", "Health", R(12.6m)),
                new SettlementConsumption("Water", "Water", R(68.75m))],
            result.Consumption);
        Assert.Equal(new SettlementProduction("Sewage", "Water", 55), result.Production[0]);
        Assert.Equal((Rational)360, result.ElectricityKw);
    }

    // 増加率の無い住宅は，何も変えない
    [Fact]
    public void Housing_WithoutIncreases_ChangesNothing()
    {
        var result = Calculate(Input(1000, "Hut", modules: [("Goods", "Shop")]));

        Assert.Equal([new SettlementConsumption("Goods", "Goods", 12)], result.Consumption);
        Assert.Empty(result.UnknownIds);
    }

    // 病院は，100 人あたりの量に，医療の需要の倍率を掛ける
    [Fact]
    public void Hospital_ConsumesSelectedMedicalProduct()
    {
        var result = Calculate(Input(1000, hospital: "Clinic", medical: "Salve"));

        Assert.Equal([new SettlementConsumption("Salve", "Health", 12)], result.Consumption);
        Assert.Empty(result.UnknownIds);
    }

    // 病院を選んでも医療品が無ければ，何もしない．病院を選ばなければ，医療品は数えない
    [Theory]
    [InlineData("Clinic", null)]
    [InlineData(null, "Salve")]
    public void Hospital_NeedsBothHospitalAndProduct(string? hospital, string? medical)
    {
        var result = Calculate(Input(1000, hospital: hospital, medical: medical));

        Assert.Empty(result.Consumption);
        Assert.Empty(result.UnknownIds);
    }

    // ごみは人口に比例し，需要は無い．量か製品のどちらかが分からなければ出さない
    [Fact]
    public void Landfill_NeedsProductAndAmount()
    {
        var input = Input(1000);

        Assert.Equal([new SettlementProduction("Trash", null, 20)], SettlementCalculator.Calculate(Data, input).Production);
        Assert.Empty(SettlementCalculator.Calculate(Data with { LandfillProductId = null }, input).Production);
        Assert.Empty(SettlementCalculator.Calculate(Data with { LandfillPerPopPerMonth = null }, input).Production);
    }

    // 人口が 0 以下なら，何を選んでいても結果は空（データに無い ID も数えない）
    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(long.MinValue)]
    public void NoPopulation_ResultIsEmpty(long population)
    {
        var result = Calculate(Input(population, "Nothing", ["Grain", "Nothing"], [("Water", "WaterPost")], "Clinic", "Salve"));

        AssertEmpty(result);
        AssertEmpty(SettlementResult.Empty);
    }

    // 何も選ばなければ，消費も電力も無い．ごみだけは人口で決まる
    [Fact]
    public void NothingSelected_OnlyLandfill()
    {
        var result = Calculate(Input(500));

        Assert.Empty(result.Consumption);
        Assert.Equal(Rational.Zero, result.ElectricityKw);
        Assert.Empty(result.UnknownIds);
        Assert.Equal([new SettlementProduction("Trash", null, 10)], result.Production);
    }

    // 人口がとても大きくても，桁あふれしない
    [Theory]
    [InlineData(1_000_000_000L)]
    [InlineData(long.MaxValue)]
    public void HugePopulation_DoesNotOverflow(long population)
    {
        var result = Calculate(Input(population, "Villa", ["Grain"], [("Water", "WaterPost"), ("Power", "PowerPost")],
            "Clinic", "Tonic"));

        var people = (Rational)population;
        Assert.Equal(
            [new SettlementConsumption("Grain", "Food", people * R(0.06m)),
                new SettlementConsumption("Tonic", "Health", people * R(0.0126m)),
                new SettlementConsumption("Water", "Water", people * R(0.06875m))],
            result.Consumption);
        Assert.Equal(people * R(0.36m), result.ElectricityKw);
        Assert.Equal(new SettlementProduction("Trash", null, people * R(0.02m)), result.Production[^1]);
    }

    // データに無い ID は数えずに，文字コード順で，重ねずに返す
    [Fact]
    public void UnknownIds_AreCollectedSortedAndDistinct()
    {
        var result = Calculate(Input(1000, "zHouse", ["Xfood", "aFood"],
            [("Goods", "Gone"), ("NoNeed", "Shop"), ("Power", "Gone")], "Gone", "Salve"));

        Assert.Empty(result.Consumption);
        Assert.Equal(Rational.Zero, result.ElectricityKw);
        // "Shop" は，需要 NoNeed のものではないので数えない
        Assert.Equal(["Gone", "NoNeed", "Shop", "Xfood", "aFood", "zHouse"], result.UnknownIds);
    }

    // 施設の需要がキーと違えば，数えずに，施設の ID を返す
    [Fact]
    public void Modules_WithMismatchedNeed_AreNotCounted()
    {
        var result = Calculate(Input(1000, modules: [("Water", "PowerPost")]));

        Assert.Empty(result.Consumption);
        Assert.Equal(Rational.Zero, result.ElectricityKw);
        Assert.Equal(["PowerPost"], result.UnknownIds);
    }

    // 病院の一覧に無い医療品は数えずに，その ID を返す
    [Fact]
    public void Hospital_ProductNotSupplied_IsUnknown()
    {
        var result = Calculate(Input(1000, hospital: "Clinic", medical: "Grain"));

        Assert.Empty(result.Consumption);
        Assert.Equal(["Grain"], result.UnknownIds);
    }

    // 消費は「製品 × 需要」ごとに 1 行で，需要の ID，製品の ID の順．同じ需要の同じ製品は足す
    [Fact]
    public void Consumption_IsOneRowPerNeedAndProduct()
    {
        var data = Data with
        {
            Modules =
            [
                Module("Shop", "Goods", input: new SettlementFlow("Water", 1)),
                Module("WaterPost", "Water", new SettlementFlow("Water", 2), new SettlementFlow("Water", 3)),
                Module("Tap", "Health", input: new SettlementFlow("Salve", 1)),
            ],
        };

        var result = SettlementCalculator.Calculate(data, Input(100,
            modules: [("Water", "WaterPost"), ("Goods", "Shop"), ("Health", "Tap")], hospital: "Clinic", medical: "Salve"));

        Assert.Equal(
            [new SettlementConsumption("Water", "Goods", 100),
                new SettlementConsumption("Salve", "Health", R(201.2m)),
                new SettlementConsumption("Water", "Water", 250)],
            result.Consumption);
        Assert.Equal(
            [new SettlementProduction("Water", "Water", 375), new SettlementProduction("Trash", null, 2)],
            result.Production);
    }

    // 集落の入力は，中身が同じなら等しい（並べた順や，集まりの比べ方が違っても）
    [Fact]
    public void Input_EqualityIsByContent()
    {
        var a = Input(10, "Hut", ["b", "A"], [("Water", "WaterPost")], "Clinic", "Salve");
        var b = new SettlementInput(10, "Hut", ImmutableSortedSet.Create("A", "b"),
            ImmutableSortedDictionary<string, string>.Empty.Add("Water", "WaterPost"), "Clinic", "Salve");

        Assert.Equal(a, b);
        Assert.True(a == b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        // 並びは文字コード順にそろう
        Assert.Equal(["A", "b"], b.FoodProductIds);
        Assert.NotEqual(a, a with { Population = 11 });
        Assert.NotEqual(a, a with { HousingId = null });
        Assert.NotEqual(a, a with { FoodProductIds = a.FoodProductIds.Add("c") });
        Assert.NotEqual(a, a with { ModuleByNeed = a.ModuleByNeed.SetItem("Water", "Other") });
        Assert.NotEqual(a, a with { HospitalId = null });
        Assert.NotEqual(a, a with { MedicalProductId = "Tonic" });
    }

    // 空は，人口 0 で何も選んでいないもの．負の人口は 0 にする
    [Fact]
    public void Input_EmptyAndNegativePopulation()
    {
        Assert.True(SettlementInput.Empty.IsEmpty);
        Assert.Equal(SettlementInput.Empty, Input(0));
        Assert.Equal(SettlementInput.Empty, Input(-3));
        Assert.Equal(0, (SettlementInput.Empty with { Population = -1 }).Population);
        Assert.False(Input(1).IsEmpty);
        Assert.False(Input(0, housing: "Hut").IsEmpty);
        Assert.False(Input(0, foods: ["Grain"]).IsEmpty);
        Assert.False(Input(0, modules: [("Water", "WaterPost")]).IsEmpty);
        Assert.False(Input(0, hospital: "Clinic").IsEmpty);
        Assert.False(Input(0, medical: "Salve").IsEmpty);
    }
}
