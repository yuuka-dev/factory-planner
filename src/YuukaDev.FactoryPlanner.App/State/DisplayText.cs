using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using YuukaDev.FactoryPlanner.Core.Calculation;
using YuukaDev.FactoryPlanner.Core.Datasets;
using YuukaDev.FactoryPlanner.Core.Numerics;

namespace YuukaDev.FactoryPlanner.App.State;

/// <summary>画面に出す量とレシピの文字を作る（状態を持たない）．</summary>
internal static class DisplayText
{
    /// <summary>決まっていない量の出し方．</summary>
    public const string Unknown = "?";

    /// <summary>0 より大きいのに，小数第 1 位までで 0 になる量の出し方．</summary>
    public const string Tiny = "<0.1";

    /// <summary><see cref="QuantityFormat.Format"/> と同じ．ただし，0 より大きいのに "0.0" になる量は <see cref="Tiny"/>．</summary>
    public static string Amount(Rational value)
    {
        var text = QuantityFormat.Format(value);
        return value.Sign > 0 && text == "0.0" ? Tiny : text;
    }

    /// <summary>
    /// 台数（0 以上）の文字．小数は 2 桁まで（四捨五入．末尾の 0 は付けない）．0 より大きいのに 0 になる台数は "&lt;0.01"．
    /// </summary>
    public static string Machines(Rational value)
    {
        var hundredths = BigInteger.DivRem(value.Numerator * 100, value.Denominator, out var remainder);
        if (remainder * 2 >= value.Denominator)
        {
            hundredths++;
        }

        if (value.Sign > 0 && hundredths.IsZero)
        {
            return "<0.01";
        }

        var integer = BigInteger.DivRem(hundredths, 100, out var fraction);
        return fraction.IsZero
            ? integer.ToString(CultureInfo.InvariantCulture)
            : string.Create(CultureInfo.InvariantCulture, $"{integer}.{fraction:00}").TrimEnd('0');
    }

    /// <summary>Unity の値と増加率の文字．小数は 2 桁まで（書き方は <see cref="Machines"/> と同じ）．</summary>
    public static string Unity(Rational value) => Machines(value);

    /// <summary>決まっていない量（null）は <see cref="Unknown"/>．</summary>
    public static string Amount(Rational? value) => value is { } known ? Amount(known) : Unknown;

    /// <summary>建物かレシピが，はっきり「未解放」のとき．分からない（null）は未解放にしない．</summary>
    public static bool IsLocked(Building building, Recipe recipe) =>
        building.IsUnlocked == false || recipe.IsUnlocked == false;

    /// <summary>
    /// 箱の上の段の要約: 入力の先頭 2 つと，出力の先頭 1 つの名前．発電するレシピは出力に電力を足し，
    /// 捨てるレシピは全体に「（捨てる）」を付ける．
    /// </summary>
    public static string RecipeSummary(Recipe recipe, PlannerState state)
    {
        var inputs = Names(recipe, PortDirection.Input, state).Take(2);
        var outputs = Names(recipe, PortDirection.Output, state).Take(1);
        if (Generates(recipe))
        {
            outputs = outputs.Append(state.Loc["node.power"]);
        }

        var text = Arrange(inputs, outputs);
        return recipe.IsDisposal ? state.Loc.Format("node.disposal", text) : text;
    }

    /// <summary>全部の入出力と，1 台・月あたりの量．</summary>
    public static string RecipeDetail(Recipe recipe, PlannerState state) => Arrange(
        RecipeItems(recipe, PortDirection.Input, state).Select(item => $"{item.Name} {item.AmountText}"),
        RecipeItems(recipe, PortDirection.Output, state).Select(item => $"{item.Name} {item.AmountText}"));

    /// <summary>
    /// <see cref="RecipeDetail"/> と同じ中身の片側を，絵つきで並べるための形で返す（量は 1 台・月あたり）．
    /// 発電するレシピの出力には，最後に電力（絵なし）が入る．
    /// </summary>
    public static ImmutableArray<RecipeItemView> RecipeItems(Recipe recipe, PortDirection direction, PlannerState state)
    {
        ImmutableArray<RecipeItemView> items =
        [
            .. PortLookup.RecipePorts(recipe, direction, 1).Select(port => new RecipeItemView(
                state.ProductName(port.ProductId), state.ProductIconPath(port.ProductId), Amount(port.Quantity))),
        ];

        if (direction == PortDirection.Output && Generates(recipe))
        {
            var power = state.Loc.Format("right.kw", Amount(recipe.GeneratedKw));
            items = items.Add(new RecipeItemView(state.Loc["node.power"], IconPath: null, power));
        }

        return items;
    }

    /// <summary>
    /// 建設の資材を，画面に出す形にする．並びは，個数の多い順 → いまの言語の名前の順（名前も同じなら ID の順）．
    /// データに無い製品は，名前の代わりに ID を出す．
    /// </summary>
    public static ImmutableArray<BuildCostView> BuildCostItems(IEnumerable<(string ProductId, long Quantity)> items,
        PlannerState state)
    {
        var names = StringComparer.Create(CultureInfo.GetCultureInfo(state.Loc.DataLanguage), ignoreCase: true);
        return
        [
            .. items.Select(item => (item.ProductId, item.Quantity, Name: state.ProductName(item.ProductId)))
                .OrderByDescending(item => item.Quantity)
                .ThenBy(item => item.Name, names)
                .ThenBy(item => item.ProductId, StringComparer.Ordinal)
                .Select(item => new BuildCostView(item.ProductId, item.Name, state.ProductIconPath(item.ProductId),
                    item.Quantity.ToString("#,0", CultureInfo.InvariantCulture))),
        ];
    }

    private static bool Generates(Recipe recipe) => recipe.GeneratedKw is { Sign: > 0 };

    // 片側の製品の名前（同じ製品は 1 つ．並びはレシピの順）．
    private static IEnumerable<string> Names(Recipe recipe, PortDirection direction, PlannerState state) =>
        PortLookup.RecipePorts(recipe, direction, 1).Select(port => state.ProductName(port.ProductId));

    // 「a + b → c」の形にする．片側が無いときは，矢印の外に空白を残さない．
    private static string Arrange(IEnumerable<string> inputs, IEnumerable<string> outputs) =>
        $"{string.Join(" + ", inputs)} → {string.Join(" + ", outputs)}".Trim();
}

/// <summary>レシピの入出力の 1 つ．</summary>
/// <param name="Name">名前．</param>
/// <param name="IconPath">絵のファイルの場所．無ければ null．</param>
/// <param name="AmountText">1 台・月あたりの量の文字．</param>
internal sealed record RecipeItemView(string Name, string? IconPath, string AmountText);

/// <summary>建設の資材の 1 つ．</summary>
/// <param name="ProductId">製品の ID．</param>
/// <param name="Name">製品の名前．</param>
/// <param name="IconPath">絵のファイルの場所．無ければ null．</param>
/// <param name="QuantityText">個数の文字（3 桁ごとに区切る）．</param>
internal sealed record BuildCostView(string ProductId, string Name, string? IconPath, string QuantityText);
