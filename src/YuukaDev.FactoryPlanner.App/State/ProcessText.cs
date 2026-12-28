using YuukaDev.FactoryPlanner.Core.Chains;

namespace YuukaDev.FactoryPlanner.App.State;

/// <summary>工程の名前と絵．</summary>
/// <param name="Name">名前．機械のレシピは建物の名前，農場は「農場・作物（+ 肥料）」，畜産は畜産の名前．</param>
/// <param name="IconPath">建物・農場・畜産の絵のファイルの場所．無ければ null．</param>
/// <param name="IsMachineRecipe">建物とレシピの工程か．</param>
internal sealed record ProcessView(string Name, string? IconPath, bool IsMachineRecipe);

/// <summary>ラインの工程の名前を作る（状態を持たない）．農場と畜産は建物の一覧に無いので，農場の情報から引く．</summary>
internal static class ProcessText
{
    /// <summary>工程の名前と絵．データに無い工程は「建物の名前（無ければ ID） · レシピの ID」．</summary>
    public static ProcessView Describe(ProcessKey key, PlannerState state)
    {
        // 作物の工程と同じ形の ID を持つ機械のレシピは，機械のレシピとして扱う（Core と同じ）
        if (state.Dataset.FindBuilding(key.BuildingId)?.FindRecipe(key.RecipeId) is not null)
        {
            return new ProcessView(state.BuildingName(key.BuildingId), state.BuildingIconPath(key.BuildingId), true);
        }

        if (state.Dataset.Farming is { } data)
        {
            if (FarmProcesses.TryParseCrop(key.RecipeId, out var cropId, out var fertilizerId)
                && data.Farms.FirstOrDefault(farm => farm.Id == key.BuildingId) is { } farm
                && data.Crops.FirstOrDefault(crop => crop.Id == cropId) is { } crop)
            {
                var farmName = farm.Names.Resolve(state.Loc.DataLanguage, farm.Id);
                var cropName = crop.Names.Resolve(state.Loc.DataLanguage, crop.Id);
                var name = fertilizerId is null
                    ? state.Loc.Format("chain.farm.name", farmName, cropName)
                    : state.Loc.Format("chain.farm.fertilized", farmName, cropName, state.ProductName(fertilizerId));
                return new ProcessView(name, state.FarmIconPath(farm.Id, farm.Icon), false);
            }

            if (key.RecipeId == FarmProcesses.AnimalsRecipeId
                && data.AnimalFarms.FirstOrDefault(animal => animal.Id == key.BuildingId) is { } animal)
            {
                return new ProcessView(animal.Names.Resolve(state.Loc.DataLanguage, animal.Id),
                    state.FarmIconPath(animal.Id, animal.Icon), false);
            }
        }

        return new ProcessView($"{state.BuildingName(key.BuildingId)} · {key.RecipeId}", null, false);
    }

    /// <summary>レシピの無い工程（農場・畜産）の，全部の入出力と 1 面（1 棟）・月あたりの量．</summary>
    public static string Detail(ChainProcess process, PlannerState state)
    {
        var inputs = Items(process.Inputs, state);
        var outputs = Items(process.Outputs, state);
        return $"{inputs} → {outputs}".Trim();
    }

    private static string Items(IEnumerable<ChainRate> rates, PlannerState state) => string.Join(" + ",
        rates.Select(rate => $"{state.ProductName(rate.ProductId)} {DisplayText.Amount(rate.PerMachine)}"));
}
