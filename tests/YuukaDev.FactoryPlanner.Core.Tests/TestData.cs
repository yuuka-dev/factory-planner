namespace YuukaDev.FactoryPlanner.Core.Tests;

/// <summary>テストのデータを短く書くための補助．中身は架空．</summary>
internal static class TestData
{
    /// <summary>建物を並べたデータセット．製品は，レシピに出てくる ID から自動で作る（名前なし）．ゲーム名は "test"．</summary>
    public static Dataset MakeDataset(params Building[] buildings)
    {
        var products = buildings
            .SelectMany(building => building.Recipes)
            .SelectMany(recipe => recipe.Inputs.Concat(recipe.Outputs))
            .Select(item => item.ProductId)
            .Distinct()
            .Select(id => new Product(id, LocalizedNames.Empty, ProductKind.Unknown, ModId: null, Icon: null))
            .ToImmutableArray();

        return new Dataset(folderPath: null, formatVersion: DatasetFields.CurrentFormatVersion, exportedAtUtc: null,
            gameName: "test", gameVersion: null, languages: [], mods: [], products: products, buildings: [.. buildings],
            warnings: []);
    }

    /// <summary>建物を作る．解放済みで，名前は無く，建設コストは不明．</summary>
    public static Building MakeBuilding(string id, int workers, params Recipe[] recipes) =>
        new(id, LocalizedNames.Empty, ModId: null, Icon: null, IsUnlocked: true, workers, BuildCost: null, [.. recipes]);

    /// <summary>
    /// レシピを作る．名前は無い．入力と出力は "Ore:12, Fuel:3" のように書く．
    /// 量に "?" を書くと不明．末尾に "!" を付けると isRate（"Torque:500!"）．量は小数も書ける（"A:2.5"）．"" は「なし」．
    /// </summary>
    public static Recipe MakeRecipe(string id, int ticks, string inputs, string outputs,
        bool disposal = false, int electricityKw = 0, int generatedKw = 0, bool? unlocked = true) =>
        new(id, LocalizedNames.Empty, unlocked, ticks, disposal ? DatasetFields.DestroyReasonDumpedOnTerrain : null,
            electricityKw, generatedKw, ParseItems(inputs), ParseItems(outputs));

    private static ImmutableArray<RecipeItem> ParseItems(string items) =>
        [.. items.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(ParseItem)];

    // "製品の ID:量" の 1 件を読む
    private static RecipeItem ParseItem(string item)
    {
        var parts = item.Split(':');
        var isRate = parts[1].EndsWith('!');
        var quantity = isRate ? parts[1][..^1] : parts[1];
        return new RecipeItem(parts[0],
            quantity == "?" ? null : Rational.FromDecimal(decimal.Parse(quantity, CultureInfo.InvariantCulture)),
            isRate);
    }
}
