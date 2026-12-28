using System.Collections.Immutable;
using YuukaDev.FactoryPlanner.Core.Datasets;

namespace YuukaDev.FactoryPlanner.Core.Candidates;

/// <summary>素材と，それを作るレシピ・使うレシピの数．</summary>
public sealed record ProductUsage(Product Product, int MadeBy, int UsedBy);

/// <summary>建物と，そのレシピの数．</summary>
public sealed record BuildingUsage(Building Building, int RecipeCount);

/// <summary>
/// 素材ごと・建物ごとの，レシピの数．建物とレシピの組（<see cref="RecipeCandidates.All"/>）を数える．
/// 建物を出すかどうかも，同じ解放の決まり（<see cref="RecipeCandidates.IsHidden"/>）で決める．
/// </summary>
public static class RecipeUsage
{
    /// <summary>レシピの出力に，その素材があるか（量は見ない）．</summary>
    public static bool Makes(Recipe recipe, string productId) => recipe.Outputs.Any(item => item.ProductId == productId);

    /// <summary>レシピの入力に，その素材があるか（量は見ない）．</summary>
    public static bool Uses(Recipe recipe, string productId) => recipe.Inputs.Any(item => item.ProductId == productId);

    /// <summary>素材ごとの数．並びは dataset.Products の順．</summary>
    /// <param name="dataset">数えるデータ．</param>
    /// <param name="unlockedOnly">真なら解放済みのレシピだけで数え，作るも使うも 0 の素材は入れない．</param>
    public static ImmutableArray<ProductUsage> Products(Dataset dataset, bool unlockedOnly)
    {
        // 素材ごとに全部のレシピを回さないように，1 回だけ回して ID ごとの数をためる
        var madeBy = new Dictionary<string, int>(StringComparer.Ordinal);
        var usedBy = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (_, recipe) in RecipeCandidates.All(dataset, unlockedOnly))
        {
            CountOnce(madeBy, recipe.Outputs);
            CountOnce(usedBy, recipe.Inputs);
        }

        return
        [
            .. dataset.Products
                .Select(product => new ProductUsage(product,
                    madeBy.GetValueOrDefault(product.Id), usedBy.GetValueOrDefault(product.Id)))
                .Where(row => !unlockedOnly || row.MadeBy > 0 || row.UsedBy > 0),
        ];
    }

    /// <summary>建物ごとの数．並びは dataset.Buildings の順．レシピが 0 の建物も入れる．</summary>
    /// <param name="dataset">数えるデータ．</param>
    /// <param name="unlockedOnly">真なら，未解放の建物を入れず（不明は入れる），解放済みのレシピだけを数える．</param>
    public static ImmutableArray<BuildingUsage> Buildings(Dataset dataset, bool unlockedOnly)
    {
        // ID が重なる建物があっても数が混ざらないように，建物そのもの（参照）ごとに数える
        var counts = new Dictionary<Building, int>(ReferenceEqualityComparer.Instance);
        foreach (var (building, _) in RecipeCandidates.All(dataset, unlockedOnly))
        {
            counts[building] = counts.GetValueOrDefault(building) + 1;
        }

        return
        [
            .. dataset.Buildings
                .Where(building => !RecipeCandidates.IsHidden(building.IsUnlocked, unlockedOnly))
                .Select(building => new BuildingUsage(building, counts.GetValueOrDefault(building))),
        ];
    }

    // 1 つのレシピの同じ側に同じ素材が 2 回あっても，1 と数える
    private static void CountOnce(Dictionary<string, int> counts, ImmutableArray<RecipeItem> items)
    {
        foreach (var productId in items.Select(item => item.ProductId).Distinct(StringComparer.Ordinal))
        {
            counts[productId] = counts.GetValueOrDefault(productId) + 1;
        }
    }
}
