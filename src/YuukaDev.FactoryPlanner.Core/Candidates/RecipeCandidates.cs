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

/// <summary>建物とレシピの組．</summary>
public sealed record BuildingRecipe(Building Building, Recipe Recipe);

/// <summary>
/// ある製品を作る／使うレシピの候補を出す．並びはデータセットの中の順（建物の順，その中でレシピの順）．
/// 対象の製品の量が決まっていないレシピは，線をつなげないので，入れない．
/// 対象の製品の 1 台あたりの量が 0 以下のレシピも，作れない・使えないので，入れない．
/// <c>unlockedOnly</c> が真のときは，解放されていないと分かっている建物とレシピを外す（不明は外さない）．
/// 製品で絞らずに全部の組を出すのは <see cref="All"/>．解放の決まりは <see cref="IsHidden"/> の 1 か所にあり，
/// 一覧の数え方（<see cref="RecipeUsage"/>）も同じものを使う．
/// </summary>
public static class RecipeCandidates
{
    /// <summary>その製品を作る（出力に持つ）レシピ．</summary>
    public static ImmutableArray<RecipeCandidate> Producers(Dataset dataset, string productId, bool unlockedOnly) =>
        Find(dataset, productId, unlockedOnly, PortDirection.Output);

    /// <summary>その製品を使う（入力に持つ）レシピ．捨てるレシピも入る．</summary>
    public static ImmutableArray<RecipeCandidate> Consumers(Dataset dataset, string productId, bool unlockedOnly) =>
        Find(dataset, productId, unlockedOnly, PortDirection.Input);

    /// <summary>
    /// 全部の建物とレシピの組（データセットの中の順）．unlockedOnly が真のときは，Producers / Consumers と同じ決まりで外す
    /// （解放されていないと分かっている建物とレシピを外す．不明は外さない）．
    /// </summary>
    public static ImmutableArray<BuildingRecipe> All(Dataset dataset, bool unlockedOnly)
    {
        var all = ImmutableArray.CreateBuilder<BuildingRecipe>();
        foreach (var building in dataset.Buildings)
        {
            if (IsHidden(building.IsUnlocked, unlockedOnly))
            {
                continue;
            }

            foreach (var recipe in building.Recipes)
            {
                if (IsHidden(recipe.IsUnlocked, unlockedOnly))
                {
                    continue;
                }

                all.Add(new BuildingRecipe(building, recipe));
            }
        }

        return all.ToImmutable();
    }

    /// <summary>
    /// 「解放済みだけ」のときに外す建物・レシピか．外すのは，はっきり未解放（false）のものだけ．不明（null）は外さない．
    /// </summary>
    internal static bool IsHidden(bool? isUnlocked, bool unlockedOnly) => unlockedOnly && isUnlocked == false;

    // direction は，レシピの入口（使う）と出口（作る）のどちらを見るか
    private static ImmutableArray<RecipeCandidate> Find(Dataset dataset, string productId, bool unlockedOnly,
        PortDirection direction)
    {
        var found = ImmutableArray.CreateBuilder<RecipeCandidate>();
        foreach (var (building, recipe) in All(dataset, unlockedOnly))
        {
            // 口の量の出し方は，箱の口（PortLookup.Describe）と同じ．その製品が無いときと，量が 1 つでも決まっていないときは null
            var target = PortLookup.RecipePorts(recipe, direction, 1).FirstOrDefault(port => port.ProductId == productId);
            if (target?.PerMachine is { Sign: > 0 } perMachine)
            {
                found.Add(new RecipeCandidate(building, recipe, perMachine));
            }
        }

        return found.ToImmutable();
    }
}
