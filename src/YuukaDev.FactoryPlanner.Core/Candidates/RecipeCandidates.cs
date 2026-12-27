using System.Collections.Immutable;
using YuukaDev.FactoryPlanner.Core.Calculation;
using YuukaDev.FactoryPlanner.Core.Datasets;
using YuukaDev.FactoryPlanner.Core.Numerics;

namespace YuukaDev.FactoryPlanner.Core.Candidates;

/// <summary>レシピの候補の 1 つ．</summary>
/// <param name="Building">レシピを持つ建物．</param>
/// <param name="Recipe">レシピ．</param>
/// <param name="PerMachine">対象の製品の，1 台・月あたりの量．</param>
public sealed record RecipeCandidate(Building Building, Recipe Recipe, Rational PerMachine);

/// <summary>
/// ある製品を作る／使うレシピの候補を出す．並びはデータセットの中の順（建物の順，その中でレシピの順）．
/// 対象の製品の量が決まっていないレシピは，線をつなげないので，入れない．
/// <c>unlockedOnly</c> が真のときは，解放されていないと分かっている建物とレシピを外す（不明は外さない）．
/// </summary>
public static class RecipeCandidates
{
    /// <summary>その製品を作る（出力に持つ）レシピ．</summary>
    public static ImmutableArray<RecipeCandidate> Producers(Dataset dataset, string productId, bool unlockedOnly) =>
        Find(dataset, productId, unlockedOnly, recipe => recipe.Outputs);

    /// <summary>その製品を使う（入力に持つ）レシピ．捨てるレシピも入る．</summary>
    public static ImmutableArray<RecipeCandidate> Consumers(Dataset dataset, string productId, bool unlockedOnly) =>
        Find(dataset, productId, unlockedOnly, recipe => recipe.Inputs);

    // side は，レシピの入力と出力のどちらを見るか
    private static ImmutableArray<RecipeCandidate> Find(Dataset dataset, string productId, bool unlockedOnly,
        Func<Recipe, ImmutableArray<RecipeItem>> side)
    {
        var found = ImmutableArray.CreateBuilder<RecipeCandidate>();
        foreach (var building in dataset.Buildings)
        {
            // null（不明）は false ではないので，外れない
            if (unlockedOnly && building.IsUnlocked == false)
            {
                continue;
            }

            foreach (var recipe in building.Recipes)
            {
                if (unlockedOnly && recipe.IsUnlocked == false)
                {
                    continue;
                }

                if (PerMachine(side(recipe), productId, recipe.DurationTicks) is { } perMachine)
                {
                    found.Add(new RecipeCandidate(building, recipe, perMachine));
                }
            }
        }

        return found.ToImmutable();
    }

    // 対象の製品の，1 台・月あたりの量．出し方は，箱の口の量（PortLookup.Describe）と同じ．
    // その製品が無いときと，量が 1 つでも決まっていないときは null
    private static Rational? PerMachine(ImmutableArray<RecipeItem> items, string productId, int durationTicks)
    {
        Rational? total = null;
        foreach (var item in items)
        {
            if (item.ProductId != productId)
            {
                continue;
            }

            var amount = item.IsRate ? item.Quantity : item.Quantity * PortLookup.TicksPerMonth / durationTicks;
            if (amount is null)
            {
                return null;
            }

            total = (total ?? Rational.Zero) + amount;
        }

        return total;
    }
}
