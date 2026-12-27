namespace YuukaDev.FactoryPlanner.Core.Tests;

public class PlanFileTests
{
    // 設計書「計画ファイル」の例
    private const string SpecExample = """
        {
          "formatVersion": 1,
          "dataset": { "gameName": "<ゲーム名>" },
          "nodes": [
            { "id": "n1", "kind": "machine", "building": "SmeltingFurnaceT1", "recipe": "IronSmeltingT1Coal", "count": 2, "x": 252, "y": 40 },
            { "id": "n2", "kind": "manual", "title": "鉱山", "inputs": [], "outputs": [ { "product": "Product_IronOre", "perMonth": 60 } ], "x": 16, "y": 74 }
          ],
          "links": [
            { "from": { "node": "n2", "product": "Product_IronOre" }, "to": { "node": "n1", "product": "Product_IronOre" } }
          ],
          "view": { "x": 0, "y": 0, "zoom": 1 }
        }
        """;

    private static PlanFileError ErrorOf(string json) => Assert.Throws<PlanFileException>(() => PlanFile.Deserialize(json)).Error;
    private static string WithNodes(string nodes, string links = "") => $$"""{ "formatVersion": 1, "nodes": [ {{nodes}} ], "links": [ {{links}} ] }""";

    // 設計書の例が読める
    [Fact]
    public void Deserialize_SpecExample()
    {
        var doc = PlanFile.Deserialize(SpecExample);
        Assert.Equal("<ゲーム名>", doc.DatasetGameName);
        Assert.Equal(new PlanView(0, 0, 1), doc.View);
        Assert.Equal(new MachineNode("n1", "SmeltingFurnaceT1", "IronSmeltingT1Coal", 2, 252, 40), doc.Plan.FindNode("n1"));
        var manual = Assert.IsType<ManualNode>(doc.Plan.FindNode("n2"));
        Assert.Equal("鉱山", manual.Title);
        Assert.Empty(manual.Inputs);
        Assert.Equal(new ManualItem("Product_IronOre", 60m), Assert.Single(manual.Outputs));
        Assert.Equal((16d, 74d), (manual.X, manual.Y));
        Assert.Equal(new PlanLink(new PortRef("n2", "Product_IronOre"), new PortRef("n1", "Product_IronOre")), Assert.Single(doc.Plan.Links));
    }

    // 書いて読むと同じ（もう一度書いた文字列が同じ）
    [Fact]
    public void SerializeThenDeserialize_RoundTrips()
    {
        var doc = PlanFile.Deserialize(SpecExample) with { View = new PlanView(12.5, -3, 0.75) };
        var json = PlanFile.Serialize(doc);
        var again = PlanFile.Deserialize(json);
        Assert.Equal(json, PlanFile.Serialize(again));
        Assert.Equal(new PlanView(12.5, -3, 0.75), again.View);
        Assert.Equal(2, again.Plan.Nodes.Count);
    }

    // 書き方: 日本語はそのまま，改行は \n，末尾に改行，小数の量も正確に
    [Fact]
    public void Serialize_Format()
    {
        var (plan, _) = PlanEdits.AddManualNode(Plan.Empty, "鉱山", [], [new ManualItem("Ore", 12.5m)], 0, 0);
        var json = PlanFile.Serialize(new PlanDocument(plan, null, PlanView.Default));
        Assert.Contains("\"鉱山\"", json);
        Assert.Contains("12.5", json);
        Assert.DoesNotContain("\r", json);
        Assert.EndsWith("}\n", json);
        Assert.Contains("\n  \"nodes\"", json);                         // 字下げは 2 文字
        using var parsed = JsonDocument.Parse(json);
        Assert.Equal(JsonValueKind.Null, parsed.RootElement.GetProperty("dataset").GetProperty("gameName").ValueKind);
        Assert.Equal(1, parsed.RootElement.GetProperty("formatVersion").GetInt32());
    }

    // 知らない kind の箱は，中身をそのまま持ち続け，そのまま書き戻す．動かしたら x と y だけが変わる
    [Fact]
    public void UnknownKind_IsPreserved()
    {
        var doc = PlanFile.Deserialize(WithNodes("""{ "id": "g1", "kind": "group", "children": [1, 2, { "a": "b" }], "x": 5, "y": 6, "note": "メモ" }"""));
        var node = Assert.IsType<UnknownNode>(doc.Plan.FindNode("g1"));
        Assert.Equal("group", node.Kind);
        Assert.Equal((5d, 6d), (node.X, node.Y));

        var moved = doc with { Plan = PlanEdits.MoveNodes(doc.Plan, new Dictionary<string, (double, double)> { ["g1"] = (50, 60) }) };
        using var parsed = JsonDocument.Parse(PlanFile.Serialize(moved));
        var written = parsed.RootElement.GetProperty("nodes")[0];
        Assert.Equal("group", written.GetProperty("kind").GetString());
        Assert.Equal("""[1,2,{"a":"b"}]""", JsonSerializer.Serialize(written.GetProperty("children")));
        Assert.Equal("メモ", written.GetProperty("note").GetString());
        Assert.Equal(50, written.GetProperty("x").GetDouble());
        Assert.Equal(60, written.GetProperty("y").GetDouble());
    }

    // 壊れた JSON は開かない
    [Theory]
    [InlineData("")]
    [InlineData("""{ "formatVersion": 1, "nodes": [""")]
    [InlineData("[]")]
    public void Deserialize_BrokenJson(string json) => Assert.Equal(PlanFileError.BrokenJson, ErrorOf(json));

    // 新しすぎる版は開かない
    [Fact]
    public void Deserialize_NewerVersion() => Assert.Equal(PlanFileError.NewerVersion, ErrorOf("""{ "formatVersion": 2, "nodes": [] }"""));

    // 中身がおかしいものは開かない
    [Theory]
    [InlineData("""{ "nodes": [] }""")]                                                                          // 版が無い
    [InlineData("""{ "formatVersion": 0 }""")]
    [InlineData("""{ "formatVersion": "1" }""")]
    [InlineData("""{ "formatVersion": 1, "nodes": [ { "kind": "machine", "building": "B", "recipe": "R", "count": 1 } ] }""")]                       // id が無い
    [InlineData("""{ "formatVersion": 1, "nodes": [ { "id": "n1", "building": "B", "recipe": "R", "count": 1 } ] }""")]                               // kind が無い
    [InlineData("""{ "formatVersion": 1, "nodes": [ { "id": "n1", "kind": "machine", "building": "B", "recipe": "R", "count": 0 } ] }""")]            // 台数が 0
    [InlineData("""{ "formatVersion": 1, "nodes": [ { "id": "n1", "kind": "machine", "building": "B", "recipe": "R", "count": 1.5 } ] }""")]
    [InlineData("""{ "formatVersion": 1, "nodes": [ { "id": "n1", "kind": "machine", "building": "B", "recipe": "R", "count": 3000000000 } ] }""")]   // int に収まらない
    [InlineData("""{ "formatVersion": 1, "nodes": [ { "id": "n1", "kind": "manual", "outputs": [ { "product": "P", "perMonth": 1e400 } ] } ] }""")]     // decimal で表せない
    [InlineData("""{ "formatVersion": 1, "nodes": [ { "id": "n1", "kind": "machine", "recipe": "R", "count": 1 } ] }""")]                             // building が無い
    [InlineData("""{ "formatVersion": 1, "nodes": [ { "id": "n1", "kind": "manual", "outputs": [ { "product": "P", "perMonth": -1 } ] } ] }""")]      // 負の量
    [InlineData("""{ "formatVersion": 1, "nodes": [ { "id": "n1", "kind": "manual", "outputs": [ { "perMonth": 1 } ] } ] }""")]                       // product が無い
    [InlineData("""{ "formatVersion": 1, "nodes": [ { "id": "n1", "kind": "x" }, { "id": "n1", "kind": "x" } ] }""")]                                 // 同じ id
    [InlineData("""{ "formatVersion": 1, "links": [ { "from": { "node": "n1" }, "to": { "node": "n2", "product": "P" } } ] }""")]                     // 線の製品が無い
    public void Deserialize_InvalidContent(string json) => Assert.Equal(PlanFileError.InvalidContent, ErrorOf(json));

    // 無い項目は，既定の値になる
    [Fact]
    public void Deserialize_Defaults()
    {
        var doc = PlanFile.Deserialize("""{ "formatVersion": 1, "nodes": [ { "id": "m", "kind": "manual" }, { "id": "k", "kind": "machine", "building": "B", "recipe": "R", "count": 3 } ], "view": { "zoom": 0 } }""");
        Assert.Null(doc.DatasetGameName);
        Assert.Equal(PlanView.Default, doc.View);
        var manual = Assert.IsType<ManualNode>(doc.Plan.FindNode("m"));
        Assert.Equal("", manual.Title);
        Assert.Empty(manual.Inputs);
        Assert.Empty(manual.Outputs);
        Assert.Equal(new MachineNode("k", "B", "R", 3, 0, 0), doc.Plan.FindNode("k"));
        Assert.Empty(doc.Plan.Links);
    }

    // まったく同じ線は 1 本にする．先の箱が無い線は，消さずに持つ
    [Fact]
    public void Deserialize_Links()
    {
        const string Link = """{ "from": { "node": "a", "product": "P" }, "to": { "node": "b", "product": "P" } }""";
        const string Dangling = """{ "from": { "node": "a", "product": "P" }, "to": { "node": "gone", "product": "P" } }""";
        var doc = PlanFile.Deserialize(WithNodes("""{ "id": "a", "kind": "manual" }, { "id": "b", "kind": "manual" }""", $"{Link}, {Link}, {Dangling}"));
        Assert.Equal(2, doc.Plan.Links.Count);
        Assert.Contains(new PlanLink(new PortRef("a", "P"), new PortRef("gone", "P")), doc.Plan.Links);
        Assert.Contains("gone", PlanFile.Serialize(doc));
    }

    // 保存: BOM なしの UTF-8．上書きできる．一時ファイルを残さない
    [Fact]
    public void Save_WritesUtf8WithoutBom_AndLeavesNoTempFile()
    {
        using var temp = new TempFolder();
        var path = temp.File("a.fplan");
        var doc = PlanFile.Deserialize(SpecExample);

        PlanFile.Save(path, doc);
        PlanFile.Save(path, doc with { DatasetGameName = "二回目" });

        var bytes = File.ReadAllBytes(path);
        Assert.NotEqual(0xEF, bytes[0]);
        Assert.Equal("二回目", PlanFile.Load(path).DatasetGameName);
        Assert.Equal([path], Directory.GetFiles(temp.Path));
    }

    // 保存の途中で失敗しても，元のファイルが残り，一時ファイルも残らない
    [Fact]
    public void Save_WhenReplacingFails_KeepsTheOriginal()
    {
        using var temp = new TempFolder();
        var path = temp.File("a.fplan");
        var doc = PlanFile.Deserialize(SpecExample);
        PlanFile.Save(path, doc);
        var before = File.ReadAllText(path);

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.ThrowsAny<Exception>(() => PlanFile.Save(path, doc with { DatasetGameName = "書けないはず" }));
        }

        Assert.Equal(before, File.ReadAllText(path));
        Assert.Equal([path], Directory.GetFiles(temp.Path));
    }

    // 無いファイルを開く
    [Fact]
    public void Load_MissingFile_Throws()
    {
        using var temp = new TempFolder();
        Assert.Throws<FileNotFoundException>(() => PlanFile.Load(temp.File("none.fplan")));
    }

    // 既定の値にして開くと，保存で中身が消えるもの（型の違う項目，同じ名前の項目）は開かない
    [Theory]
    [InlineData("""{ "formatVersion": 1, "nodes": {} }""")]
    [InlineData("""{ "formatVersion": 1, "links": null }""")]
    [InlineData("""{ "formatVersion": 1, "nodes": [ { "id": "n1", "kind": "manual", "title": 5 } ] }""")]
    [InlineData("""{ "formatVersion": 1, "nodes": [ { "id": "n1", "kind": "manual", "outputs": { "product": "P", "perMonth": 1 } } ] }""")]
    [InlineData("""{ "formatVersion": 1, "nodes": [ { "id": "n1", "kind": "x" } ], "nodes": [] }""")]
    [InlineData("""{ "formatVersion": 1, "nodes": [ { "id": "n1", "kind": "group", "size": 1, "size": 2 } ] }""")]
    public void Deserialize_ContentThatWouldBeLost_IsRejected(string json) => Assert.Equal(PlanFileError.InvalidContent, ErrorOf(json));

    // 知らない kind の箱に，書き戻せない文字（片方だけのサロゲート）があれば，保存のときではなく，開くときに断る
    [Fact]
    public void Deserialize_UnwritableUnknownNode_IsBrokenJson() =>
        Assert.Equal(PlanFileError.BrokenJson, ErrorOf(WithNodes("""{ "id": "g1", "kind": "group", "note": "\uD800" }""")));

    // double に収まらない数（1e400 は無限大になり，書き戻せない）は，「数でない」と同じ扱い
    [Fact]
    public void Deserialize_NumbersBeyondDouble_AreTreatedAsMissing()
    {
        var doc = PlanFile.Deserialize("""{ "formatVersion": 1, "nodes": [ { "id": "m", "kind": "manual", "x": 1e400, "y": -1e400 } ], "view": { "x": 1e400, "y": 2, "zoom": 1e400 } }""");
        var node = Assert.IsType<ManualNode>(doc.Plan.FindNode("m"));
        Assert.Equal((0d, 0d), (node.X, node.Y));
        Assert.Equal(new PlanView(0, 2, 1), doc.View);
        Assert.Contains("\"manual\"", PlanFile.Serialize(doc));
    }

    // UTF-8 でないファイルは，文字を置き換えて開かない（そのまま保存すると，中身が壊れる）
    [Fact]
    public void Load_NotUtf8_IsBrokenJson()
    {
        using var temp = new TempFolder();
        var path = temp.File("sjis.fplan");
        // 題が，Shift_JIS の「鉱山」（8D 7A 8E 52）
        byte[] bytes = [.. "{ \"formatVersion\": 1, \"nodes\": [ { \"id\": \"m\", \"kind\": \"manual\", \"title\": \""u8, 0x8D, 0x7A, 0x8E, 0x52, .. "\" } ] }"u8];
        File.WriteAllBytes(path, bytes);
        Assert.Equal(PlanFileError.BrokenJson, Assert.Throws<PlanFileException>(() => PlanFile.Load(path)).Error);
    }

    // 別のエディタが BOM を付けて保存し直したファイルは開ける
    [Fact]
    public void Load_Utf8WithBom_IsAccepted()
    {
        using var temp = new TempFolder();
        var path = temp.File("bom.fplan");
        File.WriteAllText(path, SpecExample, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        Assert.Equal(2, PlanFile.Load(path).Plan.Nodes.Count);
    }

    // 保存は，元のファイルの中へ書かずに，別に書いたファイルと置き換える（書いている途中で落ちても，元が残る）
    [Fact]
    public void Save_ReplacesTheFile_InsteadOfWritingIntoIt()
    {
        using var temp = new TempFolder();
        var path = temp.File("a.fplan");
        var doc = PlanFile.Deserialize(SpecExample);
        PlanFile.Save(path, doc);
        var before = File.ReadAllText(path);
        var link = temp.File("link.fplan");
        File.CreateHardLink(link, path);    // 保存する前の中身を指す，もう 1 つの名前

        PlanFile.Save(path, doc with { DatasetGameName = "二回目" });

        Assert.Equal(before, File.ReadAllText(link));   // 中へ書き込む実装なら，こちらも変わる
        Assert.Equal("二回目", PlanFile.Load(path).DatasetGameName);
    }

    // BOM が付いていても，中が UTF-8 でなければ，文字を置き換えて開かない
    [Fact]
    public void Load_Utf8BomWithInvalidBytes_IsBrokenJson()
    {
        using var temp = new TempFolder();
        var path = temp.File("bom-sjis.fplan");
        // 先頭が UTF-8 の BOM（EF BB BF），題が Shift_JIS の「鉱山」（8D 7A 8E 52）
        byte[] bytes = [0xEF, 0xBB, 0xBF, .. "{ \"formatVersion\": 1, \"nodes\": [ { \"id\": \"m\", \"kind\": \"manual\", \"title\": \""u8, 0x8D, 0x7A, 0x8E, 0x52, .. "\" } ] }"u8];
        File.WriteAllBytes(path, bytes);
        Assert.Equal(PlanFileError.BrokenJson, Assert.Throws<PlanFileException>(() => PlanFile.Load(path)).Error);
    }

    // 有限でない座標（NaN や無限大）があっても保存できる．読むときの既定と同じ値として書く
    [Fact]
    public void Serialize_NonFiniteCoordinates_AreWrittenAsDefaults()
    {
        var plan = new Plan(
            ImmutableList.Create<PlanNode>(
                new MachineNode("n1", "B", "R", 1, double.NaN, double.PositiveInfinity),
                new ManualNode("n2", "", ImmutableList<ManualItem>.Empty, ImmutableList<ManualItem>.Empty, double.NegativeInfinity, 5),
                new UnknownNode("g1", "group", """{ "id": "g1", "kind": "group", "x": 1, "y": 2 }""", double.NaN, 7)),
            ImmutableList<PlanLink>.Empty);
        var view = new PlanView(double.NaN, double.PositiveInfinity, double.NaN);

        var again = PlanFile.Deserialize(PlanFile.Serialize(new PlanDocument(plan, null, view)));

        var machine = Assert.IsType<MachineNode>(again.Plan.FindNode("n1"));
        var manual = Assert.IsType<ManualNode>(again.Plan.FindNode("n2"));
        var unknown = Assert.IsType<UnknownNode>(again.Plan.FindNode("g1"));
        Assert.Equal((0d, 0d), (machine.X, machine.Y));
        Assert.Equal((0d, 5d), (manual.X, manual.Y));
        Assert.Equal((0d, 7d), (unknown.X, unknown.Y));
        Assert.Equal(new PlanView(0, 0, 1), again.View);
    }
}
