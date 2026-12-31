using YuukaDev.FactoryPlanner.Core.Chains;
using YuukaDev.FactoryPlanner.Core.Settlements;

namespace YuukaDev.FactoryPlanner.Core.Tests;

public class PlanFileTests
{
    // 設計書「計画ファイル」の例と同じ形（ID は架空のもの）
    private const string SpecExample = """
        {
          "formatVersion": 1,
          "dataset": { "gameName": "<ゲーム名>" },
          "nodes": [
            { "id": "n1", "kind": "machine", "building": "SampleSmelter", "recipe": "SampleSmeltOre", "count": 2, "x": 252, "y": 40 },
            { "id": "n2", "kind": "manual", "title": "鉱山", "inputs": [], "outputs": [ { "product": "Sample_Ore", "perMonth": 60 } ], "x": 16, "y": 74 }
          ],
          "links": [
            { "from": { "node": "n2", "product": "Sample_Ore" }, "to": { "node": "n1", "product": "Sample_Ore" } }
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
        Assert.Equal(new MachineNode("n1", "SampleSmelter", "SampleSmeltOre", 2, 252, 40), doc.Plan.FindNode("n1"));
        var manual = Assert.IsType<ManualNode>(doc.Plan.FindNode("n2"));
        Assert.Equal("鉱山", manual.Title);
        Assert.Empty(manual.Inputs);
        Assert.Equal(new ManualItem("Sample_Ore", 60m), Assert.Single(manual.Outputs));
        Assert.Equal((16d, 74d), (manual.X, manual.Y));
        Assert.Equal(new PlanLink(new PortRef("n2", "Sample_Ore"), new PortRef("n1", "Sample_Ore")), Assert.Single(doc.Plan.Links));
    }

    // 知らない項目（根，機械の箱，手入力の箱とその行，線，view）は無視し，足していないファイルと同じに開く
    [Fact]
    public void Deserialize_IgnoresUnknownProperties()
    {
        var plain = PlanFile.Deserialize("""
            { "formatVersion": 1, "dataset": { "gameName": "G" },
              "nodes": [ { "id": "n1", "kind": "machine", "building": "B", "recipe": "R", "count": 2, "x": 1, "y": 2 },
                         { "id": "n2", "kind": "manual", "title": "T", "inputs": [ { "product": "P", "perMonth": 3 } ], "outputs": [ { "product": "Q", "perMonth": 4 } ], "x": 5, "y": 6 } ],
              "links": [ { "from": { "node": "n2", "product": "Q" }, "to": { "node": "n1", "product": "Q" } } ],
              "view": { "x": 7, "y": 8, "zoom": 2 } }
            """);
        var withUnknown = PlanFile.Deserialize("""
            { "future": { "a": [1] }, "formatVersion": 1, "dataset": { "gameName": "G" },
              "nodes": [ { "id": "n1", "kind": "machine", "building": "B", "recipe": "R", "count": 2, "x": 1, "y": 2, "future": { "a": [1] } },
                         { "id": "n2", "kind": "manual", "title": "T", "inputs": [ { "product": "P", "perMonth": 3, "future": 1 } ], "outputs": [ { "product": "Q", "perMonth": 4, "future": "a" } ], "x": 5, "y": 6, "future": null } ],
              "links": [ { "from": { "node": "n2", "product": "Q" }, "to": { "node": "n1", "product": "Q" }, "future": true } ],
              "view": { "x": 7, "y": 8, "zoom": 2, "future": [] } }
            """);

        // 書き直した文字列には，読んだ中身（ゲーム名，箱と行，線，view）が全部出る
        Assert.Equal(PlanFile.Serialize(plain), PlanFile.Serialize(withUnknown));
        Assert.Equal(2, withUnknown.Plan.Nodes.Count);
        Assert.Single(withUnknown.Plan.Links);
    }

    // view が無ければ既定の見え方，nodes が無ければ箱なし，links が無ければ線なし
    [Fact]
    public void Deserialize_MissingViewNodesAndLinks_AreDefaults()
    {
        var doc = PlanFile.Deserialize("""{ "formatVersion": 1 }""");

        Assert.Equal(PlanView.Default, doc.View);
        Assert.Empty(doc.Plan.Nodes);
        Assert.Empty(doc.Plan.Links);
    }

    // 書く項目の順（根，機械の箱，手入力の箱と行，知らない kind の箱，線，view）と書き方を，全文で確かめる
    [Fact]
    public void Serialize_WholeDocument()
    {
        var plan = new Plan(
            ImmutableList.Create<PlanNode>(
                new MachineNode("n1", "SampleSmelter", "SampleSmeltOre", 2, 252, 40),
                new ManualNode("n2", "鉱山", [new ManualItem("Sample_Fuel", 4m)], [new ManualItem("Sample_Ore", 60.5m)], 16, 74.5),
                new UnknownNode("g1", "group", """{ "kind": "group", "y": 2, "id": "g1", "note": "メモ", "children": [1, 2] }""", 5, 6)),
            ImmutableList.Create(new PlanLink(new PortRef("n2", "Sample_Ore"), new PortRef("n1", "Sample_Ore"))));

        // 知らない kind の箱は元の順のまま．y は元の場所で置き換え，元に無い x は末尾に足す
        var expected = """
            {
              "formatVersion": 1,
              "dataset": {
                "gameName": "見本の工場"
              },
              "nodes": [
                {
                  "id": "n1",
                  "kind": "machine",
                  "building": "SampleSmelter",
                  "recipe": "SampleSmeltOre",
                  "count": 2,
                  "x": 252,
                  "y": 40
                },
                {
                  "id": "n2",
                  "kind": "manual",
                  "title": "鉱山",
                  "inputs": [
                    {
                      "product": "Sample_Fuel",
                      "perMonth": 4
                    }
                  ],
                  "outputs": [
                    {
                      "product": "Sample_Ore",
                      "perMonth": 60.5
                    }
                  ],
                  "x": 16,
                  "y": 74.5
                },
                {
                  "kind": "group",
                  "y": 6,
                  "id": "g1",
                  "note": "メモ",
                  "children": [
                    1,
                    2
                  ],
                  "x": 5
                }
              ],
              "links": [
                {
                  "from": {
                    "node": "n2",
                    "product": "Sample_Ore"
                  },
                  "to": {
                    "node": "n1",
                    "product": "Sample_Ore"
                  }
                }
              ],
              "view": {
                "x": 12.5,
                "y": -3,
                "zoom": 0.75
              }
            }
            """.ReplaceLineEndings("\n") + "\n";

        Assert.Equal(expected, PlanFile.Serialize(new PlanDocument(plan, "見本の工場", new PlanView(12.5, -3, 0.75))));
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
    public void Deserialize_NewerVersion() => Assert.Equal(PlanFileError.NewerVersion, ErrorOf("""{ "formatVersion": 4, "nodes": [] }"""));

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
    [InlineData("""{ "formatVersion": 1, "nodes": [ { "id": "n1", "kind": "machine", "building": "B", "count": 1 } ] }""")]                           // recipe が無い
    [InlineData("""{ "formatVersion": 1, "nodes": [ { "id": "n1", "kind": "machine", "building": "B", "recipe": "R" } ] }""")]                        // count が無い
    [InlineData("""{ "formatVersion": 1, "nodes": [ { "id": "n1", "kind": "manual", "outputs": [ { "product": "P" } ] } ] }""")]                      // perMonth が無い
    [InlineData("""{ "formatVersion": 1, "links": [ { "from": { "product": "P" }, "to": { "node": "n2", "product": "P" } } ] }""")]                   // 線の from.node が無い
    [InlineData("""{ "formatVersion": 1, "links": [ { "from": { "node": "n1", "product": "P" } } ] }""")]                                             // 線の to が無い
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
                new UnknownNode("g1", "group", """{ "id": "g1", "kind": "group", "x": 1, "y": 2 }""", double.NaN, 7),
                // 手入力の箱と知らない kind の箱の，y の側も有限でない数にする
                new ManualNode("n3", "", ImmutableList<ManualItem>.Empty, ImmutableList<ManualItem>.Empty, 8, double.NaN),
                new UnknownNode("g2", "group", """{ "id": "g2", "kind": "group", "x": 1, "y": 2 }""", 9, double.NegativeInfinity)),
            ImmutableList<PlanLink>.Empty);
        var view = new PlanView(double.NaN, double.PositiveInfinity, double.NaN);

        var json = PlanFile.Serialize(new PlanDocument(plan, null, view));

        // 読むときの既定が誤りを隠さないように，書いた中身そのものを確かめる（項目を省くのも，zoom を 0 にするのも誤り）
        using var parsed = JsonDocument.Parse(json);
        var writtenView = parsed.RootElement.GetProperty("view");
        Assert.Equal(1, writtenView.GetProperty("zoom").GetDouble());
        Assert.Equal(0, writtenView.GetProperty("x").GetDouble());
        Assert.Equal(0, writtenView.GetProperty("y").GetDouble());
        Assert.Equal(
            [(0d, 0d), (0d, 5d), (0d, 7d), (8d, 0d), (9d, 0d)],
            parsed.RootElement.GetProperty("nodes").EnumerateArray()
                .Select(node => (node.GetProperty("x").GetDouble(), node.GetProperty("y").GetDouble())));

        var again = PlanFile.Deserialize(json);

        var machine = Assert.IsType<MachineNode>(again.Plan.FindNode("n1"));
        var manual = Assert.IsType<ManualNode>(again.Plan.FindNode("n2"));
        var unknown = Assert.IsType<UnknownNode>(again.Plan.FindNode("g1"));
        Assert.Equal((0d, 0d), (machine.X, machine.Y));
        Assert.Equal((0d, 5d), (manual.X, manual.Y));
        Assert.Equal((0d, 7d), (unknown.X, unknown.Y));
        Assert.Equal(new PlanView(0, 0, 1), again.View);
    }

    private static PlanDocument WithSettlement(SettlementInput input) =>
        new(Plan.Empty with { Settlement = input }, null, PlanView.Default);

    private static SettlementInput ReadTown(string settlement) =>
        PlanFile.Deserialize($$"""{ "formatVersion": 1, "settlement": {{settlement}} }""").Plan.Settlement;

    // 集落の入力は往復で変わらない．データに無い ID もそのまま残る
    [Fact]
    public void Settlement_RoundTrips()
    {
        var input = new SettlementInput(1_000_000_000, "Gone_House",
            ImmutableSortedSet.Create(StringComparer.Ordinal, "Sample_Grain", "Gone_Food"),
            ImmutableSortedDictionary<string, string>.Empty.Add("Water", "Gone_Module").Add("Gone_Need", "Shop"),
            "Gone_Hospital", "Gone_Medicine");

        var json = PlanFile.Serialize(WithSettlement(input));
        var again = PlanFile.Deserialize(json);

        Assert.Equal(input, again.Plan.Settlement);
        Assert.Equal(json, PlanFile.Serialize(again));
    }

    // 書き方は，決まった項目の名前で，無いものは書かない
    [Fact]
    public void Settlement_Json_UsesTheFixedNamesAndOmitsNulls()
    {
        var json = PlanFile.Serialize(WithSettlement(SettlementInput.Empty with
        {
            Population = 250,
            FoodProductIds = SettlementInput.Empty.FoodProductIds.Add("Grain"),
            ModuleByNeed = SettlementInput.Empty.ModuleByNeed.Add("Water", "WaterPost"),
        }));

        using var parsed = JsonDocument.Parse(json);
        var town = parsed.RootElement.GetProperty("settlement");
        Assert.Equal(["population", "foods", "modules"], town.EnumerateObject().Select(property => property.Name));
        Assert.Equal(250, town.GetProperty("population").GetInt64());
        Assert.Equal("Grain", Assert.Single(town.GetProperty("foods").EnumerateArray()).GetString());
        Assert.Equal("WaterPost", town.GetProperty("modules").GetProperty("Water").GetString());
    }

    // 住宅・病院・医療品は，あれば書く
    [Fact]
    public void Settlement_Json_WritesHousingAndHospital()
    {
        var json = PlanFile.Serialize(WithSettlement(SettlementInput.Empty with
        {
            HousingId = "Hut",
            HospitalId = "Clinic",
            MedicalProductId = "Salve",
        }));

        using var parsed = JsonDocument.Parse(json);
        var town = parsed.RootElement.GetProperty("settlement");
        Assert.Equal("Hut", town.GetProperty("housing").GetString());
        Assert.Equal("Clinic", town.GetProperty("hospital").GetString());
        Assert.Equal("Salve", town.GetProperty("medicalProduct").GetString());
    }

    // 入力が空なら項目を書かず，項目の無いファイルは空として読む．形式の版は変わらない
    [Fact]
    public void Settlement_EmptyIsNotWritten_AndMissingIsEmpty()
    {
        var json = PlanFile.Serialize(WithSettlement(SettlementInput.Empty));

        using var parsed = JsonDocument.Parse(json);
        Assert.False(parsed.RootElement.TryGetProperty("settlement", out _));
        Assert.Equal(1, parsed.RootElement.GetProperty("formatVersion").GetInt32());
        Assert.Equal(SettlementInput.Empty, PlanFile.Deserialize(json).Plan.Settlement);
        Assert.Equal(SettlementInput.Empty, PlanFile.Deserialize(SpecExample).Plan.Settlement);
    }

    // 型や形がおかしい値，読んで書き戻すと中身が変わる値があるファイルは開かない（黙って消さない）
    [Theory]
    [InlineData("null")]
    [InlineData("5")]
    [InlineData("[]")]
    [InlineData("""{ "population": -1 }""")]
    [InlineData("""{ "population": "10" }""")]
    [InlineData("""{ "population": 10000.0 }""")]
    [InlineData("""{ "population": 1.5 }""")]
    [InlineData("""{ "population": 1e30 }""")]
    [InlineData("""{ "population": null }""")]
    [InlineData("""{ "housing": 5 }""")]
    [InlineData("""{ "housing": "" }""")]
    [InlineData("""{ "hospital": {} }""")]
    [InlineData("""{ "medicalProduct": null }""")]
    [InlineData("""{ "foods": "Grain" }""")]
    [InlineData("""{ "foods": {} }""")]
    [InlineData("""{ "foods": [ 1 ] }""")]
    [InlineData("""{ "foods": [ "Grain", null ] }""")]
    [InlineData("""{ "foods": [ "" ] }""")]
    [InlineData("""{ "foods": [ "Grain", "Grain" ] }""")]
    [InlineData("""{ "modules": [ "a" ] }""")]
    [InlineData("""{ "modules": null }""")]
    [InlineData("""{ "modules": { "Water": 2 } }""")]
    [InlineData("""{ "modules": { "Water": "" } }""")]
    [InlineData("""{ "modules": { "": "WaterPost" } }""")]
    public void Settlement_BadValues_AreRejected(string settlement) =>
        Assert.Equal(PlanFileError.InvalidContent, ErrorOf($$"""{ "formatVersion": 2, "settlement": {{settlement}} }"""));

    // 項目が無いのは空の入力．知らない項目は，箱や線と同じく無視する
    [Fact]
    public void Settlement_MissingFieldsAreEmpty_AndUnknownFieldsAreIgnored()
    {
        Assert.Equal(SettlementInput.Empty, ReadTown("{}"));
        Assert.Equal(SettlementInput.Empty, ReadTown("""{ "future": 1 }"""));
        Assert.Equal(SettlementInput.Empty with { Population = 3 }, ReadTown("""{ "population": 3, "future": { } }"""));
    }

    // 集落とラインの入力がある正しいファイルは，読んで書くと同じ内容（データに無い ID もそのまま）
    [Fact]
    public void ValidFile_IsWrittenBackAsItWas()
    {
        const string json = """
            {
              "formatVersion": 2,
              "dataset": {
                "gameName": "G"
              },
              "nodes": [],
              "links": [],
              "settlement": {
                "population": 10000,
                "housing": "Gone_House",
                "foods": [
                  "Gone_Food",
                  "Grain"
                ],
                "modules": {
                  "Water": "Gone_Module"
                },
                "hospital": "Gone_Hospital",
                "medicalProduct": "Gone_Medicine"
              },
              "chain": {
                "targets": [
                  {
                    "product": "Gone",
                    "perMonth": 120.5
                  }
                ],
                "choices": {
                  "Sheet": {
                    "building": "Gone_Building",
                    "recipe": "Gone_Recipe"
                  }
                }
              },
              "view": {
                "x": 0,
                "y": 0,
                "zoom": 1
              }
            }
            """;

        var written = PlanFile.Serialize(PlanFile.Deserialize(json));

        Assert.Equal(json.ReplaceLineEndings("\n") + "\n", written);
    }

    // 集落かラインの入力があれば版 2 で書く（v1.1.0 は開くのを断るので，保存で消さない）．どちらも無ければ版 1
    [Theory]
    [InlineData(false, false, 1)]
    [InlineData(true, false, 2)]
    [InlineData(false, true, 2)]
    [InlineData(true, true, 2)]
    public void FormatVersion_FollowsTheContent(bool settlement, bool chain, int version)
    {
        var (plan, _) = PlanEdits.AddMachineNode(Plan.Empty, "B", "R", 1, 0, 0);
        if (settlement)
        {
            plan = plan with { Settlement = SettlementInput.Empty with { Population = 1 } };
        }

        if (chain)
        {
            plan = plan with { Chain = ChainInput.Empty with { Targets = [new ChainTarget("Cap", 1)] } };
        }

        var json = PlanFile.Serialize(new PlanDocument(plan, null, PlanView.Default));

        using var parsed = JsonDocument.Parse(json);
        Assert.Equal(version, parsed.RootElement.GetProperty("formatVersion").GetInt32());
        var again = PlanFile.Deserialize(json).Plan;
        Assert.Equal((plan.Settlement, plan.Chain), (again.Settlement, again.Chain));
    }

    // 版 1 のファイルにある集落とラインの入力（開発中に作ったファイル）も読む
    [Fact]
    public void Version1_WithSettlementAndChain_IsRead()
    {
        var plan = PlanFile.Deserialize("""
            { "formatVersion": 1, "settlement": { "population": 5 }, "chain": { "targets": [ { "product": "Cap", "perMonth": 2 } ] } }
            """).Plan;

        Assert.Equal(5, plan.Settlement.Population);
        Assert.Equal([new ChainTarget("Cap", 2)], plan.Chain.Targets);
    }

    private static ChainInput ReadChain(string chain) =>
        PlanFile.Deserialize($$"""{ "formatVersion": 1, "chain": {{chain}} }""").Plan.Chain;

    private static string Write(ChainInput input) =>
        PlanFile.Serialize(new PlanDocument(Plan.Empty with { Chain = input }, null, PlanView.Default));

    // 自動で組む入力は往復で変わらない．目標の並びと，データに無い ID もそのまま残る
    [Fact]
    public void Chain_RoundTrips()
    {
        var input = new ChainInput(
            [new ChainTarget("Zeta", new Rational(5, 2)), new ChainTarget("Gone", 120), new ChainTarget("Alpha", 1)],
            ChainInput.Empty.Choices.Add("Sheet", new ProcessKey("Gone_Building", "Gone_Recipe"))
                .Add(ChainProducts.Electricity, new ProcessKey("Plant", "Burn")));

        var json = Write(input);
        var again = PlanFile.Deserialize(json);

        Assert.Equal(input, again.Plan.Chain);
        Assert.Equal(json, PlanFile.Serialize(again));
    }

    // 項目の名前と形
    [Fact]
    public void Chain_Json_UsesTheFixedNames()
    {
        var json = Write(new ChainInput([new ChainTarget("Cap", 120)],
            ChainInput.Empty.Choices.Add("Sheet", new ProcessKey("Roller", "Roll"))));

        using var parsed = JsonDocument.Parse(json);
        var chain = parsed.RootElement.GetProperty("chain");
        Assert.Equal(["targets", "choices"], chain.EnumerateObject().Select(property => property.Name));
        var target = Assert.Single(chain.GetProperty("targets").EnumerateArray());
        Assert.Equal("Cap", target.GetProperty("product").GetString());
        Assert.Equal("120", target.GetProperty("perMonth").GetRawText());
        var choice = chain.GetProperty("choices").GetProperty("Sheet");
        Assert.Equal("Roller", choice.GetProperty("building").GetString());
        Assert.Equal("Roll", choice.GetProperty("recipe").GetString());
    }

    // 入力が空なら項目を書かず，項目の無いファイルは空として読む
    [Fact]
    public void Chain_EmptyIsNotWritten_AndMissingIsEmpty()
    {
        var json = Write(ChainInput.Empty);

        using var parsed = JsonDocument.Parse(json);
        Assert.False(parsed.RootElement.TryGetProperty("chain", out _));
        Assert.Equal(ChainInput.Empty, PlanFile.Deserialize(json).Plan.Chain);
        Assert.Equal(ChainInput.Empty, PlanFile.Deserialize(SpecExample).Plan.Chain);
    }

    // 10 進で書き切れない量は小数 6 桁に丸める（0 にはしない）．大きすぎる量でも保存できる
    [Fact]
    public void Chain_InexactAmounts_AreRounded()
    {
        var input = new ChainInput(
            [new ChainTarget("A", new Rational(2, 3)), new ChainTarget("B", new Rational(1, 30_000_000)),
             new ChainTarget("C", new Rational(BigInteger.Pow(10, 40), 3)),
             new ChainTarget("D", new Rational(BigInteger.Pow(10, 25), 3))],
            ChainInput.Empty.Choices);

        var again = PlanFile.Deserialize(Write(input)).Plan.Chain;

        Assert.Equal(
            [Rational.FromDecimal(0.666667m), Rational.FromDecimal(0.000001m), Rational.FromDecimal(decimal.MaxValue)],
            again.Targets.Take(3).Select(target => target.PerMonth));
        Assert.Equal(Rational.FromDecimal(3_333_333_333_333_333_333_333_333.3333m), again.Targets[3].PerMonth);    // 入る桁数まで
    }

    // 型や形がおかしい値，読んで書き戻すと中身が変わる値があるファイルは開かない
    [Theory]
    [InlineData("null")]
    [InlineData("5")]
    [InlineData("[]")]
    [InlineData("""{ "targets": "Cap" }""")]
    [InlineData("""{ "targets": null }""")]
    [InlineData("""{ "targets": [ 1 ] }""")]
    [InlineData("""{ "targets": [ {} ] }""")]
    [InlineData("""{ "targets": [ { "perMonth": 1 } ] }""")]
    [InlineData("""{ "targets": [ { "product": "", "perMonth": 1 } ] }""")]
    [InlineData("""{ "targets": [ { "product": 5, "perMonth": 1 } ] }""")]
    [InlineData("""{ "targets": [ { "product": "Cap" } ] }""")]
    [InlineData("""{ "targets": [ { "product": "Cap", "perMonth": "120" } ] }""")]
    [InlineData("""{ "targets": [ { "product": "Cap", "perMonth": 0 } ] }""")]
    [InlineData("""{ "targets": [ { "product": "Cap", "perMonth": -2 } ] }""")]
    [InlineData("""{ "targets": [ { "product": "Cap", "perMonth": 1e400 } ] }""")]
    [InlineData("""{ "targets": [ { "product": "Cap", "perMonth": 1 }, { "product": "Cap", "perMonth": 2 } ] }""")]
    [InlineData("""{ "choices": [ "a" ] }""")]
    [InlineData("""{ "choices": null }""")]
    [InlineData("""{ "choices": { "a": 1 } }""")]
    [InlineData("""{ "choices": { "a": null } }""")]
    [InlineData("""{ "choices": { "a": { "building": "B" } } }""")]
    [InlineData("""{ "choices": { "a": { "recipe": "R" } } }""")]
    [InlineData("""{ "choices": { "a": { "building": 1, "recipe": "R" } } }""")]
    [InlineData("""{ "choices": { "a": { "building": "B", "recipe": "" } } }""")]
    [InlineData("""{ "choices": { "": { "building": "B", "recipe": "R" } } }""")]
    public void Chain_BadValues_AreRejected(string chain) =>
        Assert.Equal(PlanFileError.InvalidContent, ErrorOf($$"""{ "formatVersion": 2, "chain": {{chain}} }"""));

    // 項目が無いのは空の入力．知らない項目は無視する
    [Fact]
    public void Chain_MissingFieldsAreEmpty_AndUnknownFieldsAreIgnored()
    {
        Assert.Equal(ChainInput.Empty, ReadChain("{}"));

        var chain = ReadChain("""
            { "targets": [ { "product": "Cap", "perMonth": 2.5, "future": 1 } ],
              "choices": { "Sheet": { "building": "Roller", "recipe": "Roll", "future": 1 } }, "future": 1 }
            """);

        Assert.Equal([new ChainTarget("Cap", new Rational(5, 2))], chain.Targets);
        Assert.Equal(new ProcessKey("Roller", "Roll"), Assert.Single(chain.Choices).Value);
    }

    // 読むときに断る形は書かない: 同じ製品の目標は足し，0 以下の量は落とす（開けないファイルを作らない）
    [Fact]
    public void Chain_Written_CanAlwaysBeOpened()
    {
        var input = ChainInput.Empty with
        {
            Targets = [new ChainTarget("B", 2), new ChainTarget("A", 0), new ChainTarget("B", 3), new ChainTarget("C", -1)],
        };

        var again = PlanFile.Deserialize(Write(input)).Plan.Chain;

        Assert.Equal([new ChainTarget("B", 5)], again.Targets);
    }
}
