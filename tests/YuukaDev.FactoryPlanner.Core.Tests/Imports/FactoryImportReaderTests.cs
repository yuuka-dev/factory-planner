namespace YuukaDev.FactoryPlanner.Core.Tests;

public class FactoryImportReaderTests
{
    private const string Boxes = """
        [
          { "buildingId": "Sample_Furnace", "recipeId": "Sample_Smelt", "count": 4 },
          { "buildingId": "Sample_Press", "recipeId": "Sample_Shape", "count": 1 }
        ]
        """;

    private const string Links = """[ { "from": 0, "to": 1, "productId": "Sample_Bar" } ]""";

    // 引数の文字列は，そのまま JSON に入れる（壊れた値を作れるように）．null なら，その項目を書かない
    private static string Json(string? formatVersion = "1", string? createdAtUtc = "\"2027-01-02T12:34:56Z\"",
        string? boxes = Boxes, string? links = Links, string? report = null)
    {
        var properties = new[]
        {
            ("formatVersion", formatVersion), ("createdAtUtc", createdAtUtc), ("boxes", boxes), ("links", links),
            ("report", report),
        };
        return "{" + string.Join(",", properties
            .Where(property => property.Item2 is not null)
            .Select(property => $"\"{property.Item1}\": {property.Item2}")) + "}";
    }

    private static FactoryImportError ReasonOf(string json) =>
        Assert.Throws<FactoryImportException>(() => FactoryImportReader.Read(json)).Reason;

    // 正しいファイルは，中身がそのまま読める
    [Fact]
    public void Read_ValidFile()
    {
        var import = FactoryImportReader.Read(Json(report: """
            {
              "machinesWithoutRecipe": 2,
              "machinesWithSeveralRecipes": 1,
              "otherBuildings": [ { "id": "Sample_Reactor", "count": 3 } ],
              "truncated": true
            }
            """));

        Assert.Equal(new DateTime(2027, 1, 2, 12, 34, 56, DateTimeKind.Utc), import.CreatedAtUtc);
        Assert.Equal(DateTimeKind.Utc, import.CreatedAtUtc.Kind);
        Assert.Equal([new ImportBox("Sample_Furnace", "Sample_Smelt", 4), new ImportBox("Sample_Press", "Sample_Shape", 1)],
            import.Boxes);
        Assert.Equal([new ImportLink(0, 1, "Sample_Bar")], import.Links);
        Assert.Equal(2, import.Report.MachinesWithoutRecipe);
        Assert.Equal(1, import.Report.MachinesWithSeveralRecipes);
        Assert.Equal([new ImportOtherBuilding("Sample_Reactor", 3)], import.Report.OtherBuildings);
        Assert.True(import.Report.Truncated);
    }

    // 版が新しいファイルは TooNew．ほかの項目の形が違っていても，版を先に見る
    [Theory]
    [InlineData("2")]
    [InlineData("3000000000")]
    public void Read_NewerVersion(string version)
    {
        Assert.Equal(FactoryImportError.TooNew, ReasonOf(Json(formatVersion: version)));
        Assert.Equal(FactoryImportError.TooNew, ReasonOf(Json(formatVersion: version, boxes: "{}", createdAtUtc: null)));
    }

    // 版が無い・0・負・整数でない・文字は Invalid
    [Theory]
    [InlineData(null)]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1.5")]
    [InlineData("\"1\"")]
    [InlineData("null")]
    public void Read_BadVersion(string? version) =>
        Assert.Equal(FactoryImportError.Invalid, ReasonOf(Json(formatVersion: version)));

    // JSON として壊れている（途中で切れている，空，根がオブジェクトでない）
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{\"formatVersion\": 1, \"createdAtUtc\": \"2027-01-02T12:34:56Z\", \"boxes\": [")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("1")]
    public void Read_BrokenJson(string json) => Assert.Equal(FactoryImportError.Invalid, ReasonOf(json));

    // 片方だけのサロゲートの \u 書きは，文字にするところで失敗する．これも Invalid
    [Fact]
    public void Read_LoneSurrogate() => Assert.Equal(FactoryImportError.Invalid,
        ReasonOf(Json(boxes: """[ { "buildingId": "\ud800", "recipeId": "Sample_Smelt", "count": 1 } ]""", links: "[]")));

    // boxes が無い・配列でない
    [Theory]
    [InlineData(null)]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("\"Sample\"")]
    public void Read_BoxesNotArray(string? boxes) =>
        Assert.Equal(FactoryImportError.Invalid, ReasonOf(Json(boxes: boxes)));

    // 箱の ID が無い・空，台数が 0 以下・小数・無いときは，ファイル全体が Invalid
    [Theory]
    [InlineData("""{ "recipeId": "Sample_Smelt", "count": 1 }""")]
    [InlineData("""{ "buildingId": "", "recipeId": "Sample_Smelt", "count": 1 }""")]
    [InlineData("""{ "buildingId": "Sample_Furnace", "count": 1 }""")]
    [InlineData("""{ "buildingId": "Sample_Furnace", "recipeId": "", "count": 1 }""")]
    [InlineData("""{ "buildingId": "Sample_Furnace", "recipeId": 5, "count": 1 }""")]
    [InlineData("""{ "buildingId": "Sample_Furnace", "recipeId": "Sample_Smelt" }""")]
    [InlineData("""{ "buildingId": "Sample_Furnace", "recipeId": "Sample_Smelt", "count": 0 }""")]
    [InlineData("""{ "buildingId": "Sample_Furnace", "recipeId": "Sample_Smelt", "count": -2 }""")]
    [InlineData("""{ "buildingId": "Sample_Furnace", "recipeId": "Sample_Smelt", "count": 1.5 }""")]
    [InlineData("""{ "buildingId": "Sample_Furnace", "recipeId": "Sample_Smelt", "count": "1" }""")]
    [InlineData("""{ "buildingId": "Sample_Furnace", "recipeId": "Sample_Smelt", "count": 3000000000 }""")]
    [InlineData("\"Sample\"")]
    public void Read_BadBox(string box) =>
        Assert.Equal(FactoryImportError.Invalid, ReasonOf(Json(boxes: $"[{box}]", links: "[]")));

    // 時刻が無い・読めない
    [Theory]
    [InlineData(null)]
    [InlineData("\"\"")]
    [InlineData("\"Sample\"")]
    [InlineData("\"2027-13-02T12:34:56Z\"")]
    [InlineData("1")]
    public void Read_BadCreatedAt(string? createdAtUtc) =>
        Assert.Equal(FactoryImportError.Invalid, ReasonOf(Json(createdAtUtc: createdAtUtc)));

    // 使えない線は，その線だけを落として，読み込みは成功する
    [Theory]
    [InlineData("""{ "from": -1, "to": 1, "productId": "Sample_Bar" }""")]
    [InlineData("""{ "from": 2, "to": 1, "productId": "Sample_Bar" }""")]
    [InlineData("""{ "from": 0, "to": 2, "productId": "Sample_Bar" }""")]
    [InlineData("""{ "from": 0, "to": -1, "productId": "Sample_Bar" }""")]
    [InlineData("""{ "from": 1, "to": 1, "productId": "Sample_Bar" }""")]
    [InlineData("""{ "from": 0, "to": 1, "productId": "" }""")]
    [InlineData("""{ "from": 0, "to": 1 }""")]
    [InlineData("""{ "from": 0.5, "to": 1, "productId": "Sample_Bar" }""")]
    [InlineData("""{ "to": 1, "productId": "Sample_Bar" }""")]
    [InlineData("""{ "from": 0, "productId": "Sample_Bar" }""")]
    [InlineData("5")]
    public void Read_BadLinkIsDropped(string bad)
    {
        var import = FactoryImportReader.Read(
            Json(links: $$"""[ {{bad}}, { "from": 1, "to": 0, "productId": "Sample_Rod" } ]"""));

        Assert.Equal(2, import.Boxes.Length);
        Assert.Equal([new ImportLink(1, 0, "Sample_Rod")], import.Links);
    }

    // links が無い・配列でないときは，線なし
    [Theory]
    [InlineData(null)]
    [InlineData("{}")]
    public void Read_NoLinks(string? links) => Assert.Empty(FactoryImportReader.Read(Json(links: links)).Links);

    // まったく同じ線が 2 本あれば 1 本．製品が違えば別の線
    [Fact]
    public void Read_DuplicateLinks()
    {
        var import = FactoryImportReader.Read(Json(links: """
            [
              { "from": 0, "to": 1, "productId": "Sample_Bar" },
              { "from": 0, "to": 1, "productId": "Sample_Rod" },
              { "from": 0, "to": 1, "productId": "Sample_Bar" }
            ]
            """));

        Assert.Equal([new ImportLink(0, 1, "Sample_Bar"), new ImportLink(0, 1, "Sample_Rod")], import.Links);
    }

    // report が無い・オブジェクトでないときは，全部 0 の報告
    [Theory]
    [InlineData(null)]
    [InlineData("[]")]
    [InlineData("{}")]
    public void Read_NoReport(string? report)
    {
        var import = FactoryImportReader.Read(Json(report: report));

        Assert.Equal(0, import.Report.MachinesWithoutRecipe);
        Assert.Equal(0, import.Report.MachinesWithSeveralRecipes);
        Assert.Empty(import.Report.OtherBuildings);
        Assert.False(import.Report.Truncated);
    }

    // 報告の中の使えない値は，0 か読み飛ばし（読み込みは成功する）
    [Fact]
    public void Read_BadReportValues()
    {
        var import = FactoryImportReader.Read(Json(report: """
            {
              "machinesWithoutRecipe": -1,
              "machinesWithSeveralRecipes": "3",
              "otherBuildings": [ { "id": "", "count": 1 }, { "id": "Sample_Tank", "count": 0 }, 7, { "id": "Sample_Reactor", "count": 2 } ],
              "truncated": "true"
            }
            """));

        Assert.Equal(0, import.Report.MachinesWithoutRecipe);
        Assert.Equal(0, import.Report.MachinesWithSeveralRecipes);
        Assert.Equal([new ImportOtherBuilding("Sample_Reactor", 2)], import.Report.OtherBuildings);
        Assert.False(import.Report.Truncated);
    }

    // 知らない項目は無視する
    [Fact]
    public void Read_IgnoresUnknownProperties()
    {
        var import = FactoryImportReader.Read("""
            {
              "formatVersion": 1,
              "createdAtUtc": "2027-01-02T12:34:56Z",
              "sampleExtra": { "a": 1 },
              "boxes": [ { "buildingId": "Sample_Furnace", "recipeId": "Sample_Smelt", "count": 1, "sampleExtra": true } ],
              "links": []
            }
            """);

        Assert.Equal([new ImportBox("Sample_Furnace", "Sample_Smelt", 1)], import.Boxes);
    }

    // 箱が 0 個のファイルも読める
    [Fact]
    public void Read_EmptyBoxes() =>
        Assert.Empty(FactoryImportReader.Read(Json(boxes: "[]", links: "[]")).Boxes);
}
