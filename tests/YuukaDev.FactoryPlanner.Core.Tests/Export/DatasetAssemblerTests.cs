namespace YuukaDev.FactoryPlanner.Core.Tests;

public class DatasetAssemblerTests
{
    // 見本の電力の製品（MakeSnapshot が，電力の印を付ける）
    private const string Power = "Sample_Power";

    private static readonly DateTime ExportedAt = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

    private static RawItem Item(string productId, long quantity, bool isRate = false) =>
        new() { ProductId = productId, Quantity = quantity, IsRate = isRate };

    private static RawRecipe MakeRecipe(string id, RawItem[]? inputs = null, RawItem[]? outputs = null, int ticks = 200)
    {
        var recipe = new RawRecipe { Id = id, DurationTicks = ticks, IsUnlocked = true };
        recipe.Inputs.AddRange(inputs ?? []);
        recipe.Outputs.AddRange(outputs ?? []);
        return recipe;
    }

    // 中身を問わないテスト用の，そのまま入るレシピ
    private static RawRecipe SimpleRecipe(string id = "r") => MakeRecipe(id, outputs: [Item("Sample_Ore", 1)]);

    private static RawBuilding MakeBuilding(string id, params RawRecipe[] recipes)
    {
        var building = new RawBuilding { Id = id, IsUnlocked = true, Workers = 1 };
        building.Recipes.AddRange(recipes);
        return building;
    }

    // 建物を並べた読み取りの結果．入出力に出てくる製品は，Products に自動で足す
    private static RawSnapshot MakeSnapshot(params RawBuilding[] buildings)
    {
        var snapshot = new RawSnapshot { GameName = "見本のゲーム", GameVersion = "1.0", Language = "ja-JP" };
        snapshot.Buildings.AddRange(buildings);
        var productIds = buildings
            .SelectMany(building => building.Recipes)
            .SelectMany(recipe => recipe.Inputs.Concat(recipe.Outputs))
            .Select(item => item.ProductId)
            .Distinct(StringComparer.Ordinal);
        foreach (var id in productIds)
        {
            snapshot.Products.Add(new RawProduct { Id = id, Kind = "loose", ModId = "sample-mod", IsElectricity = id == Power });
        }

        return snapshot;
    }

    private static RawProduct ProductIn(RawSnapshot snapshot, string id) => snapshot.Products.Single(product => product.Id == id);

    private static AssembledDataset Assemble(RawSnapshot snapshot) => DatasetAssembler.Assemble(snapshot, ExportedAt);

    // レシピを並べた建物 1 つを組み立てて，その建物を返す
    private static BuildingDto AssembleBuilding(params RawRecipe[] recipes) =>
        Assert.Single(Assemble(MakeSnapshot(MakeBuilding("SampleSmelter", recipes))).Dataset.Buildings);

    private static RecipeDto AssembleRecipe(RawRecipe recipe) => Assert.Single(AssembleBuilding(recipe).Recipes);

    // 版・書き出した時刻・ゲームの名前と版が入る
    [Fact]
    public void Header_IsCopied()
    {
        var dataset = Assemble(MakeSnapshot()).Dataset;
        Assert.Equal(1, dataset.FormatVersion);
        Assert.Equal("2026-01-02T03:04:05Z", dataset.ExportedAtUtc);
        Assert.Equal("見本のゲーム", dataset.GameName);
        Assert.Equal("1.0", dataset.GameVersion);
    }

    // 手元の時刻を渡しても，UTC にして書く
    [Fact]
    public void Header_LocalTime_IsConvertedToUtc()
    {
        var local = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Local);
        var expected = local.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        Assert.Equal(expected, DatasetAssembler.Assemble(MakeSnapshot(), local).Dataset.ExportedAtUtc);
    }

    private static List<string> LanguagesFor(string language)
    {
        var snapshot = MakeSnapshot();
        snapshot.Language = language;
        return Assemble(snapshot).Dataset.Languages;
    }

    // 言語は，いまの言語と英語の順
    [Fact]
    public void Languages_CurrentThenEnglish() => Assert.Equal(new[] { "ja-JP", "en-US" }, LanguagesFor("ja-JP"));

    // いまの言語が英語なら，1 つだけ
    [Fact]
    public void Languages_EnglishOnly() => Assert.Equal(new[] { "en-US" }, LanguagesFor("en-US"));

    // 言語が分からなければ und にする
    [Fact]
    public void Languages_Unknown() => Assert.Equal(new[] { "und", "en-US" }, LanguagesFor(""));

    private static SortedDictionary<string, string> BuildingNames(string language, string name, string? englishName)
    {
        var building = MakeBuilding("SampleSmelter", SimpleRecipe());
        building.Name = name;
        building.EnglishName = englishName;
        var snapshot = MakeSnapshot(building);
        snapshot.Language = language;
        return Assert.Single(Assemble(snapshot).Dataset.Buildings).Names;
    }

    // いまの言語の名前と，英語の名前が入る
    [Fact]
    public void Names_CurrentAndEnglish()
    {
        var names = BuildingNames("ja-JP", "見本の炉", "Sample smelter");
        Assert.Equal(2, names.Count);
        Assert.Equal("見本の炉", names["ja-JP"]);
        Assert.Equal("Sample smelter", names["en-US"]);
    }

    // 英語の名前が取れなければ，いまの言語の名前だけ
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Names_NoEnglish(string? englishName)
    {
        var name = Assert.Single(BuildingNames("ja-JP", "見本の炉", englishName));
        Assert.Equal("ja-JP", name.Key);
        Assert.Equal("見本の炉", name.Value);
    }

    // 英語で遊んでいるときは，名前は en-US の 1 つ．いまの言語の名前が空なら，英語の名前を使う
    [Theory]
    [InlineData("Smelter", null)]
    [InlineData("", "Smelter")]
    public void Names_EnglishGame(string name, string? englishName)
    {
        var entry = Assert.Single(BuildingNames("en-US", name, englishName));
        Assert.Equal("en-US", entry.Key);
        Assert.Equal("Smelter", entry.Value);
    }

    // 名前の無いレシピには，名前を入れない
    [Fact]
    public void Names_RecipeWithoutName_HasNoNames()
    {
        var recipe = SimpleRecipe();
        recipe.Name = "";
        recipe.EnglishName = "";
        Assert.Empty(AssembleRecipe(recipe).Names);
    }

    // 建物は，ID の順（Ordinal）に並べる
    [Fact]
    public void Buildings_AreSortedById()
    {
        var result = Assemble(MakeSnapshot(
            MakeBuilding("b", SimpleRecipe()), MakeBuilding("A", SimpleRecipe()), MakeBuilding("a", SimpleRecipe())));
        Assert.Equal(new[] { "A", "a", "b" }, result.Dataset.Buildings.Select(building => building.Id));
    }

    // 同じ ID の建物は，先のものだけを入れる
    [Fact]
    public void Buildings_DuplicateId_KeepsFirst()
    {
        var first = MakeBuilding("SampleSmelter", SimpleRecipe());
        var second = MakeBuilding("SampleSmelter", SimpleRecipe());
        first.Workers = 1;
        second.Workers = 2;

        var result = Assemble(MakeSnapshot(first, second));

        Assert.Equal(1, Assert.Single(result.Dataset.Buildings).Workers);
        Assert.Contains(result.Notes, note => note.Contains("SampleSmelter"));
    }

    // レシピの順は，そのまま
    [Fact]
    public void Recipes_KeepOrder() =>
        Assert.Equal(new[] { "r2", "r1" }, AssembleBuilding(SimpleRecipe("r2"), SimpleRecipe("r1")).Recipes.Select(recipe => recipe.Id));

    // 入力の電力は，消費の kW に足して，入力には入れない
    [Fact]
    public void Electricity_InputGoesToConsumption()
    {
        var raw = MakeRecipe("r", inputs: [Item(Power, 20), Item("Sample_Ore", 4)], outputs: [Item("Sample_Plate", 1)]);
        raw.ElectricityKw = 50;

        var recipe = AssembleRecipe(raw);

        Assert.Equal(70m, recipe.ElectricityKw);
        Assert.Equal("Sample_Ore", Assert.Single(recipe.Inputs).Product);
    }

    private static RawRecipe GeneratorRecipe() => MakeRecipe("r", outputs: [Item(Power, 300), Item("Sample_Fume", 8)]);

    // 出力の電力は，発電の kW にして，出力には入れない
    [Fact]
    public void Electricity_OutputGoesToGeneration()
    {
        var recipe = AssembleRecipe(GeneratorRecipe());
        Assert.Equal(300m, recipe.GeneratedKw);
        Assert.Equal("Sample_Fume", Assert.Single(recipe.Outputs).Product);
    }

    // 電力は，製品の一覧に入れない
    [Fact]
    public void Electricity_IsNotAProduct()
    {
        var result = Assemble(MakeSnapshot(MakeBuilding("SampleDynamo", GeneratorRecipe())));
        Assert.Equal("Sample_Fume", Assert.Single(result.Dataset.Products).Id);
    }

    // 同じ側の同じ製品は，量を足して 1 つにする．位置は最初のもの
    [Fact]
    public void Items_SameProductOnSameSide_IsMerged()
    {
        var recipe = AssembleRecipe(MakeRecipe("r", inputs: [Item("Sample_Ore", 4), Item("Sample_Coal", 1), Item("Sample_Ore", 6)]));
        Assert.Equal(new[] { "Sample_Ore", "Sample_Coal" }, recipe.Inputs.Select(item => item.Product));
        Assert.Equal(new decimal?[] { 10, 1 }, recipe.Inputs.Select(item => item.Quantity));
    }

    // 入力と出力の同じ製品は，まとめない
    [Fact]
    public void Items_SameProductOnBothSides_StaysSeparate()
    {
        var recipe = AssembleRecipe(MakeRecipe("r", inputs: [Item("Sample_Water", 4)], outputs: [Item("Sample_Water", 2)]));
        Assert.Equal(4m, Assert.Single(recipe.Inputs).Quantity);
        Assert.Equal(2m, Assert.Single(recipe.Outputs).Quantity);
    }

    // 出力の量 0 は「決まっていない」
    [Fact]
    public void Items_ZeroOutput_IsUnknown() =>
        Assert.Null(Assert.Single(AssembleRecipe(MakeRecipe("r", outputs: [Item("Sample_Ore", 0)])).Outputs).Quantity);

    // 決まっていない量と足し合わせたら，決まっていない
    [Theory]
    [InlineData(0, 5)]
    [InlineData(5, 0)]
    public void Items_ZeroOutputMergedWithNumber_IsUnknown(long first, long second)
    {
        var recipe = AssembleRecipe(MakeRecipe("r", outputs: [Item("Sample_Ore", first), Item("Sample_Ore", second)]));
        Assert.Null(Assert.Single(recipe.Outputs).Quantity);
    }

    // 入力の量 0 は，0 のまま
    [Fact]
    public void Items_ZeroInput_StaysZero() =>
        Assert.Equal(0m, Assert.Single(AssembleRecipe(MakeRecipe("r", inputs: [Item("Sample_Ore", 0)])).Inputs).Quantity);

    // 「月あたりに直さない」印は，写す
    [Fact]
    public void Items_IsRate_IsCopied()
    {
        var recipe = AssembleRecipe(MakeRecipe("r", outputs: [Item("Sample_Ore", 1, isRate: true)]));
        Assert.True(Assert.Single(recipe.Outputs).IsRate);
    }

    // 所要時間が 0 以下でも，月あたりの量しか無ければ，1 か月にする
    [Fact]
    public void Duration_NonPositive_AllRate_Becomes600()
    {
        var recipe = AssembleRecipe(
            MakeRecipe("r", inputs: [Item("Sample_Fuel", 5, isRate: true)], outputs: [Item(Power, 100)], ticks: 0));
        Assert.Equal(600, recipe.DurationTicks);
        Assert.Equal(100m, recipe.GeneratedKw);
    }

    // 入出力が電力だけのレシピも同じ
    [Fact]
    public void Duration_NonPositive_NoItems_Becomes600() =>
        Assert.Equal(600, AssembleRecipe(MakeRecipe("r", outputs: [Item(Power, 100)], ticks: -1)).DurationTicks);

    // 1 回ごとの量があるのに所要時間が 0 以下なら，入れない
    [Fact]
    public void Duration_NonPositive_WithNormalItem_IsSkipped()
    {
        var skipped = MakeRecipe("SampleBadRecipe", inputs: [Item("Sample_Ore", 1)], ticks: 0);

        var result = Assemble(MakeSnapshot(MakeBuilding("SampleSmelter", SimpleRecipe("ok"), skipped)));

        Assert.Equal("ok", Assert.Single(Assert.Single(result.Dataset.Buildings).Recipes).Id);
        Assert.Contains(result.Notes, note => note.Contains("SampleSmelter") && note.Contains("SampleBadRecipe"));
    }

    // 入出力も発電も無いレシピは，入れない
    [Fact]
    public void Recipe_WithNothing_IsSkipped()
    {
        var result = Assemble(MakeSnapshot(
            MakeBuilding("SampleSmelter", SimpleRecipe("ok"), MakeRecipe("SampleNothing"))));

        Assert.Equal("ok", Assert.Single(Assert.Single(result.Dataset.Buildings).Recipes).Id);
        Assert.Contains(result.Notes, note => note.Contains("SampleNothing"));
    }

    // ID の無いレシピは，建物の ID を使う
    [Fact]
    public void RecipeId_Empty_UsesBuildingId() => Assert.Equal("SampleSmelter", AssembleRecipe(SimpleRecipe("")).Id);

    // 建物の中で ID が重なれば，番号を付ける
    [Fact]
    public void RecipeId_Duplicate_GetsSuffix()
    {
        var result = Assemble(MakeSnapshot(
            MakeBuilding("SampleSmelter", SimpleRecipe("r"), SimpleRecipe("r"), SimpleRecipe("r"))));

        Assert.Equal(new[] { "r", "r~2", "r~3" }, Assert.Single(result.Dataset.Buildings).Recipes.Select(recipe => recipe.Id));
        Assert.Contains(result.Notes, note => note.Contains("r~2"));
    }

    // 建物の ID で埋めた結果が重なるときも，番号を付ける
    [Fact]
    public void RecipeId_EmptyAfterSameAsBuilding_GetsSuffix()
    {
        var building = Assert.Single(
            Assemble(MakeSnapshot(MakeBuilding("B", SimpleRecipe("B"), SimpleRecipe("")))).Dataset.Buildings);
        Assert.Equal(new[] { "B", "B~2" }, building.Recipes.Select(recipe => recipe.Id));
    }

    // レシピが 1 つも残らない建物は，入れない
    [Fact]
    public void Building_WithoutRecipes_IsOmitted()
    {
        var empty = MakeBuilding("SampleEmpty");
        var broken = MakeBuilding("SampleBroken", MakeRecipe("r", inputs: [Item("Sample_Ore", 1)], ticks: 0));
        var smelter = MakeBuilding("SampleSmelter", SimpleRecipe());
        empty.IconPath = "Sample/Icons/Empty";
        broken.IconPath = "Sample/Icons/Broken";
        smelter.IconPath = "Sample/Icons/Smelter";

        var result = Assemble(MakeSnapshot(empty, broken, smelter));

        Assert.Equal("SampleSmelter", Assert.Single(result.Dataset.Buildings).Id);
        Assert.Equal("Sample/Icons/Smelter", Assert.Single(result.Icons).SourcePath);
        // 入れなかった建物は，1 行にまとめて書く
        Assert.Contains(result.Notes, note => note.Contains("SampleEmpty") && note.Contains("SampleBroken"));
    }

    // 製品は，レシピに出てくるものだけを，ID の順（Ordinal）に並べる
    [Fact]
    public void Products_OnlyReferenced_SortedById()
    {
        var recipe = MakeRecipe("r", inputs: [Item("Sample_b", 1), Item("Sample_a", 1)], outputs: [Item("Sample_C", 1)]);
        var snapshot = MakeSnapshot(MakeBuilding("SampleSmelter", recipe));
        snapshot.Products.Add(new RawProduct { Id = "Sample_Unused" });

        var products = Assemble(snapshot).Dataset.Products;

        Assert.Equal(new[] { "Sample_C", "Sample_a", "Sample_b" }, products.Select(product => product.Id));
    }

    // 飛ばしたレシピだけが使う製品は，入れない
    [Fact]
    public void Products_FromSkippedRecipe_AreOmitted()
    {
        var skipped = MakeRecipe("skipped", inputs: [Item("Sample_Gone", 1)], ticks: 0);

        var result = Assemble(MakeSnapshot(MakeBuilding("SampleSmelter", SimpleRecipe("ok"), skipped)));

        Assert.Equal("Sample_Ore", Assert.Single(result.Dataset.Products).Id);
    }

    // 読めていない製品は，ID だけで入れる
    [Fact]
    public void Products_MissingInSnapshot_GetsIdOnly()
    {
        var snapshot = MakeSnapshot(MakeBuilding("SampleSmelter", SimpleRecipe()));
        snapshot.Products.Clear();

        var result = Assemble(snapshot);

        var product = Assert.Single(result.Dataset.Products);
        Assert.Equal("Sample_Ore", product.Id);
        Assert.Equal("", product.Kind);
        Assert.Equal("", product.Mod);
        Assert.Null(product.Icon);
        Assert.Empty(product.Names);
        Assert.Contains(result.Notes, note => note.Contains("Sample_Ore"));
    }

    // 製品の種類・MOD・名前は，写す
    [Fact]
    public void Products_KindModNames_AreCopied()
    {
        var snapshot = MakeSnapshot(MakeBuilding("SampleSmelter", SimpleRecipe()));
        var raw = ProductIn(snapshot, "Sample_Ore");
        raw.Kind = "fluid";
        raw.ModId = "sample-mod";
        raw.Name = "見本の鉱石";
        raw.EnglishName = "Sample ore";

        var product = Assert.Single(Assemble(snapshot).Dataset.Products);

        Assert.Equal("fluid", product.Kind);
        Assert.Equal("sample-mod", product.Mod);
        Assert.Equal("見本の鉱石", product.Names["ja-JP"]);
        Assert.Equal("Sample ore", product.Names["en-US"]);
    }

    // アイコンの名前は，製品，建物の順に割り当てる．絵の無いものには割り当てない
    [Fact]
    public void Icons_AreAllocated_ProductsThenBuildings()
    {
        var smelter = MakeBuilding(
            "SampleSmelter", MakeRecipe("r", inputs: [Item("Sample_Ore", 1)], outputs: [Item("Sample_Slag", 1)]));
        smelter.IconPath = "Sample/Icons/Smelter";
        var snapshot = MakeSnapshot(smelter);
        ProductIn(snapshot, "Sample_Ore").IconPath = "Sample/Icons/Ore";
        ProductIn(snapshot, "Sample_Slag").IconPath = "";

        var result = Assemble(snapshot);

        Assert.Equal(new[] { "Sample_Ore.png", null }, result.Dataset.Products.Select(product => product.Icon));
        Assert.Equal("SampleSmelter.png", Assert.Single(result.Dataset.Buildings).Icon);
        Assert.Equal(new[] { "Sample/Icons/Ore", "Sample/Icons/Smelter" }, result.Icons.Select(icon => icon.SourcePath));
        Assert.Equal(new[] { "Sample_Ore.png", "SampleSmelter.png" }, result.Icons.Select(icon => icon.FileName));
    }

    // 製品と建物で名前が重なれば，あとのものに番号を付ける
    [Fact]
    public void Icons_Collision_GetsSuffix()
    {
        var building = MakeBuilding("sample_x", MakeRecipe("r", outputs: [Item("Sample_X", 1)]));
        building.IconPath = "Sample/Icons/Building";
        var snapshot = MakeSnapshot(building);
        ProductIn(snapshot, "Sample_X").IconPath = "Sample/Icons/Product";

        var result = Assemble(snapshot);

        Assert.Equal("Sample_X.png", Assert.Single(result.Dataset.Products).Icon);
        Assert.Equal("sample_x~2.png", Assert.Single(result.Dataset.Buildings).Icon);
    }

    // MOD は順のまま．ID の無いものと，2 回目以降の同じ ID は落とす
    [Fact]
    public void Mods_KeepOrder_DropEmptyAndDuplicates()
    {
        var snapshot = MakeSnapshot();
        snapshot.Mods.Add(new RawMod { Id = "b", DisplayName = "B", Version = "1.0", Kind = "core" });
        snapshot.Mods.Add(new RawMod { Id = "", DisplayName = "無名" });
        snapshot.Mods.Add(new RawMod { Id = "a", DisplayName = "A" });
        snapshot.Mods.Add(new RawMod { Id = "b", DisplayName = "B の 2 つ目" });

        var mods = Assemble(snapshot).Dataset.Mods;

        Assert.Equal(new[] { "b", "a" }, mods.Select(mod => mod.Id));
        Assert.Equal("B", mods[0].DisplayName);
        Assert.Equal("1.0", mods[0].Version);
        Assert.Equal("core", mods[0].Kind);
    }

    // 労働者の数と解放の状態は，写す
    [Fact]
    public void Workers_AndUnlocked_AreCopied()
    {
        var recipe = SimpleRecipe();
        recipe.IsUnlocked = false;
        var raw = MakeBuilding("SampleSmelter", recipe);
        raw.Workers = 8;
        raw.IsUnlocked = false;

        var building = Assert.Single(Assemble(MakeSnapshot(raw)).Dataset.Buildings);

        Assert.Equal(8, building.Workers);
        Assert.False(building.IsUnlocked);
        Assert.False(Assert.Single(building.Recipes).IsUnlocked);
    }

    // 建設の資材を持つ，1 つだけの建物の読み取り．資材の製品は Products に足す
    private static RawSnapshot CostSnapshot(params RawItem[] cost)
    {
        var building = MakeBuilding("SampleSmelter", SimpleRecipe());
        building.BuildCost = [.. cost];
        var snapshot = MakeSnapshot(building);
        foreach (var id in cost.Select(item => item.ProductId).Distinct(StringComparer.Ordinal).Where(id => id != "Sample_Ore"))
        {
            snapshot.Products.Add(new RawProduct { Id = id, Kind = "countable", ModId = "sample-mod", IsElectricity = id == Power });
        }

        return snapshot;
    }

    // 読めなかった建設コストは，不明のまま．notes にも書かない
    [Fact]
    public void BuildCost_NotRead_StaysUnknown()
    {
        var result = Assemble(MakeSnapshot(MakeBuilding("SampleSmelter", SimpleRecipe())));

        Assert.Null(Assert.Single(result.Dataset.Buildings).BuildCost);
        Assert.Empty(result.Notes);
    }

    // 資材の無い建物（ただで建つ）は，空のリスト．不明とは別
    [Fact]
    public void BuildCost_Empty_StaysEmpty()
    {
        var result = Assemble(CostSnapshot());

        var cost = Assert.Single(result.Dataset.Buildings).BuildCost;
        Assert.NotNull(cost);
        Assert.Empty(cost);
        Assert.Empty(result.Notes);
    }

    // 製品の ID の順（Ordinal）に並べ，同じ製品は足して 1 つにする
    [Fact]
    public void BuildCost_IsSortedAndMerged()
    {
        var result = Assemble(CostSnapshot(Item("Sample_b", 3), Item("Sample_a", 5), Item("Sample_C", 1), Item("Sample_b", 4)));

        var cost = Assert.Single(result.Dataset.Buildings).BuildCost;
        Assert.NotNull(cost);
        Assert.Equal(new[] { ("Sample_C", 1L), ("Sample_a", 5L), ("Sample_b", 7L) }, cost.Select(item => (item.Product, item.Quantity)));
        Assert.Empty(result.Notes);
    }

    // 資材にしか出てこない製品も，名前・種類・アイコンを付けて products に入れる
    [Fact]
    public void BuildCost_Products_AreIncluded()
    {
        var snapshot = CostSnapshot(Item("Sample_Brick", 40));
        var brick = ProductIn(snapshot, "Sample_Brick");
        brick.Name = "見本の煉瓦";
        brick.IconPath = "Sample/Icons/Brick";

        var result = Assemble(snapshot);

        Assert.Equal(new[] { "Sample_Brick", "Sample_Ore" }, result.Dataset.Products.Select(product => product.Id));
        var product = result.Dataset.Products[0];
        Assert.Equal("countable", product.Kind);
        Assert.Equal("見本の煉瓦", product.Names["ja-JP"]);
        Assert.Equal("Sample_Brick.png", product.Icon);
        Assert.Contains(result.Icons, icon => icon.SourcePath == "Sample/Icons/Brick");
    }

    // 個数が 0 以下の資材が 1 つでもあれば，その建物のコストは丸ごと不明．ほかの資材の製品も入れない
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void BuildCost_NonPositiveQuantity_IsUnknown(long quantity)
    {
        var result = Assemble(CostSnapshot(Item("Sample_Brick", 40), Item("Sample_Beam", quantity)));

        Assert.Null(Assert.Single(result.Dataset.Buildings).BuildCost);
        Assert.Contains("SampleSmelter", Assert.Single(result.Notes));
        Assert.Equal("Sample_Ore", Assert.Single(result.Dataset.Products).Id);
    }

    // 読み取った製品に無いもの（電力の製品も，products には入らない）を指していれば，丸ごと不明
    [Theory]
    [InlineData("Sample_Missing")]
    [InlineData(Power)]
    public void BuildCost_UnknownProduct_IsUnknown(string productId)
    {
        var snapshot = CostSnapshot(Item("Sample_Brick", 40), Item(productId, 1));
        snapshot.Products.RemoveAll(product => product.Id == "Sample_Missing");

        var result = Assemble(snapshot);

        Assert.Null(Assert.Single(result.Dataset.Buildings).BuildCost);
        Assert.Contains("SampleSmelter", Assert.Single(result.Notes));
        Assert.Equal("Sample_Ore", Assert.Single(result.Dataset.Products).Id);
    }

    // おかしい建物があっても，ほかの建物のコストはそのまま
    [Fact]
    public void BuildCost_OtherBuildings_AreNotAffected()
    {
        var good = MakeBuilding("SampleGood", SimpleRecipe());
        good.BuildCost = [Item("Sample_Ore", 2)];
        var bad = MakeBuilding("SampleBad", SimpleRecipe());
        bad.BuildCost = [Item("Sample_Ore", 0)];

        var result = Assemble(MakeSnapshot(good, bad));

        Assert.Null(result.Dataset.Buildings[0].BuildCost);
        Assert.Equal(2, Assert.Single(result.Dataset.Buildings[1].BuildCost!).Quantity);
    }

    // 入れない建物（レシピが無い）の資材は，products に入れない
    [Fact]
    public void BuildCost_OfOmittedBuilding_IsNotCounted()
    {
        var empty = MakeBuilding("SampleEmpty");
        empty.BuildCost = [Item("Sample_Brick", 1)];
        var snapshot = MakeSnapshot(empty, MakeBuilding("SampleSmelter", SimpleRecipe()));
        snapshot.Products.Add(new RawProduct { Id = "Sample_Brick" });

        Assert.Equal("Sample_Ore", Assert.Single(Assemble(snapshot).Dataset.Products).Id);
    }

    // 組み立てた結果を書いた dataset.json を，アプリの読み手が読める
    [Fact]
    public void RoundTrip_ReaderUnderstandsTheResult()
    {
        var smelting = MakeRecipe("smelt", inputs: [Item("Sample_Ore", 10)], outputs: [Item("Sample_Plate", 5)]);
        smelting.ElectricityKw = 40;
        smelting.Name = "見本の精錬";
        var smelter = MakeBuilding("SampleSmelter", smelting);
        smelter.Name = "見本の炉";
        var dynamo = MakeBuilding(
            "SampleDynamo", MakeRecipe("generate", inputs: [Item("Sample_Steam", 8)], outputs: [Item(Power, 300)], ticks: 100));
        dynamo.Name = "見本の発電機";
        var snapshot = MakeSnapshot(smelter, dynamo);
        ProductIn(snapshot, "Sample_Ore").Name = "見本の鉱石";

        var dataset = DatasetReader.Parse(DatasetJsonWriter.Write(Assemble(snapshot).Dataset));

        Assert.Empty(dataset.Warnings);
        Assert.Equal(2, dataset.Buildings.Length);
        Assert.Equal(3, dataset.Products.Length);

        var readSmelter = dataset.FindBuilding("SampleSmelter");
        Assert.NotNull(readSmelter);
        Assert.Equal("見本の炉", readSmelter.Names.Resolve("ja-JP", readSmelter.Id));
        var readSmelting = Assert.Single(readSmelter.Recipes);
        Assert.Equal("見本の精錬", readSmelting.Names.Resolve("ja-JP", readSmelting.Id));
        Assert.Equal(200, readSmelting.DurationTicks);
        Assert.Equal<Rational?>(40, readSmelting.ElectricityKw);
        Assert.Equal<Rational?>(10, Assert.Single(readSmelting.Inputs).Quantity);
        Assert.Equal<Rational?>(5, Assert.Single(readSmelting.Outputs).Quantity);

        var readDynamo = dataset.FindBuilding("SampleDynamo");
        Assert.NotNull(readDynamo);
        Assert.Equal("見本の発電機", readDynamo.Names.Resolve("ja-JP", readDynamo.Id));
        var readGenerate = Assert.Single(readDynamo.Recipes);
        Assert.Equal(100, readGenerate.DurationTicks);
        Assert.Equal<Rational?>(300, readGenerate.GeneratedKw);
        Assert.Equal<Rational?>(8, Assert.Single(readGenerate.Inputs).Quantity);
        Assert.Empty(readGenerate.Outputs);

        var ore = dataset.FindProduct("Sample_Ore");
        Assert.NotNull(ore);
        Assert.Equal("見本の鉱石", ore.Names.Resolve("ja-JP", ore.Id));
    }

    // 建設コストも，書いた dataset.json から読める．不明・ただ・資材ありは，読んだあとも区別できる
    [Fact]
    public void RoundTrip_BuildCost()
    {
        var unknown = MakeBuilding("SampleUnknown", SimpleRecipe());
        var free = MakeBuilding("SampleFree", SimpleRecipe());
        free.BuildCost = [];
        var costly = MakeBuilding("SampleCostly", SimpleRecipe());
        costly.BuildCost = [Item("Sample_Ore", 40)];

        var dataset = DatasetReader.Parse(DatasetJsonWriter.Write(Assemble(MakeSnapshot(unknown, free, costly)).Dataset));

        Assert.Empty(dataset.Warnings);
        Assert.Null(dataset.FindBuilding("SampleUnknown")!.BuildCost);
        Assert.Empty(dataset.FindBuilding("SampleFree")!.BuildCost!.Value);
        Assert.Equal([new BuildCostItem("Sample_Ore", 40)], dataset.FindBuilding("SampleCostly")!.BuildCost!.Value);
    }

    // 渡す順が違っても，同じ dataset.json になる（アイコンの番号の付き方も変わらない）
    [Fact]
    public void Assemble_IsDeterministic()
    {
        static string Write(bool reversed)
        {
            var first = MakeBuilding(
                "SampleBuilding", MakeRecipe("r1", inputs: [Item("Sample_A", 1)], outputs: [Item("sample_a", 2)]));
            var second = MakeBuilding("samplebuilding", MakeRecipe("r2", outputs: [Item("Sample_Z", 3)]));
            first.IconPath = "Sample/Icons/First";
            second.IconPath = "Sample/Icons/Second";
            var snapshot = MakeSnapshot(first, second);
            foreach (var product in snapshot.Products)
            {
                product.IconPath = "Sample/Icons/" + product.Id;
            }

            if (reversed)
            {
                snapshot.Buildings.Reverse();
                snapshot.Products.Reverse();
            }

            return DatasetJsonWriter.Write(Assemble(snapshot).Dataset);
        }

        Assert.Equal(Write(reversed: false), Write(reversed: true));
    }

    // ここから下は，指示書の表に無い決まりの確かめ

    // 時刻の書き方は，PC の文化に依存しない（タイの暦では，年が 2569 になる）
    [Fact]
    public void Header_IgnoresCurrentCulture()
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("th-TH");
            Assert.Equal("2026-01-02T03:04:05Z", Assemble(MakeSnapshot()).Dataset.ExportedAtUtc);
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    // 英語で遊んでいて両方の名前があれば，いまの言語の名前を使う
    [Fact]
    public void Names_EnglishGame_PrefersCurrentName() =>
        Assert.Equal("Smelter", BuildingNames("en-US", "Smelter", "Other smelter")["en-US"]);

    // まとめた入出力の「月あたりに直さない」印は，最初のもの
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Items_Merged_KeepsFirstIsRate(bool first, bool second)
    {
        var recipe = AssembleRecipe(
            MakeRecipe("r", outputs: [Item("Sample_Ore", 1, first), Item("Sample_Ore", 2, second)]));
        Assert.Equal(first, Assert.Single(recipe.Outputs).IsRate);
    }

    // 読み取りの結果に同じ ID の製品が 2 つあれば，先のもの
    [Fact]
    public void Products_DuplicateInSnapshot_KeepsFirst()
    {
        var snapshot = MakeSnapshot(MakeBuilding("SampleSmelter", SimpleRecipe()));
        ProductIn(snapshot, "Sample_Ore").Kind = "fluid";
        snapshot.Products.Add(new RawProduct { Id = "Sample_Ore", Kind = "molten" });

        Assert.Equal("fluid", Assert.Single(Assemble(snapshot).Dataset.Products).Kind);
    }

    // 建物の MOD と，レシピの製品が消える理由は，写す
    [Fact]
    public void BuildingMod_AndDestroyReason_AreCopied()
    {
        var recipe = SimpleRecipe();
        recipe.DestroyReason = "General";
        var raw = MakeBuilding("SampleSmelter", recipe);
        raw.ModId = "sample-mod";

        var building = Assert.Single(Assemble(MakeSnapshot(raw)).Dataset.Buildings);

        Assert.Equal("sample-mod", building.Mod);
        Assert.Equal("General", Assert.Single(building.Recipes).DestroyReason);
    }
}
