using System.Text;

namespace YuukaDev.FactoryPlanner.Core.Tests;

public class DatasetReaderTests
{
    private const string Minimal = """{ "formatVersion": 1, "game": { "name": "G", "version": "1.2" } }""";

    // 全部の項目が入った建物を 1 つ持つデータ
    private const string Full = """
        { "formatVersion": 1, "exportedAtUtc": "2026-12-27T13:27:00Z", "game": { "name": "G", "version": "0.8.9" }, "languages": ["ja-JP", "en-US"],
          "mods": [ { "id": "m1", "displayName": "Mod One", "version": "1.2.0", "kind": "thirdParty" } ],
          "products": [ { "id": "P1", "names": { "ja-JP": "製品一", "en-US": "Product one" }, "kind": "countable", "mod": "m1", "icon": "P1.png" } ],
          "buildings": [ { "id": "B1", "names": { "ja-JP": "建物一", "en-US": "Building one" }, "mod": "m1", "icon": "B1.png", "isUnlocked": true, "workers": 8,
            "recipes": [ { "id": "R1", "names": { "ja-JP": "レシピ一" }, "isUnlocked": false, "durationTicks": 200, "destroyReason": "DumpedOnTerrain", "electricityKw": 40, "generatedKw": 2.5,
              "inputs": [ { "product": "P1", "quantity": 10 }, { "product": "P2", "quantity": 500, "isRate": true } ],
              "outputs": [ { "product": "P3", "quantity": 0.5 } ] } ] } ] }
        """;

    // 最小の JSON でも，版とゲームの名前と版が読め，ほかは空になる
    [Fact]
    public void Parse_Minimal_ReadsHeader()
    {
        var dataset = DatasetReader.Parse(Minimal);

        Assert.Equal("G", dataset.GameName);
        Assert.Equal("1.2", dataset.GameVersion);
        Assert.Equal(1, dataset.FormatVersion);
        Assert.Null(dataset.ExportedAtUtc);
        Assert.Empty(dataset.Mods);
        Assert.Empty(dataset.Products);
        Assert.Empty(dataset.Buildings);
        Assert.Empty(dataset.Languages);
        Assert.Empty(dataset.Warnings);
        Assert.Null(dataset.FolderPath);
    }

    // JSON として読めない，根がオブジェクトでない，版が無い・整数でないものは Broken
    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("""{ "game": {} }""")]
    [InlineData("""{ "formatVersion": "1" }""")]
    [InlineData("""{ "formatVersion": 1.5 }""")]
    public void Parse_Broken_Throws(string json)
    {
        var exception = Assert.Throws<DatasetException>(() => DatasetReader.Parse(json));
        Assert.Equal(DatasetError.Broken, exception.Error);
    }

    // 版が 1 より小さければ TooOld，大きければ TooNew
    [Theory]
    [InlineData(0, DatasetError.TooOld)]
    [InlineData(-1, DatasetError.TooOld)]
    [InlineData(2, DatasetError.TooNew)]
    public void Parse_OtherVersions_Throw(int version, DatasetError expected)
    {
        var exception = Assert.Throws<DatasetException>(() => DatasetReader.Parse($$"""{ "formatVersion": {{version}} }"""));
        Assert.Equal(expected, exception.Error);
    }

    // 全部の項目が読める
    [Fact]
    public void Parse_FullBuilding_ReadsEveryField() => AssertFull(DatasetReader.Parse(Full));

    // 知らない項目は，どの階層にあっても無視する
    [Fact]
    public void Parse_IgnoresUnknownProperties()
    {
        var dataset = DatasetReader.Parse("""
            { "future": { "a": [1, 2] }, "formatVersion": 1, "exportedAtUtc": "2026-12-27T13:27:00Z", "game": { "name": "G", "version": "0.8.9" }, "languages": ["ja-JP", "en-US"],
              "mods": [ { "id": "m1", "displayName": "Mod One", "version": "1.2.0", "kind": "thirdParty" } ],
              "products": [ { "id": "P1", "names": { "ja-JP": "製品一", "en-US": "Product one" }, "kind": "countable", "mod": "m1", "icon": "P1.png" } ],
              "buildings": [ { "future": { "a": [1, 2] }, "id": "B1", "names": { "ja-JP": "建物一", "en-US": "Building one" }, "mod": "m1", "icon": "B1.png", "isUnlocked": true, "workers": 8,
                "recipes": [ { "future": { "a": [1, 2] }, "id": "R1", "names": { "ja-JP": "レシピ一" }, "isUnlocked": false, "durationTicks": 200, "destroyReason": "DumpedOnTerrain", "electricityKw": 40, "generatedKw": 2.5,
                  "inputs": [ { "future": { "a": [1, 2] }, "product": "P1", "quantity": 10 }, { "future": { "a": [1, 2] }, "product": "P2", "quantity": 500, "isRate": true } ],
                  "outputs": [ { "future": { "a": [1, 2] }, "product": "P3", "quantity": 0.5 } ] } ] } ] }
            """);

        AssertFull(dataset);
        Assert.Empty(dataset.Warnings);
    }

    // 無くてもよい項目が無ければ「不明」（null や空）になる
    [Fact]
    public void Parse_MissingOptionalFields_AreUnknown()
    {
        var dataset = DatasetReader.Parse("""
            { "formatVersion": 1, "buildings": [ { "id": "B", "recipes": [ { "id": "R", "durationTicks": 100 } ] } ] }
            """);

        var building = Assert.Single(dataset.Buildings);
        Assert.Null(building.IsUnlocked);
        Assert.Null(building.Workers);
        Assert.Null(building.ModId);
        Assert.Null(building.Icon);
        Assert.Empty(building.Names.ByLanguage);

        var recipe = Assert.Single(building.Recipes);
        Assert.Null(recipe.IsUnlocked);
        Assert.Null(recipe.DestroyReason);
        Assert.Null(recipe.ElectricityKw);
        Assert.Null(recipe.GeneratedKw);
        Assert.False(recipe.IsDisposal);
        Assert.Empty(recipe.Inputs);
        Assert.Empty(recipe.Outputs);
        Assert.Empty(dataset.Warnings);
    }

    // 量が null か，項目が無ければ，量は決まっていない
    [Fact]
    public void Parse_NullOrMissingQuantity_IsUnknown()
    {
        var dataset = DatasetReader.Parse("""
            { "formatVersion": 1, "buildings": [ { "id": "B", "recipes": [ { "id": "R", "durationTicks": 100,
              "outputs": [ { "product": "P", "quantity": null }, { "product": "Q" } ] } ] } ] }
            """);

        var recipe = Assert.Single(Assert.Single(dataset.Buildings).Recipes);
        Assert.Equal([new RecipeItem("P", null, false), new RecipeItem("Q", null, false)], recipe.Outputs);
    }

    // 型の違う値や，表せない数は「無い」と同じ扱いで，例外にならない
    [Fact]
    public void Parse_WrongTypes_AreTreatedAsMissing()
    {
        var dataset = DatasetReader.Parse("""
            { "formatVersion": 1,
              "products": [ { "id": 5 } ],
              "buildings": [ { "id": "B", "isUnlocked": "yes", "workers": 1.5, "recipes": [ { "id": "R", "durationTicks": 100, "electricityKw": "40",
                "outputs": [ { "product": "P", "quantity": "10" }, { "product": "Q", "quantity": 1e400 } ] } ] } ] }
            """);

        var building = Assert.Single(dataset.Buildings);
        Assert.Null(building.IsUnlocked);
        Assert.Null(building.Workers);
        var recipe = Assert.Single(building.Recipes);
        Assert.Null(recipe.ElectricityKw);
        Assert.Equal([new RecipeItem("P", null, false), new RecipeItem("Q", null, false)], recipe.Outputs);
        Assert.Empty(dataset.Products);
        Assert.Single(dataset.Warnings);
    }

    // 所要時間が無い・0 以下のレシピは読み飛ばして，レシピの ID を警告に残す（0 で割らない）
    [Fact]
    public void Parse_RecipeWithNonPositiveDuration_IsSkippedWithWarning()
    {
        var dataset = DatasetReader.Parse("""
            { "formatVersion": 1, "buildings": [ { "id": "B", "recipes": [
              { "id": "R0", "durationTicks": 0 },
              { "id": "Rneg", "durationTicks": -5 },
              { "id": "Rnone" },
              { "id": "Rok", "durationTicks": 100 } ] } ] }
            """);

        Assert.Equal("Rok", Assert.Single(Assert.Single(dataset.Buildings).Recipes).Id);
        Assert.Equal(3, dataset.Warnings.Length);
        Assert.Contains(dataset.Warnings, warning => warning.Contains("R0"));
        Assert.Contains(dataset.Warnings, warning => warning.Contains("Rneg"));
        Assert.Contains(dataset.Warnings, warning => warning.Contains("Rnone"));
    }

    // 量が負の入出力を持つレシピは，丸ごと読み飛ばす
    [Fact]
    public void Parse_NegativeQuantity_SkipsRecipeWithWarning()
    {
        var dataset = DatasetReader.Parse("""
            { "formatVersion": 1, "buildings": [ { "id": "B", "recipes": [
              { "id": "Rbad", "durationTicks": 100, "inputs": [ { "product": "P", "quantity": -1 } ] },
              { "id": "Rok", "durationTicks": 100, "inputs": [ { "product": "P", "quantity": 1 } ] } ] } ] }
            """);

        Assert.Equal("Rok", Assert.Single(Assert.Single(dataset.Buildings).Recipes).Id);
        Assert.Contains("Rbad", Assert.Single(dataset.Warnings));
    }

    // 出力の量が負のレシピも，丸ごと読み飛ばす
    [Fact]
    public void Parse_NegativeOutputQuantity_SkipsRecipeWithWarning()
    {
        var dataset = DatasetReader.Parse("""
            { "formatVersion": 1, "buildings": [ { "id": "B", "recipes": [
              { "id": "Rbad", "durationTicks": 100, "outputs": [ { "product": "P", "quantity": -1 } ] },
              { "id": "Rok", "durationTicks": 100, "outputs": [ { "product": "P", "quantity": 1 } ] } ] } ] }
            """);

        Assert.Equal("Rok", Assert.Single(Assert.Single(dataset.Buildings).Recipes).Id);
        Assert.Contains("Rbad", Assert.Single(dataset.Warnings));
    }

    // ID の無いもの（入出力は製品の ID が無いもの）は，その 1 件だけを読み飛ばす
    [Fact]
    public void Parse_EntriesWithoutId_AreSkippedWithWarning()
    {
        var dataset = DatasetReader.Parse("""
            { "formatVersion": 1,
              "mods": [ { "displayName": "No id" }, { "id": "m" } ],
              "products": [ { "kind": "loose" }, { "id": "P" } ],
              "buildings": [
                { "recipes": [ { "id": "InNoId", "durationTicks": 100 } ] },
                { "id": "B", "recipes": [
                  { "durationTicks": 100 },
                  { "id": "R", "durationTicks": 100, "inputs": [ { "quantity": 1 }, { "product": "P", "quantity": 2 } ] } ] } ] }
            """);

        Assert.Equal("m", Assert.Single(dataset.Mods).Id);
        Assert.Equal("P", Assert.Single(dataset.Products).Id);
        var building = Assert.Single(dataset.Buildings);
        Assert.Equal("B", building.Id);
        var recipe = Assert.Single(building.Recipes);
        Assert.Equal("R", recipe.Id);
        Assert.Equal([new RecipeItem("P", 2, false)], recipe.Inputs);
        Assert.Equal(5, dataset.Warnings.Length);
    }

    // 同じ ID が 2 回出たら，最初の 1 件を残す
    [Fact]
    public void Parse_DuplicateIds_KeepFirst()
    {
        var dataset = DatasetReader.Parse("""
            { "formatVersion": 1,
              "products": [ { "id": "P", "names": { "en-US": "first" } }, { "id": "P", "names": { "en-US": "second" } } ],
              "buildings": [
                { "id": "B", "workers": 1, "recipes": [ { "id": "R", "durationTicks": 100 }, { "id": "R", "durationTicks": 200 } ] },
                { "id": "B", "workers": 2 } ] }
            """);

        Assert.Equal("first", Assert.Single(dataset.Products).Names.Resolve("en-US", "P"));
        var building = Assert.Single(dataset.Buildings);
        Assert.Equal(1, building.Workers);
        Assert.Equal(100, Assert.Single(building.Recipes).DurationTicks);
        Assert.Equal(3, dataset.Warnings.Length);
    }

    // kind の文字列を読む．知らない文字列や，無いときは Unknown（MOD と製品の両方に同じ文字列を入れる）
    [Theory]
    [InlineData("core", ModKind.Core, ProductKind.Unknown)]
    [InlineData("dlc", ModKind.Dlc, ProductKind.Unknown)]
    [InlineData("thirdParty", ModKind.ThirdParty, ProductKind.Unknown)]
    [InlineData("countable", ModKind.Unknown, ProductKind.Countable)]
    [InlineData("loose", ModKind.Unknown, ProductKind.Loose)]
    [InlineData("fluid", ModKind.Unknown, ProductKind.Fluid)]
    [InlineData("molten", ModKind.Unknown, ProductKind.Molten)]
    [InlineData("virtual", ModKind.Unknown, ProductKind.Virtual)]
    [InlineData("weird", ModKind.Unknown, ProductKind.Unknown)]
    [InlineData(null, ModKind.Unknown, ProductKind.Unknown)]
    public void Parse_Kinds(string? kind, ModKind expectedModKind, ProductKind expectedProductKind)
    {
        var property = kind is null ? "" : $", \"kind\": \"{kind}\"";
        var dataset = DatasetReader.Parse($$"""
            { "formatVersion": 1, "mods": [ { "id": "m"{{property}} } ], "products": [ { "id": "P"{{property}} } ] }
            """);

        Assert.Equal(expectedModKind, Assert.Single(dataset.Mods).Kind);
        Assert.Equal(expectedProductKind, Assert.Single(dataset.Products).Kind);
    }

    // サードパーティの MOD だけを数える
    [Fact]
    public void Parse_ThirdPartyModCount_CountsOnlyThirdParty()
    {
        var dataset = DatasetReader.Parse("""
            { "formatVersion": 1, "mods": [
              { "id": "a", "kind": "core" }, { "id": "b", "kind": "dlc" },
              { "id": "c", "kind": "thirdParty" }, { "id": "d", "kind": "thirdParty" } ] }
            """);

        Assert.Equal(2, dataset.ThirdPartyModCount);
    }

    // 書き出した時刻は ISO 8601 の文字列．読めなければ null
    [Theory]
    [InlineData("2026-12-27T13:27:00Z", true)]
    [InlineData("yesterday", false)]
    public void Parse_ExportedAt(string text, bool isReadable)
    {
        var dataset = DatasetReader.Parse($$"""{ "formatVersion": 1, "exportedAtUtc": "{{text}}" }""");

        DateTimeOffset? expected = isReadable ? new DateTimeOffset(2026, 12, 27, 13, 27, 0, TimeSpan.Zero) : null;
        Assert.Equal(expected, dataset.ExportedAtUtc);
    }

    // ゲームの名前が無いときは，フォルダの名前．フォルダも無ければ空
    [Fact]
    public void Parse_GameNameMissing_UsesFolderName()
    {
        const string json = """{ "formatVersion": 1 }""";

        Assert.Equal("MySave", DatasetReader.Parse(json, folderPath: @"C:\x\datasets\MySave").GameName);
        Assert.Equal("", DatasetReader.Parse(json).GameName);
    }

    // ゲームの名前が空や空白だけのときも，フォルダの名前
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Parse_GameNameBlank_UsesFolderName(string name)
    {
        var json = $$"""{ "formatVersion": 1, "game": { "name": "{{name}}" } }""";

        Assert.Equal("MySave", DatasetReader.Parse(json, folderPath: @"C:\x\datasets\MySave").GameName);
    }

    // 読んでいる間も書き出す側がファイルを置き換えられるように，削除の共有を許して開く
    [Fact]
    public void Read_SharesDelete_SoTheFileCanBeReplaced()
    {
        using var temp = new TempFolder();
        var file = temp.File("dataset.json");
        File.WriteAllText(file, """{"formatVersion":1}""");

        // DeleteOnClose で開いている間は，ほかの開き方は FileShare.Delete を付けないと共有違反になる
        using var held = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 4096, FileOptions.DeleteOnClose);

        Assert.Equal(1, DatasetReader.Read(temp.Path).FormatVersion);
    }

    // フォルダか dataset.json が無ければ NotFound
    [Fact]
    public void Read_MissingFolderOrFile_ThrowsNotFound()
    {
        using var temp = new TempFolder();

        var noFolder = Assert.Throws<DatasetException>(() => DatasetReader.Read(temp.File("nothing")));
        var noFile = Assert.Throws<DatasetException>(() => DatasetReader.Read(temp.Path));

        Assert.Equal(DatasetError.NotFound, noFolder.Error);
        Assert.Equal(DatasetError.NotFound, noFile.Error);
    }

    // BOM があってもなくても読める．読んだフォルダを絶対パスで持つ
    [Fact]
    public void Read_AcceptsUtf8WithAndWithoutBom()
    {
        using var temp = new TempFolder();
        foreach (var hasBom in new[] { false, true })
        {
            var folder = temp.File(hasBom ? "bom" : "no-bom");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "dataset.json"), Minimal, new UTF8Encoding(hasBom));

            var dataset = DatasetReader.Read(folder);

            Assert.Equal("G", dataset.GameName);
            Assert.Equal(folder, dataset.FolderPath);
        }
    }

    // アイコンの場所は，ファイルがあるときだけ返す
    [Fact]
    public void ResolveIconPath_ReturnsExistingFilesOnly()
    {
        using var temp = new TempFolder();
        var icon = PlaceDatasetWithIcon(temp, "a.png");
        var dataset = DatasetReader.Read(temp.Path);

        Assert.Equal(icon, dataset.ResolveIconPath("a.png"));
        Assert.Null(dataset.ResolveIconPath("b.png"));
        Assert.Null(dataset.ResolveIconPath(null));
        Assert.Null(dataset.ResolveIconPath(""));
        Assert.Null(DatasetReader.Parse(Minimal).ResolveIconPath("a.png"));
    }

    // 区切りや「..」などを含む名前は，指す先にファイルがあっても返さない
    [Theory]
    [InlineData("..\\secret.png")]
    [InlineData("../secret.png")]
    [InlineData("sub/a.png")]
    [InlineData("sub\\a.png")]
    [InlineData("C:\\Windows\\win.ini")]
    [InlineData("..")]
    [InlineData(".")]
    public void ResolveIconPath_RejectsNamesThatAreNotPlainFileNames(string icon)
    {
        using var temp = new TempFolder();
        Directory.CreateDirectory(temp.File(@"icons\sub"));
        File.WriteAllBytes(temp.File("secret.png"), []);
        File.WriteAllBytes(temp.File(@"icons\sub\a.png"), []);
        File.WriteAllText(temp.File("dataset.json"), Minimal);

        Assert.Null(DatasetReader.Read(temp.Path).ResolveIconPath(icon));
    }

    // 書き手（MOD が使う）の出力を読むと，入れた値がそのまま戻る
    [Fact]
    public void WriterOutput_IsReadBack()
    {
        var dto = new DatasetDto { ExportedAtUtc = "2026-12-27T13:27:00Z", GameName = "往復", GameVersion = "0.8.9" };
        dto.Languages.Add("ja-JP");
        dto.Languages.Add("en-US");
        dto.Mods.Add(new ModDto { Id = "m1", DisplayName = "Mod One", Version = "1.0.0", Kind = DatasetFields.ModKindCore });
        dto.Mods.Add(new ModDto { Id = "m2", DisplayName = "Mod \"Two\"", Version = "2.0.0", Kind = DatasetFields.ModKindThirdParty });

        var ore = new ProductDto { Id = "P1", Kind = DatasetFields.ProductKindLoose, Mod = "m1", Icon = "P1.png" };
        ore.Names["ja-JP"] = "製品一";
        ore.Names["en-US"] = "Product one";
        var force = new ProductDto { Id = "P2", Kind = DatasetFields.ProductKindVirtual, Mod = "m2", Icon = null };
        force.Names["ja-JP"] = "製品二";
        dto.Products.Add(ore);
        dto.Products.Add(force);

        var building = new BuildingDto { Id = "B", Mod = "m2", Icon = "B.png", IsUnlocked = true, Workers = 7 };
        building.Names["ja-JP"] = "建物";
        building.Names["en-US"] = "Building";
        var disposal = new RecipeDto
        {
            Id = "R1", IsUnlocked = false, DurationTicks = 200, DestroyReason = DatasetFields.DestroyReasonDumpedOnTerrain,
            ElectricityKw = 40m, GeneratedKw = 0m,
        };
        disposal.Names["ja-JP"] = "レシピ";
        disposal.Inputs.Add(new RecipeItemDto { Product = "P2", Quantity = 500m, IsRate = true });
        disposal.Outputs.Add(new RecipeItemDto { Product = "P1", Quantity = null });
        var plain = new RecipeDto { Id = "R2", IsUnlocked = true, DurationTicks = 300, DestroyReason = "General", ElectricityKw = 0m, GeneratedKw = 12.5m };
        plain.Inputs.Add(new RecipeItemDto { Product = "P1", Quantity = 2.5m });
        plain.Outputs.Add(new RecipeItemDto { Product = "P2", Quantity = 4m });
        building.Recipes.Add(disposal);
        building.Recipes.Add(plain);
        dto.Buildings.Add(building);

        var dataset = DatasetReader.Parse(DatasetJsonWriter.Write(dto));

        Assert.Empty(dataset.Warnings);
        Assert.Equal(dto.FormatVersion, dataset.FormatVersion);
        Assert.Equal(new DateTimeOffset(2026, 12, 27, 13, 27, 0, TimeSpan.Zero), dataset.ExportedAtUtc);
        Assert.Equal("往復", dataset.GameName);
        Assert.Equal("0.8.9", dataset.GameVersion);
        Assert.Equal(["ja-JP", "en-US"], dataset.Languages);
        Assert.Equal(
            [new ModInfo("m1", "Mod One", "1.0.0", ModKind.Core), new ModInfo("m2", "Mod \"Two\"", "2.0.0", ModKind.ThirdParty)],
            dataset.Mods);

        Assert.Equal(2, dataset.Products.Length);
        AssertProduct(ore, ProductKind.Loose, dataset.Products[0]);
        AssertProduct(force, ProductKind.Virtual, dataset.Products[1]);

        var actual = Assert.Single(dataset.Buildings);
        Assert.Equal("B", actual.Id);
        Assert.Equal(building.Names, actual.Names.ByLanguage);
        Assert.Equal("m2", actual.ModId);
        Assert.Equal("B.png", actual.Icon);
        Assert.True(actual.IsUnlocked);
        Assert.Equal(7, actual.Workers);
        Assert.Equal(2, actual.Recipes.Length);
        AssertRecipe(disposal, actual.Recipes[0]);
        AssertRecipe(plain, actual.Recipes[1]);
    }

    // ID が空文字のもの（入出力は製品の ID が空文字のもの）も，「無い」と同じく読み飛ばす
    [Fact]
    public void Parse_EmptyIdOrProduct_IsSkippedWithWarning()
    {
        var dataset = DatasetReader.Parse("""
            { "formatVersion": 1,
              "mods": [ { "id": "" } ],
              "products": [ { "id": "" } ],
              "buildings": [
                { "id": "" },
                { "id": "B", "recipes": [
                  { "id": "", "durationTicks": 100 },
                  { "id": "R", "durationTicks": 100, "inputs": [ { "product": "" } ], "outputs": [ { "product": "" } ] } ] } ] }
            """);

        Assert.Empty(dataset.Mods);
        Assert.Empty(dataset.Products);
        var recipe = Assert.Single(Assert.Single(dataset.Buildings).Recipes);
        Assert.Empty(recipe.Inputs);
        Assert.Empty(recipe.Outputs);
        Assert.Equal(6, dataset.Warnings.Length);
    }

    // names の中の，文字列でない値は無視する（names そのものがオブジェクトでなければ，名前は空）
    [Fact]
    public void Parse_NonStringNames_AreIgnored()
    {
        var dataset = DatasetReader.Parse("""
            { "formatVersion": 1, "products": [
              { "id": "P", "names": { "ja-JP": 1, "en-US": "Iron", "fr-FR": null } },
              { "id": "Q", "names": "Iron" } ] }
            """);

        Assert.Equal(["en-US"], dataset.Products[0].Names.ByLanguage.Keys);
        Assert.Empty(dataset.Products[1].Names.ByLanguage);
        Assert.Empty(dataset.Warnings);
    }

    // 片方だけのサロゲートの \u 書きは文字にできないので，壊れたデータとして扱う（ほかの例外で落ちない）
    [Theory]
    [InlineData("""{ "formatVersion": 1, "game": { "name": "\uD800" } }""")]
    [InlineData("""{ "formatVersion": 1, "products": [ { "id": "\uDC00" } ] }""")]
    public void Parse_LoneSurrogate_ThrowsBroken(string json)
    {
        var exception = Assert.Throws<DatasetException>(() => DatasetReader.Parse(json));
        Assert.Equal(DatasetError.Broken, exception.Error);
    }

    // 建物 SampleTarget の buildCost だけを変えるデータ．もう 1 つの建物 SampleOther は，いつも正しい
    private static Dataset ParseWithBuildCost(string buildCostProperty) => DatasetReader.Parse($$"""
        { "formatVersion": 1, "products": [ { "id": "P" }, { "id": "Q" } ],
          "buildings": [ { "id": "SampleTarget"{{buildCostProperty}} },
                         { "id": "SampleOther", "buildCost": [ { "product": "Q", "quantity": 2 } ] } ] }
        """);

    // buildCost が無ければ不明（古い MOD のデータ）．警告は出さない
    [Fact]
    public void Parse_NoBuildCost_IsUnknown()
    {
        var dataset = ParseWithBuildCost("");

        Assert.Null(dataset.FindBuilding("SampleTarget")!.BuildCost);
        Assert.Empty(dataset.Warnings);
    }

    // 空の配列は「ただで建つ」で，不明とは別
    [Fact]
    public void Parse_EmptyBuildCost_IsEmpty()
    {
        var dataset = ParseWithBuildCost(""", "buildCost": []""");

        var cost = dataset.FindBuilding("SampleTarget")!.BuildCost;
        Assert.NotNull(cost);
        Assert.Empty(cost.Value);
        Assert.Empty(dataset.Warnings);
    }

    // 資材は，書いてある順に読む．個数は long の範囲
    [Fact]
    public void Parse_BuildCost_ReadsItems()
    {
        var dataset = ParseWithBuildCost(
            """, "buildCost": [ { "product": "Q", "quantity": 3000000000 }, { "product": "P", "quantity": 1, "future": true } ]""");

        var cost = dataset.FindBuilding("SampleTarget")!.BuildCost;
        Assert.NotNull(cost);
        Assert.Equal([new BuildCostItem("Q", 3_000_000_000), new BuildCostItem("P", 1)], cost.Value);
        Assert.Empty(dataset.Warnings);
    }

    // 1 件でもおかしければ，その建物のコストは丸ごと不明にして，警告を 1 件残す．ほかの建物はそのまま
    [Theory]
    [InlineData("""{ "product": "Nope", "quantity": 1 }""")]
    [InlineData("""{ "product": "Q", "quantity": 0 }""")]
    [InlineData("""{ "product": "Q", "quantity": -1 }""")]
    [InlineData("""{ "product": "Q", "quantity": 1.5 }""")]
    [InlineData("""{ "product": "Q", "quantity": "5" }""")]
    [InlineData("""{ "product": "Q", "quantity": null }""")]
    [InlineData("""{ "product": "Q", "quantity": 9223372036854775808 }""")]
    [InlineData("""{ "product": "Q" }""")]
    [InlineData("""{ "quantity": 1 }""")]
    [InlineData("""{ "product": "", "quantity": 1 }""")]
    [InlineData("""{ "product": 5, "quantity": 1 }""")]
    [InlineData("""{ "product": "P", "quantity": 1 }""")]     // 1 件目と同じ製品
    [InlineData("1")]
    public void Parse_BadBuildCostItem_MakesTheWholeCostUnknown(string item) =>
        AssertBuildCostIsDropped($$""", "buildCost": [ { "product": "P", "quantity": 40 }, {{item}} ]""");

    // 配列でない値も，不明にして警告する
    [Theory]
    [InlineData("{}")]
    [InlineData("5")]
    [InlineData("\"none\"")]
    [InlineData("null")]
    public void Parse_BuildCostNotArray_IsUnknown(string value) => AssertBuildCostIsDropped($$""", "buildCost": {{value}}""");

    private static void AssertBuildCostIsDropped(string buildCostProperty)
    {
        var dataset = ParseWithBuildCost(buildCostProperty);

        Assert.Null(dataset.FindBuilding("SampleTarget")!.BuildCost);
        Assert.Contains("SampleTarget", Assert.Single(dataset.Warnings));
        Assert.Equal([new BuildCostItem("Q", 2)], dataset.FindBuilding("SampleOther")!.BuildCost!.Value);
    }

    // 「:」を含む名前は返さない（代替データストリームの書き方は，ファイルがあると見なされる）
    [Fact]
    public void ResolveIconPath_RejectsColonEvenIfTheFileExists()
    {
        using var temp = new TempFolder();
        var icon = PlaceDatasetWithIcon(temp, "a.png");

        Assert.True(File.Exists(icon + "::$DATA"));   // 前提: この書き方でも「ある」になる
        Assert.Null(DatasetReader.Read(temp.Path).ResolveIconPath("a.png::$DATA"));
    }

    // 最小の dataset.json と，icons の中の空のファイルを置き，そのファイルの場所を返す
    private static string PlaceDatasetWithIcon(TempFolder temp, string iconName)
    {
        File.WriteAllText(temp.File("dataset.json"), Minimal);
        Directory.CreateDirectory(temp.File("icons"));
        var icon = Path.Combine(temp.Path, "icons", iconName);
        File.WriteAllBytes(icon, []);
        return icon;
    }

    private static void AssertFull(Dataset dataset)
    {
        Assert.Equal(1, dataset.FormatVersion);
        Assert.Equal(new DateTimeOffset(2026, 12, 27, 13, 27, 0, TimeSpan.Zero), dataset.ExportedAtUtc);
        Assert.Equal("G", dataset.GameName);
        Assert.Equal("0.8.9", dataset.GameVersion);
        Assert.Equal(["ja-JP", "en-US"], dataset.Languages);
        Assert.Equal(new ModInfo("m1", "Mod One", "1.2.0", ModKind.ThirdParty), Assert.Single(dataset.Mods));

        var product = Assert.Single(dataset.Products);
        Assert.Equal("P1", product.Id);
        Assert.Equal(ProductKind.Countable, product.Kind);
        Assert.Equal("m1", product.ModId);
        Assert.Equal("P1.png", product.Icon);
        Assert.Equal("製品一", product.Names.Resolve("ja-JP", "P1"));

        var building = Assert.Single(dataset.Buildings);
        Assert.Equal("B1", building.Id);
        Assert.True(building.IsUnlocked);
        Assert.Equal(8, building.Workers);
        Assert.Equal("B1.png", building.Icon);

        var recipe = Assert.Single(building.Recipes);
        Assert.Equal("R1", recipe.Id);
        Assert.False(recipe.IsUnlocked);
        Assert.Equal(200, recipe.DurationTicks);
        Assert.True(recipe.IsDisposal);
        Assert.Equal((Rational)40, recipe.ElectricityKw);
        Assert.Equal(new Rational(5, 2), recipe.GeneratedKw);
        Assert.Equal("レシピ一", recipe.Names.Resolve("en-US", "R1"));
        Assert.Equal([new RecipeItem("P1", 10, false), new RecipeItem("P2", 500, true)], recipe.Inputs);
        Assert.Equal([new RecipeItem("P3", new Rational(1, 2), false)], recipe.Outputs);

        Assert.Same(product, dataset.FindProduct("P1"));
        Assert.Same(building, dataset.FindBuilding("B1"));
        Assert.Same(recipe, building.FindRecipe("R1"));
        Assert.Null(dataset.FindProduct("none"));
        Assert.Null(dataset.FindBuilding("none"));
        Assert.Null(building.FindRecipe("none"));
    }

    // 集落の項目が全部そろったデータ．製品・名前・数はすべて架空
    private const string FullSettlement = """
        { "formatVersion": 1,
          "products": [ { "id": "Water" }, { "id": "Sewage" }, { "id": "Grain" }, { "id": "Tonic" }, { "id": "Trash" } ],
          "settlement": {
            "needs": [
              { "id": "NFood", "names": { "ja-JP": "食事" }, "kind": "food", "unity": 1.5, "consumptionMultiplier": 0.8, "unityMultiplier": 2 },
              { "id": "NHealth", "kind": "healthcare", "unity": 0.5 },
              { "id": "NWater", "kind": "other", "consumptionMultiplier": 1.25 } ],
            "foodCategories": [ { "id": "Staple", "names": { "ja-JP": "主食" }, "hasHealthBenefit": true } ],
            "foods": [ { "product": "Grain", "category": "Staple", "perHundredPopsPerMonth": 4.2, "unity": 0.5 } ],
            "modules": [ { "id": "WaterPost", "names": { "ja-JP": "給水所" }, "icon": "WaterPost.png", "mod": "m1", "isUnlocked": false, "need": "NWater",
                "input": { "product": "Water", "perPopPerMonth": 0.0576 },
                "output": { "product": "Sewage", "perPopPerMonth": 0.048 },
                "electricityKwPerPop": 0.25 } ],
            "hospitals": [ { "id": "Clinic", "names": { "ja-JP": "診療所" }, "icon": "Clinic.png", "mod": "m1", "isUnlocked": true, "need": "NHealth",
                "supplies": [ "Tonic" ], "perHundredPopsPerMonth": 0.5 } ],
            "housing": [ { "id": "House", "names": { "ja-JP": "住宅" }, "icon": "House.png", "mod": "m1", "isUnlocked": true, "capacity": 80,
                "needsIncreases": [ { "need": "NWater", "percent": 10 } ],
                "unityIncreases": [ { "needs": [ "NWater", "NFood" ], "percent": 25 } ] } ],
            "landfillProduct": "Trash",
            "landfillPerPopPerMonth": 0.03 } }
        """;

    // 集落の項目の中身（body）だけを差し替えたデータを読む．製品と需要と区分は，決まった架空のもの
    private static Dataset ParseSettlement(string body) => DatasetReader.Parse($$"""
        { "formatVersion": 1,
          "products": [ { "id": "Water" }, { "id": "Grain" }, { "id": "Tonic" } ],
          "settlement": { "needs": [ { "id": "N" } ], "foodCategories": [ { "id": "C" } ], {{body}} } }
        """);

    // 集落の情報が無ければ null で，警告も無い
    [Fact]
    public void Parse_NoSettlement_IsNull()
    {
        var dataset = DatasetReader.Parse(Minimal);

        Assert.Null(dataset.Settlement);
        Assert.Empty(dataset.Warnings);
    }

    // 集落の項目がオブジェクトでなければ，情報なしにして警告する
    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("5")]
    public void Parse_SettlementNotObject_IsNullWithWarning(string value)
    {
        var dataset = DatasetReader.Parse($$"""{ "formatVersion": 1, "settlement": {{value}} }""");

        Assert.Null(dataset.Settlement);
        Assert.Single(dataset.Warnings);
    }

    // 全部そろった例は，どの値も読める
    [Fact]
    public void Parse_FullSettlement_ReadsEveryField()
    {
        var dataset = DatasetReader.Parse(FullSettlement);

        Assert.Empty(dataset.Warnings);
        var data = Assert.IsType<SettlementData>(dataset.Settlement);

        Assert.Equal(["NFood", "NHealth", "NWater"], data.Needs.Select(need => need.Id));
        var food = data.Needs[0];
        Assert.Equal("食事", food.Names.Resolve("ja-JP", "NFood"));
        Assert.Equal(PopNeedKind.Food, food.Kind);
        Assert.Equal(new Rational(3, 2), food.Unity);
        Assert.Equal(new Rational(4, 5), food.ConsumptionMultiplier);
        Assert.Equal((Rational)2, food.UnityMultiplier);
        Assert.Equal(PopNeedKind.Healthcare, data.Needs[1].Kind);
        Assert.Equal(PopNeedKind.Other, data.Needs[2].Kind);
        Assert.Equal(new Rational(5, 4), data.Needs[2].ConsumptionMultiplier);

        var category = Assert.Single(data.FoodCategories);
        Assert.Equal("Staple", category.Id);
        Assert.Equal("主食", category.Names.Resolve("ja-JP", "Staple"));
        Assert.True(category.HasHealthBenefit);

        Assert.Equal(new Food("Grain", "Staple", new Rational(21, 5), new Rational(1, 2)), Assert.Single(data.Foods));

        var module = Assert.Single(data.Modules);
        Assert.Equal("WaterPost", module.Id);
        Assert.Equal("給水所", module.Names.Resolve("ja-JP", "WaterPost"));
        Assert.Equal("m1", module.ModId);
        Assert.Equal("WaterPost.png", module.Icon);
        Assert.False(module.IsUnlocked);
        Assert.Equal("NWater", module.NeedId);
        Assert.Equal(new SettlementFlow("Water", new Rational(72, 1250)), module.Input);
        Assert.Equal(new SettlementFlow("Sewage", new Rational(6, 125)), module.Output);
        Assert.Equal(new Rational(1, 4), module.ElectricityKwPerPop);

        var hospital = Assert.Single(data.Hospitals);
        Assert.Equal("Clinic", hospital.Id);
        Assert.Equal("診療所", hospital.Names.Resolve("ja-JP", "Clinic"));
        Assert.Equal("m1", hospital.ModId);
        Assert.Equal("Clinic.png", hospital.Icon);
        Assert.True(hospital.IsUnlocked);
        Assert.Equal("NHealth", hospital.NeedId);
        Assert.Equal(["Tonic"], hospital.SupplyProductIds);
        Assert.Equal(new Rational(1, 2), hospital.PerHundredPopsPerMonth);

        var house = Assert.Single(data.Housing);
        Assert.Equal("House", house.Id);
        Assert.Equal("住宅", house.Names.Resolve("ja-JP", "House"));
        Assert.Equal("m1", house.ModId);
        Assert.Equal("House.png", house.Icon);
        Assert.True(house.IsUnlocked);
        Assert.Equal(80, house.Capacity);
        Assert.Equal([new NeedIncrease("NWater", 10)], house.NeedsIncreases);
        var unity = Assert.Single(house.UnityIncreases);
        Assert.Equal(["NWater", "NFood"], unity.NeedIds);
        Assert.Equal((Rational)25, unity.Percent);

        Assert.Equal("Trash", data.LandfillProductId);
        Assert.Equal(new Rational(3, 100), data.LandfillPerPopPerMonth);
    }

    // 空のオブジェクトと，配列でない値は，空として読む（警告なし）
    [Theory]
    [InlineData("{}")]
    [InlineData("""{ "needs": 5, "foodCategories": {}, "foods": "x", "modules": null, "hospitals": true, "housing": 0 }""")]
    public void Parse_SettlementMissingArrays_AreEmpty(string settlement)
    {
        var dataset = DatasetReader.Parse($$"""{ "formatVersion": 1, "settlement": {{settlement}} }""");

        Assert.Empty(dataset.Warnings);
        var data = Assert.IsType<SettlementData>(dataset.Settlement);
        Assert.Empty(data.Needs);
        Assert.Empty(data.FoodCategories);
        Assert.Empty(data.Foods);
        Assert.Empty(data.Modules);
        Assert.Empty(data.Hospitals);
        Assert.Empty(data.Housing);
        Assert.Null(data.LandfillProductId);
        Assert.Null(data.LandfillPerPopPerMonth);
    }

    // 需要: ID の無いものと 2 つ目の同じ ID は読み飛ばす．知らない kind は Other，倍率の欠けは 1
    [Fact]
    public void Parse_PopNeeds_SkipBadAndUseDefaults()
    {
        var dataset = DatasetReader.Parse("""
            { "formatVersion": 1, "settlement": { "needs": [
              { "kind": "food" }, { "id": "" }, { "id": "A", "kind": "weird" }, { "id": "A", "kind": "food" }, { "id": "B" } ] } }
            """);

        var needs = dataset.Settlement!.Needs;
        Assert.Equal(["A", "B"], needs.Select(need => need.Id));
        Assert.All(needs, need =>
        {
            Assert.Equal(PopNeedKind.Other, need.Kind);
            Assert.Equal(Rational.Zero, need.Unity);
            Assert.Equal(Rational.One, need.ConsumptionMultiplier);
            Assert.Equal(Rational.One, need.UnityMultiplier);
        });
        Assert.Equal(3, dataset.Warnings.Length);
    }

    // 倍率が負か数でなければ，1 にして警告する（需要は残す）．0 はそのまま使う
    [Theory]
    [InlineData("-0.5", 1, 1)]
    [InlineData("\"2\"", 1, 1)]
    [InlineData("0", 0, 0)]
    public void Parse_PopNeedMultiplier_BadValues(string value, int expected, int expectedWarnings)
    {
        var dataset = DatasetReader.Parse($$"""
            { "formatVersion": 1, "settlement": { "needs": [ { "id": "A", "consumptionMultiplier": {{value}} } ] } }
            """);

        Assert.Equal((Rational)expected, Assert.Single(dataset.Settlement!.Needs).ConsumptionMultiplier);
        Assert.Equal(expectedWarnings, dataset.Warnings.Length);
    }

    // 区分: ID の無いものと 2 つ目の同じ ID は読み飛ばす
    [Fact]
    public void Parse_FoodCategories_SkipBad()
    {
        var dataset = DatasetReader.Parse("""
            { "formatVersion": 1, "settlement": { "foodCategories": [ {}, { "id": "A" }, { "id": "A" } ] } }
            """);

        var category = Assert.Single(dataset.Settlement!.FoodCategories);
        Assert.False(category.HasHealthBenefit);
        Assert.Equal(2, dataset.Warnings.Length);
    }

    // 食料: おかしいものは 1 件につき警告 1 件で読み飛ばし，ほかは残る
    [Theory]
    [InlineData("""{ "category": "C", "perHundredPopsPerMonth": 1 }""")]
    [InlineData("""{ "product": "Nothing", "category": "C", "perHundredPopsPerMonth": 1 }""")]
    [InlineData("""{ "product": "Water", "category": "Nothing", "perHundredPopsPerMonth": 1 }""")]
    [InlineData("""{ "product": "Water", "perHundredPopsPerMonth": 1 }""")]
    [InlineData("""{ "product": "Water", "category": "C" }""")]
    [InlineData("""{ "product": "Water", "category": "C", "perHundredPopsPerMonth": -1 }""")]
    [InlineData("""{ "product": "Water", "category": "C", "perHundredPopsPerMonth": "1" }""")]
    [InlineData("""{ "product": "Water", "category": "C", "perHundredPopsPerMonth": 1e400 }""")]
    [InlineData("""{ "product": "Grain", "category": "C", "perHundredPopsPerMonth": 9 }""")]
    [InlineData("5")]
    public void Parse_BadFood_IsSkippedWithWarning(string bad)
    {
        var dataset = ParseSettlement($$"""
            "foods": [ { "product": "Grain", "category": "C", "perHundredPopsPerMonth": 2 }, {{bad}} ]
            """);

        Assert.Equal(new Food("Grain", "C", 2, 0), Assert.Single(dataset.Settlement!.Foods));
        Assert.Single(dataset.Warnings);
    }

    // 施設: おかしいものは 1 件につき警告 1 件で読み飛ばし，ほかは残る
    [Theory]
    [InlineData("""{ "need": "N", "electricityKwPerPop": 1 }""")]
    [InlineData("""{ "id": "Bad", "electricityKwPerPop": 1 }""")]
    [InlineData("""{ "id": "Bad", "need": "Nothing", "electricityKwPerPop": 1 }""")]
    [InlineData("""{ "id": "Bad", "need": "N" }""")]
    [InlineData("""{ "id": "Bad", "need": "N", "electricityKwPerPop": 0 }""")]
    [InlineData("""{ "id": "Bad", "need": "N", "input": { "product": "Water", "perPopPerMonth": 0 } }""")]
    [InlineData("""{ "id": "Bad", "need": "N", "input": { "product": "Water", "perPopPerMonth": -1 }, "electricityKwPerPop": 1 }""")]
    [InlineData("""{ "id": "Bad", "need": "N", "input": { "product": "Water" }, "electricityKwPerPop": 1 }""")]
    [InlineData("""{ "id": "Bad", "need": "N", "input": { "product": "Nothing", "perPopPerMonth": 1 }, "electricityKwPerPop": 1 }""")]
    [InlineData("""{ "id": "Bad", "need": "N", "input": 5, "electricityKwPerPop": 1 }""")]
    [InlineData("""{ "id": "Bad", "need": "N", "input": { "product": "Water", "perPopPerMonth": 1 }, "electricityKwPerPop": -1 }""")]
    [InlineData("""{ "id": "Bad", "need": "N", "input": { "product": "Water", "perPopPerMonth": 1 }, "electricityKwPerPop": "1" }""")]
    [InlineData("""{ "id": "Ok", "need": "N", "electricityKwPerPop": 9 }""")]
    public void Parse_BadModule_IsSkippedWithWarning(string bad)
    {
        var dataset = ParseSettlement($$"""
            "modules": [ { "id": "Ok", "need": "N", "electricityKwPerPop": 2 }, {{bad}} ]
            """);

        var module = Assert.Single(dataset.Settlement!.Modules);
        Assert.Equal("Ok", module.Id);
        Assert.Null(module.Input);
        Assert.Null(module.Output);
        Assert.Null(module.IsUnlocked);
        Assert.Equal((Rational)2, module.ElectricityKwPerPop);
        Assert.Single(dataset.Warnings);
    }

    // 出す製品だけがおかしい施設は，出す製品なしで残す
    [Theory]
    [InlineData("""{ "product": "Nothing", "perPopPerMonth": 1 }""")]
    [InlineData("""{ "product": "Water", "perPopPerMonth": -1 }""")]
    [InlineData("""{ "product": "Water" }""")]
    [InlineData("""{ "perPopPerMonth": 1 }""")]
    [InlineData("5")]
    public void Parse_BadModuleOutput_KeepsModuleWithoutOutput(string output)
    {
        var dataset = ParseSettlement($$"""
            "modules": [ { "id": "M", "need": "N", "input": { "product": "Water", "perPopPerMonth": 1 }, "output": {{output}} } ]
            """);

        var module = Assert.Single(dataset.Settlement!.Modules);
        Assert.Equal(new SettlementFlow("Water", 1), module.Input);
        Assert.Null(module.Output);
        Assert.Equal(Rational.Zero, module.ElectricityKwPerPop);
        Assert.Single(dataset.Warnings);
    }

    // 病院: おかしいものは 1 件につき警告 1 件で読み飛ばし，ほかは残る
    [Theory]
    [InlineData("""{ "need": "N", "supplies": [ "Tonic" ], "perHundredPopsPerMonth": 1 }""")]
    [InlineData("""{ "id": "Bad", "need": "Nothing", "supplies": [ "Tonic" ], "perHundredPopsPerMonth": 1 }""")]
    [InlineData("""{ "id": "Bad", "need": "N", "supplies": [ "Nothing", 5 ], "perHundredPopsPerMonth": 1 }""")]
    [InlineData("""{ "id": "Bad", "need": "N", "supplies": [], "perHundredPopsPerMonth": 1 }""")]
    [InlineData("""{ "id": "Bad", "need": "N", "perHundredPopsPerMonth": 1 }""")]
    [InlineData("""{ "id": "Bad", "need": "N", "supplies": [ "Tonic" ] }""")]
    [InlineData("""{ "id": "Bad", "need": "N", "supplies": [ "Tonic" ], "perHundredPopsPerMonth": -1 }""")]
    [InlineData("""{ "id": "Ok", "need": "N", "supplies": [ "Water" ], "perHundredPopsPerMonth": 9 }""")]
    public void Parse_BadHospital_IsSkippedWithWarning(string bad)
    {
        var dataset = ParseSettlement($$"""
            "hospitals": [ { "id": "Ok", "need": "N", "supplies": [ "Tonic" ], "perHundredPopsPerMonth": 1 }, {{bad}} ]
            """);

        var hospital = Assert.Single(dataset.Settlement!.Hospitals);
        Assert.Equal("Ok", hospital.Id);
        Assert.Equal((Rational)1, hospital.PerHundredPopsPerMonth);
        Assert.Single(dataset.Warnings);
    }

    // 病院の医療品は，製品の一覧に無いものだけを外す（警告は 1 件）
    [Fact]
    public void Parse_HospitalUnknownSupplies_AreRemoved()
    {
        var dataset = ParseSettlement("""
            "hospitals": [ { "id": "H", "need": "N", "supplies": [ "Nothing", "Tonic", "", "Water" ], "perHundredPopsPerMonth": 1 } ]
            """);

        Assert.Equal(["Tonic", "Water"], Assert.Single(dataset.Settlement!.Hospitals).SupplyProductIds);
        Assert.Single(dataset.Warnings);
    }

    // 住宅: ID の無いものと 2 つ目の同じ ID は読み飛ばす．収容人数が無い・負・整数でないものは 0
    [Fact]
    public void Parse_Housing_SkipBadAndDefaultCapacity()
    {
        var dataset = ParseSettlement("""
            "housing": [ {}, { "id": "A" }, { "id": "A", "capacity": 5 }, { "id": "B", "capacity": -1 }, { "id": "C", "capacity": 1.5 } ]
            """);

        var housing = dataset.Settlement!.Housing;
        Assert.Equal(["A", "B", "C"], housing.Select(house => house.Id));
        Assert.All(housing, house =>
        {
            Assert.Equal(0, house.Capacity);
            Assert.Empty(house.NeedsIncreases);
            Assert.Empty(house.UnityIncreases);
        });
        Assert.Equal(2, dataset.Warnings.Length);
    }

    // 住宅の増加率は，おかしい行だけを外す（住宅は残す．警告は住宅につき 1 件）
    [Fact]
    public void Parse_HousingBadIncreases_AreRemoved()
    {
        var dataset = ParseSettlement("""
            "housing": [ { "id": "H", "capacity": 10,
              "needsIncreases": [ { "need": "Nothing", "percent": 5 }, { "need": "N", "percent": 10 }, { "need": "N", "percent": -1 }, { "need": "N" }, { "percent": 1 } ],
              "unityIncreases": [ { "needs": [ "Nothing" ], "percent": 5 }, { "needs": [ "Nothing", "N" ], "percent": 20 }, { "needs": [ "N" ], "percent": "1" },
                { "needs": [ 1, "N" ], "percent": 30 }, { "needs": [], "percent": 40 }, { "needs": [ "N" ], "percent": 50 } ] } ]
            """);

        var house = Assert.Single(dataset.Settlement!.Housing);
        Assert.Equal(10, house.Capacity);
        Assert.Equal([new NeedIncrease("N", 10)], house.NeedsIncreases);
        var unity = Assert.Single(house.UnityIncreases);
        // 挙げた需要の 1 つでも使えない行は，丸ごと外す（需要だけを外すと，条件がゆるくなる）
        Assert.Equal(["N"], unity.NeedIds);
        Assert.Equal((Rational)50, unity.Percent);
        Assert.Single(dataset.Warnings);
    }

    // ごみの製品が一覧に無ければ null にして警告する．量はそのまま読む
    [Fact]
    public void Parse_UnknownLandfillProduct_IsNull()
    {
        var dataset = ParseSettlement("""
            "landfillProduct": "Nothing", "landfillPerPopPerMonth": 0.5
            """);

        Assert.Null(dataset.Settlement!.LandfillProductId);
        Assert.Equal(new Rational(1, 2), dataset.Settlement.LandfillPerPopPerMonth);
        Assert.Single(dataset.Warnings);
    }

    // ごみの量が負か数でなければ null にして警告する
    [Theory]
    [InlineData("-1")]
    [InlineData("\"1\"")]
    public void Parse_BadLandfillAmount_IsNull(string value)
    {
        var dataset = ParseSettlement($$"""
            "landfillProduct": "Water", "landfillPerPopPerMonth": {{value}}
            """);

        Assert.Equal("Water", dataset.Settlement!.LandfillProductId);
        Assert.Null(dataset.Settlement.LandfillPerPopPerMonth);
        Assert.Single(dataset.Warnings);
    }

    // 人口の項目が無いか null（古い書き出し）なら，警告なしで null
    [Theory]
    [InlineData("")]
    [InlineData(""" , "currentPopulation": null """)]
    public void Parse_NoCurrentPopulation_IsNullWithoutWarning(string property)
    {
        var dataset = ParseSettlement($$"""
            "landfillProduct": "Water"{{property}}
            """);

        Assert.Null(dataset.Settlement!.CurrentPopulation);
        Assert.Empty(dataset.Warnings);
    }

    // 0 以上の整数は，そのまま読む．上限を超える値は，上限にする
    [Theory]
    [InlineData("0", 0L)]
    [InlineData("1234", 1234L)]
    [InlineData("1000000000", 1_000_000_000L)]
    [InlineData("1000000001", 1_000_000_000L)]
    [InlineData("99999999999999999999", 1_000_000_000L)]
    public void Parse_CurrentPopulation(string value, long expected)
    {
        var dataset = ParseSettlement($$"""
            "currentPopulation": {{value}}
            """);

        Assert.Equal(expected, dataset.Settlement!.CurrentPopulation);
        Assert.Empty(dataset.Warnings);
    }

    // 負・小数・数でない値・数として読めない桁外れは，null にして警告を 1 つ．ほかは読み続ける
    [Theory]
    [InlineData("-1")]
    [InlineData("12.5")]
    [InlineData("\"12\"")]
    [InlineData("true")]
    [InlineData("1e400")]
    public void Parse_BadCurrentPopulation_IsNullWithWarning(string value)
    {
        var dataset = ParseSettlement($$"""
            "currentPopulation": {{value}}, "landfillProduct": "Water"
            """);

        Assert.Null(dataset.Settlement!.CurrentPopulation);
        Assert.Equal("Water", dataset.Settlement.LandfillProductId);
        Assert.Single(dataset.Warnings);
    }

    private static void AssertProduct(ProductDto expected, ProductKind expectedKind, Product actual)
    {
        Assert.Equal(expected.Id, actual.Id);
        Assert.Equal(expected.Names, actual.Names.ByLanguage);
        Assert.Equal(expectedKind, actual.Kind);
        Assert.Equal(expected.Mod, actual.ModId);
        Assert.Equal(expected.Icon, actual.Icon);
    }

    private static void AssertRecipe(RecipeDto expected, Recipe actual)
    {
        Assert.Equal(expected.Id, actual.Id);
        Assert.Equal(expected.Names, actual.Names.ByLanguage);
        Assert.Equal(expected.IsUnlocked, actual.IsUnlocked);
        Assert.Equal(expected.DurationTicks, actual.DurationTicks);
        Assert.Equal(expected.DestroyReason, actual.DestroyReason);
        Assert.Equal(Rational.FromDecimal(expected.ElectricityKw), actual.ElectricityKw);
        Assert.Equal(Rational.FromDecimal(expected.GeneratedKw), actual.GeneratedKw);
        Assert.Equal(expected.Inputs.Select(ToItem), actual.Inputs);
        Assert.Equal(expected.Outputs.Select(ToItem), actual.Outputs);
    }

    private static RecipeItem ToItem(RecipeItemDto item) =>
        new(item.Product, item.Quantity is { } quantity ? Rational.FromDecimal(quantity) : null, item.IsRate);
}
