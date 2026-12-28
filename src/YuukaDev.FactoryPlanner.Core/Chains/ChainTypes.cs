using System.Collections.Immutable;
using System.Numerics;
using YuukaDev.FactoryPlanner.Core.Calculation;
using YuukaDev.FactoryPlanner.Core.Datasets;
using YuukaDev.FactoryPlanner.Core.Numerics;

namespace YuukaDev.FactoryPlanner.Core.Chains;

/// <summary>ラインの計算で使う，データの製品の一覧に無い製品．</summary>
public static class ChainProducts
{
    /// <summary>電力の仮の製品の ID（単位は kW）．工程の使う電力は入力，発電は出力になる．</summary>
    public const string Electricity = "@electricity";
}

/// <summary>工程の名前．機械のレシピなら，建物の ID とレシピの ID．</summary>
/// <param name="BuildingId">建物の ID．</param>
/// <param name="RecipeId">レシピの ID．</param>
public sealed record ProcessKey(string BuildingId, string RecipeId);

/// <summary>
/// 台数・面数の切り上げの決まり．ゲームの値には固定小数の端数（3.15 が 3.150391 など）があり，
/// そのままだと「2.0002 台 → 3 台」になる．台数の 0.1% まで（多くても 0.01 台まで）の端数は，切り上げない．
/// </summary>
public static class ChainRounding
{
    private static readonly Rational Relative = new(1, 1000);
    private static readonly Rational Absolute = new(1, 100);

    /// <summary>
    /// 足りたとみなす不足の上限: 需要の 0.1% まで（多くても，1 台・1 面あたりの量 <paramref name="perUnit"/> の 0.01 まで）．
    /// </summary>
    public static Rational Tolerance(Rational demand, Rational perUnit) => Rational.Min(demand * Relative, perUnit * Absolute);

    /// <summary>建てる数．端数が台数の 0.1% 以内（多くても 0.01 台）なら切り上げない．正の台数は，少なくとも 1．</summary>
    public static BigInteger Built(Rational machines)
    {
        if (machines.Sign <= 0)
        {
            return BigInteger.Zero;
        }

        var slack = machines * Relative;
        return BigInteger.Max(BigInteger.One, (machines - (slack < Absolute ? slack : Absolute)).Ceiling());
    }
}

/// <summary>工程の入力か出力の 1 つ．</summary>
/// <param name="ProductId">製品の ID．</param>
/// <param name="PerMachine">1 台あたり月あたりの量．</param>
public sealed record ChainRate(string ProductId, Rational PerMachine);

/// <summary>工程の 1 つ: 1 台あたり月あたりの入力と出力を持つもの．</summary>
/// <param name="Key">工程の名前．</param>
/// <param name="Inputs">入力．同じ製品は 1 つ．</param>
/// <param name="Outputs">出力．同じ製品は 1 つ．</param>
/// <param name="Workers">1 台の労働者．不明なら null．</param>
/// <param name="BuildCost">1 台の建設コスト．不明なら null．</param>
/// <param name="IsUnlocked">解放済みかどうか．不明なら null．</param>
/// <param name="IsMachineRecipe">建物とレシピの工程（機械の箱にできる）なら真．</param>
public sealed record ChainProcess(ProcessKey Key, ImmutableArray<ChainRate> Inputs, ImmutableArray<ChainRate> Outputs,
    int? Workers, ImmutableArray<BuildCostItem>? BuildCost, bool? IsUnlocked, bool IsMachineRecipe)
{
    // 入力と出力に出てくる製品（入力の順，続けて出力の順．両方にあるものは 1 回）
    internal IEnumerable<string> ProductIds => Inputs.Concat(Outputs).Select(rate => rate.ProductId).Distinct();

    // 1 台あたりの差し引き（出力 − 入力）．正なら作る側，負なら使う側
    public Rational NetOf(string productId) => Total(Outputs, productId) - Total(Inputs, productId);

    private static Rational Total(ImmutableArray<ChainRate> rates, string productId) =>
        rates.Where(rate => rate.ProductId == productId).Aggregate(Rational.Zero, (total, rate) => total + rate.PerMachine);
}

/// <summary>目標の 1 つ．</summary>
/// <param name="ProductId">製品の ID．</param>
/// <param name="PerMonth">月あたりの量．</param>
public sealed record ChainTarget(string ProductId, Rational PerMonth);

/// <summary>ラインの入力．値で比べられる（中身が同じなら等しい）．</summary>
/// <param name="Targets">目標の一覧（並びも中身のうち）．</param>
/// <param name="Choices">製品の ID → その製品を作る／処理する工程．</param>
public sealed record ChainInput(ImmutableList<ChainTarget> Targets, ImmutableSortedDictionary<string, ProcessKey> Choices)
{
    /// <summary>目標も選択も無い入力．</summary>
    public static ChainInput Empty { get; } =
        new([], ImmutableSortedDictionary.Create<string, ProcessKey>(StringComparer.Ordinal));

    /// <summary>目標も選択も無いかどうか．</summary>
    public bool IsEmpty => Targets.IsEmpty && Choices.IsEmpty;

    /// <summary>目標（並びのとおり）と選択（並びによらない）が同じなら等しい．</summary>
    public bool Equals(ChainInput? other) =>
        other is not null && Targets.SequenceEqual(other.Targets) && Sorted(Choices).SequenceEqual(Sorted(other.Choices));

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var target in Targets)
        {
            hash.Add(target);
        }

        foreach (var choice in Sorted(Choices))
        {
            hash.Add(choice);
        }

        return hash.ToHashCode();
    }

    // 辞書の比べ方は作り方で変わるので，文字コード順に並べ直して比べる
    private static IEnumerable<(string, ProcessKey)> Sorted(ImmutableSortedDictionary<string, ProcessKey> choices) =>
        choices.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => (pair.Key, pair.Value));
}

/// <summary>製品と月あたりの量．</summary>
/// <param name="ProductId">製品の ID．</param>
/// <param name="PerMonth">月あたりの量．</param>
public sealed record ChainFlow(string ProductId, Rational PerMonth);

/// <summary>工程の行の 1 つ．</summary>
/// <param name="Process">工程．</param>
/// <param name="Machines">台数（小数）．</param>
/// <param name="Built">建てる数（台数の切り上げ）．</param>
/// <param name="Depth">目標の工程を 0 として，たどった段数（複数の道があれば深い方）．</param>
/// <param name="AssignedProductIds">この工程に割り当てた製品（たどった順）．</param>
/// <param name="Inputs">台数を掛けた，月あたりの入力．</param>
/// <param name="Outputs">台数を掛けた，月あたりの出力．</param>
public sealed record ChainStep(ChainProcess Process, Rational Machines, long Built, int Depth,
    ImmutableArray<string> AssignedProductIds, ImmutableArray<ChainFlow> Inputs, ImmutableArray<ChainFlow> Outputs);

/// <summary>気づきの種類．作る候補の無い目標，使えない選択，計算できない組み合わせ．</summary>
public enum ChainIssueKind { NoProducer, UnknownChoice, Unsolvable }

/// <summary>気づきの 1 件．</summary>
/// <param name="Kind">種類．</param>
/// <param name="ProductId">関係する製品の ID．全体の気づきなら null．</param>
/// <param name="Process">使えなかった選択の工程．<see cref="ChainIssueKind.UnknownChoice"/> のときだけ．</param>
public sealed record ChainIssue(ChainIssueKind Kind, string? ProductId, ProcessKey? Process);

/// <summary>ラインの合計．</summary>
/// <param name="Built">建てる数の合計．</param>
/// <param name="Workers">労働者の合計（建てる数で数える）．</param>
/// <param name="ElectricityConsumedKw">使う電力の合計（kW．小数の台数で数える）．</param>
/// <param name="ElectricityGeneratedKw">発電の合計（kW．小数の台数で数える）．</param>
/// <param name="BuildCost">建設コストの合計（建てる数で数える）．</param>
public sealed record ChainTotals(long Built, long Workers, Rational ElectricityConsumedKw, Rational ElectricityGeneratedKw,
    BuildCostTotal BuildCost);

/// <summary>ラインの計算の結果．</summary>
/// <param name="Steps">工程の行（深さ → たどった順）．</param>
/// <param name="External">外から要る物（量の大きい順）．</param>
/// <param name="Surplus">余る物（量の大きい順）．</param>
/// <param name="Totals">合計．</param>
/// <param name="Issues">気づき．</param>
public sealed record ChainResult(ImmutableArray<ChainStep> Steps, ImmutableArray<ChainFlow> External,
    ImmutableArray<ChainFlow> Surplus, ChainTotals Totals, ImmutableArray<ChainIssue> Issues)
{
    /// <summary>何も無い結果．</summary>
    public static ChainResult Empty { get; } =
        new([], [], [], new ChainTotals(0, 0, Rational.Zero, Rational.Zero, BuildCostTotal.Empty), []);

    /// <summary>計算できたかどうか（<see cref="ChainIssueKind.Unsolvable"/> の気づきが無い）．</summary>
    public bool IsSolved => !Issues.Any(issue => issue.Kind == ChainIssueKind.Unsolvable);
}
