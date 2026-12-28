using YuukaDev.FactoryPlanner.Core.Settlements;

namespace YuukaDev.FactoryPlanner.Core.Tests;

public class SettlementUnityTests
{
    private static Rational R(decimal value) => Rational.FromDecimal(value);

    private static PopNeed Need(string id, decimal unity, PopNeedKind kind = PopNeedKind.Other, decimal multiplier = 1) =>
        new(id, LocalizedNames.Empty, kind, R(unity), ConsumptionMultiplier: 3, R(multiplier));

    private static SettlementModule Module(string id, string need) =>
        new(id, LocalizedNames.Empty, ModId: null, Icon: null, IsUnlocked: true, need, Input: null, Output: null, Rational.Zero);

    // 住宅．Unity の増加は (百分率, 条件の需要の ID…) で書く
    private static Housing House(string id, params (int Percent, string[] Needs)[] increases) =>
        new(id, LocalizedNames.Empty, ModId: null, Icon: null, IsUnlocked: true, Capacity: 100, NeedsIncreases: [],
            [.. increases.Select(increase => new UnityIncrease([.. increase.Needs], increase.Percent))]);

    // 架空の集落
    private static readonly SettlementData Data = new(
        Needs:
        [
            Need("Water", 2), Need("Food", 0, PopNeedKind.Food, multiplier: 2), Need("Health", 4, PopNeedKind.Healthcare),
            Need("Goods", 1, multiplier: 1.5m), Need("Quiet", 0), Need("Snack", 1, PopNeedKind.Food),
        ],
        FoodCategories: [],
        Foods:
        [
            new Food("Bean", "Protein", 1, R(0.5m)),
            new Food("Grain", "Staple", 1, R(0.25m)),
            new Food("Plain", "Staple", 1, 0),
        ],
        Modules:
        [
            Module("WaterPost", "Water"), Module("Shop", "Goods"), Module("Park", "Quiet"), Module("Kiosk", "Snack"),
            Module("Booth", "Health"), Module("Lost", "Nowhere"),
        ],
        Hospitals:
        [
            new Hospital("Clinic", LocalizedNames.Empty, ModId: null, Icon: null, IsUnlocked: true, "Health", ["Salve"], 1),
        ],
        Housing:
        [
            House("Hut"),
            House("Villa", (10, ["Water"]), (25, ["Water", "Food"]), (60, ["Water", "Health", "Goods"]), (90, ["Gone"])),
        ],
        LandfillProductId: null,
        LandfillPerPopPerMonth: null);

    private static SettlementInput Input(string? housing = null, string[]? foods = null,
        (string Need, string Module)[]? modules = null, string? hospital = null, string? medical = null, long population = 0) =>
        new(population, housing,
            ImmutableSortedSet.Create(StringComparer.Ordinal, foods ?? []),
            (modules ?? []).ToImmutableSortedDictionary(pair => pair.Need, pair => pair.Module, StringComparer.Ordinal),
            hospital, medical);

    private static UnityBreakdown Calculate(SettlementInput input) => SettlementUnity.Calculate(Data, input);

    private static UnityRow NeedRow(string need, decimal unity) => new(UnityRowKind.Need, need, R(unity));

    private static UnityRow Variety(decimal unity) => new(UnityRowKind.FoodVariety, null, R(unity));

    // 満たしている需要の行（ID の順．倍率を掛ける）と，食料の種類の行と，合計．人口は見ない
    [Fact]
    public void Rows_ForSatisfiedNeeds_ThenFoodVariety()
    {
        var result = Calculate(Input(foods: ["Grain", "Bean"], modules: [("Water", "WaterPost"), ("Goods", "Shop")],
            hospital: "Clinic", medical: "Salve"));

        Assert.Equal(Rational.Zero, result.HousingBonusPercent);
        // Food は Unity が 0 なので，行は出ない
        Assert.Equal([NeedRow("Goods", 1.5m), NeedRow("Health", 4), NeedRow("Water", 2), Variety(1.5m)], result.Rows);
        Assert.Equal(R(9), result.Total);
        Assert.Equal(result.Rows, Calculate(Input(foods: ["Grain", "Bean"], modules: [("Water", "WaterPost"), ("Goods", "Shop")],
            hospital: "Clinic", medical: "Salve", population: 500)).Rows);
    }

    // 住宅の増加率は，条件が全部そろった行の最大．需要の行に掛け，食料の種類には掛けない
    [Theory]
    [InlineData(false, false, 10)]
    [InlineData(true, false, 25)]
    [InlineData(true, true, 60)]
    public void HousingBonus_IsTheLargestMatching(bool food, bool health, int percent)
    {
        var result = Calculate(Input("Villa",
            foods: food ? ["Bean"] : [],
            modules: [("Water", "WaterPost"), ("Goods", "Shop")],
            hospital: health ? "Clinic" : null, medical: health ? "Salve" : null));

        Assert.Equal((Rational)percent, result.HousingBonusPercent);
        Assert.Equal(2 * (100 + percent) / (Rational)100, result.Rows.Single(row => row.NeedId == "Water").Unity);
        if (food)
        {
            Assert.Equal(Variety(1), result.Rows[^1]);
        }
    }

    // 当てはまる行が無い住宅，住宅なし，データに無い住宅は 0
    [Theory]
    [InlineData("Villa")]
    [InlineData("Hut")]
    [InlineData("Gone_House")]
    [InlineData(null)]
    public void HousingBonus_IsZero_WhenNothingMatches(string? housing)
    {
        var result = Calculate(Input(housing, modules: [("Goods", "Shop")]));

        Assert.Equal(Rational.Zero, result.HousingBonusPercent);
        Assert.Equal([NeedRow("Goods", 1.5m)], result.Rows);
    }

    // 満たしていないもの: データに無い施設・食料・病院・医療品，別の需要の施設，需要がデータに無い施設
    [Fact]
    public void UnknownOrMismatched_IsNotSatisfied()
    {
        var result = Calculate(Input("Villa", foods: ["Gone_Food"],
            modules: [("Water", "Gone_Module"), ("Goods", "WaterPost"), ("Nowhere", "Lost"), ("Gone_Need", "Shop")],
            hospital: "Gone_Hospital", medical: "Salve"));

        Assert.Empty(result.Rows);
        Assert.Equal(Rational.Zero, result.Total);
        Assert.Equal(Rational.Zero, result.HousingBonusPercent);
    }

    // 医療は病院と，その病院で使える医療品の両方．施設を選んでも満たされない
    [Theory]
    [InlineData("Clinic", null)]
    [InlineData("Clinic", "Grain")]
    [InlineData(null, "Salve")]
    public void Healthcare_NeedsHospitalAndItsSupply(string? hospital, string? medical)
    {
        var result = Calculate(Input(modules: [("Health", "Booth")], hospital: hospital, medical: medical));

        Assert.Empty(result.Rows);
    }

    // 食料の需要は，施設ではなく食料で満たす．2 つ目の食料の区分の需要は，ほかの需要と同じく施設で満たす
    [Fact]
    public void FoodNeed_IsSatisfiedByFoods_OtherFoodNeedsByModules()
    {
        var data = Data with
        {
            Needs = [Need("Food", 3, PopNeedKind.Food), Need("Snack", 1, PopNeedKind.Food), Need("Quiet", 0)],
            Modules = [Module("Canteen", "Food"), Module("Kiosk", "Snack"), Module("Park", "Quiet")],
        };
        var modules = new[] { ("Food", "Canteen"), ("Snack", "Kiosk"), ("Quiet", "Park") };

        Assert.Equal([NeedRow("Snack", 1)], SettlementUnity.Calculate(data, Input(modules: modules)).Rows);
        // Quiet は Unity が 0 なので，行は出ない．Plain も 0 なので，食料の種類の行は無い
        Assert.Equal([NeedRow("Food", 3), NeedRow("Snack", 1)],
            SettlementUnity.Calculate(data, Input(foods: ["Plain"], modules: modules)).Rows);
    }

    // 食料の需要が無いデータでは，食料の種類の倍率は 1
    [Fact]
    public void FoodVariety_WithoutFoodNeed()
    {
        var data = Data with { Needs = [] };

        var result = SettlementUnity.Calculate(data, Input(foods: ["Bean", "Grain"]));

        Assert.Equal([Variety(0.75m)], result.Rows);
        Assert.Equal(R(0.75m), result.Total);
    }

    // 空の入力は，空の結果
    [Fact]
    public void EmptyInput()
    {
        var data = Data with { Housing = [House("Hut", (10, []))] };

        Assert.Same(UnityBreakdown.Empty, SettlementUnity.Calculate(data, SettlementInput.Empty));
        Assert.Empty(UnityBreakdown.Empty.Rows);
        Assert.Equal(Rational.Zero, UnityBreakdown.Empty.Total);
    }
}
