using YuukaDev.FactoryPlanner.Core.Chains;
using YuukaDev.FactoryPlanner.Core.Settlements;

namespace YuukaDev.FactoryPlanner.Core.Tests;

public class PlanFileTabsTests
{
    // 1.2.2 の PlanFile が書いた文字列そのもの（箱と線だけ）．実装を変える前に，1.2.2 の PlanFile で書き出して写した
    private const string WrittenBy122Basic = """
        {
          "formatVersion": 1,
          "dataset": {
            "gameName": "G"
          },
          "nodes": [
            {
              "id": "n1",
              "kind": "machine",
              "building": "Sample_Smelter",
              "recipe": "Sample_Smelt",
              "count": 2,
              "x": 252,
              "y": 40
            },
            {
              "id": "n2",
              "kind": "manual",
              "title": "鉱山",
              "inputs": [],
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
              "id": "g1",
              "kind": "group",
              "note": "Sample_Note",
              "x": 5,
              "y": 6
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
        """;

    // 同じく，集落とラインの入力があるもの
    private const string WrittenBy122WithInputs = """
        {
          "formatVersion": 2,
          "dataset": {
            "gameName": "G"
          },
          "nodes": [
            {
              "id": "n1",
              "kind": "machine",
              "building": "Sample_Smelter",
              "recipe": "Sample_Smelt",
              "count": 2,
              "x": 252,
              "y": 40
            },
            {
              "id": "n2",
              "kind": "manual",
              "title": "鉱山",
              "inputs": [],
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
              "id": "g1",
              "kind": "group",
              "note": "Sample_Note",
              "x": 5,
              "y": 6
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
          "settlement": {
            "population": 250,
            "housing": "Sample_Hut",
            "foods": [
              "Sample_Grain"
            ],
            "modules": {
              "Sample_Water": "Sample_WaterPost"
            },
            "hospital": "Sample_Clinic",
            "medicalProduct": "Sample_Salve"
          },
          "chain": {
            "targets": [
              {
                "product": "Sample_Plate",
                "perMonth": 120
              }
            ],
            "choices": {
              "Sample_Plate": {
                "building": "Sample_Roller",
                "recipe": "Sample_Roll"
              }
            }
          },
          "view": {
            "x": 12.5,
            "y": -3,
            "zoom": 0.75
          }
        }
        """;

    private static readonly PlanView SampleView = new(12.5, -3, 0.75);

    private static Plan Boxes() => new(
        ImmutableList.Create<PlanNode>(
            new MachineNode("n1", "Sample_Smelter", "Sample_Smelt", 2, 252, 40),
            new ManualNode("n2", "鉱山", ImmutableList<ManualItem>.Empty, [new ManualItem("Sample_Ore", 60.5m)], 16, 74.5),
            new UnknownNode("g1", "group", """{ "id": "g1", "kind": "group", "note": "Sample_Note" }""", 5, 6)),
        [new PlanLink(new PortRef("n2", "Sample_Ore"), new PortRef("n1", "Sample_Ore"))]);

    private static Plan BoxesWithInputs() => Boxes() with
    {
        Settlement = new SettlementInput(250, "Sample_Hut",
            SettlementInput.Empty.FoodProductIds.Add("Sample_Grain"),
            SettlementInput.Empty.ModuleByNeed.Add("Sample_Water", "Sample_WaterPost"),
            "Sample_Clinic", "Sample_Salve"),
        Chain = new ChainInput([new ChainTarget("Sample_Plate", 120)],
            ChainInput.Empty.Choices.Add("Sample_Plate", new ProcessKey("Sample_Roller", "Sample_Roll"))),
    };

    private static Plan OneMachine(int count) =>
        PlanEdits.AddMachineNode(Plan.Empty, "Sample_Smelter", "Sample_Smelt", count, count, 0).Plan;

    private static string Written(string constant) => constant.ReplaceLineEndings("\n") + "\n";

    // 名前「鉄」「食料」「」の 3 つのタブ．2 つ目に集落とラインの入力．見え方はタブごとに違う
    private static PlanDocument ThreeTabs() => new(
        new PlanBook(
        [
            new PlanTab("a", "鉄", OneMachine(1)),
            new PlanTab("b", "食料", BoxesWithInputs() with { Nodes = BoxesWithInputs().Nodes.RemoveAt(2) }),
            new PlanTab("c", "", OneMachine(3)),
        ]),
        "G",
        [new PlanView(1, 2, 0.5), new PlanView(3, 4, 1.5), new PlanView(5, 6, 2)],
        1);

    private static PlanFileException ErrorOf(string json) =>
        Assert.Throws<PlanFileException>(() => PlanFile.Deserialize(json));

    private static void AssertSamePlan(Plan expected, Plan actual)
    {
        Assert.Equal(expected.Nodes.Count, actual.Nodes.Count);
        foreach (var (e, a) in expected.Nodes.Zip(actual.Nodes))
        {
            if (e is ManualNode manual)
            {
                // record の比較では，行のリストは参照の比較になるので，分けて比べる
                var other = Assert.IsType<ManualNode>(a);
                Assert.Equal(manual with { Inputs = other.Inputs, Outputs = other.Outputs }, other);
                Assert.Equal<ManualItem>(manual.Inputs, other.Inputs);
                Assert.Equal<ManualItem>(manual.Outputs, other.Outputs);
            }
            else
            {
                Assert.Equal(e, a);
            }
        }

        Assert.Equal<PlanLink>(expected.Links, actual.Links);
        Assert.Equal(expected.Settlement, actual.Settlement);
        Assert.Equal(expected.Chain, actual.Chain);
    }

    // 版 3 を書いて読むと，タブの順・名前・中身・見え方・選んでいたタブが同じ
    [Fact]
    public void ThreeTabs_RoundTrip()
    {
        var document = ThreeTabs();

        var json = PlanFile.Serialize(document);
        var again = PlanFile.Deserialize(json);

        using var parsed = JsonDocument.Parse(json);
        Assert.Equal(3, parsed.RootElement.GetProperty("formatVersion").GetInt32());
        Assert.Equal(["formatVersion", "dataset", "activeTab", "tabs"],
            parsed.RootElement.EnumerateObject().Select(property => property.Name));
        Assert.Equal("G", again.DatasetGameName);
        Assert.Equal(["鉄", "食料", ""], again.Book.Tabs.Select(tab => tab.Name));
        Assert.Equal(["t1", "t2", "t3"], again.Book.Tabs.Select(tab => tab.Id));
        Assert.All(document.Book.Tabs, (tab, i) => AssertSamePlan(tab.Plan, again.Book.Tabs[i].Plan));
        Assert.Equal<PlanView>(document.Views, again.Views);
        Assert.Equal(1, again.ActiveTab);
        Assert.Same(again.Book.Tabs[1].Plan, again.Plan);
        Assert.Equal(new PlanView(3, 4, 1.5), again.View);
        Assert.Equal(json, PlanFile.Serialize(again));
    }

    // タブが 1 つで名前が空なら，書いた文字列は 1.2.2 と同じ（タブの ID や，範囲の外の ActiveTab には左右されない）
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SingleUnnamedTab_IsWrittenAs122Did(bool withInputs)
    {
        var plan = withInputs ? BoxesWithInputs() : Boxes();
        var expected = Written(withInputs ? WrittenBy122WithInputs : WrittenBy122Basic);

        Assert.Equal(expected, PlanFile.Serialize(new PlanDocument(plan, "G", SampleView)));
        Assert.Equal(expected, PlanFile.Serialize(new PlanDocument(
            new PlanBook([new PlanTab("x", "", plan)]), "G", [SampleView], 5)));
        Assert.Equal(expected, PlanFile.Serialize(PlanFile.Deserialize(expected)));
    }

    // 名前を付けたタブは，1 つでも版 3
    [Fact]
    public void SingleNamedTab_IsWrittenAsVersion3()
    {
        var document = new PlanDocument(new PlanBook([new PlanTab("a", "鉄", Boxes())]), "G", [SampleView], 0);

        var json = PlanFile.Serialize(document);
        var again = PlanFile.Deserialize(json);

        using var parsed = JsonDocument.Parse(json);
        Assert.Equal(3, parsed.RootElement.GetProperty("formatVersion").GetInt32());
        Assert.False(parsed.RootElement.TryGetProperty("nodes", out _));
        Assert.Equal("鉄", Assert.Single(again.Book.Tabs).Name);
        Assert.Equal(SampleView, again.View);
    }

    // 版 1・2 のファイルは，名前が空のタブ 1 つになる
    [Theory]
    [InlineData("""{ "formatVersion": 1, "nodes": [ { "id": "n1", "kind": "x" } ] }""")]
    [InlineData("""{ "formatVersion": 2, "nodes": [ { "id": "n1", "kind": "x" } ], "settlement": { "population": 1 } }""")]
    public void OldVersions_AreOneUnnamedTab(string json)
    {
        var document = PlanFile.Deserialize(json);

        var tab = Assert.Single(document.Book.Tabs);
        Assert.Equal(PlanBook.FirstTabId, tab.Id);
        Assert.Equal("", tab.Name);
        Assert.Single(tab.Plan.Nodes);
        Assert.Equal<PlanView>([PlanView.Default], document.Views);
        Assert.Equal(0, document.ActiveTab);
    }

    // 版 3 のタブは，項目が無ければ，名前は空で中身も空
    [Fact]
    public void Version3_EmptyTabObject_IsAnEmptyUnnamedTab()
    {
        var document = PlanFile.Deserialize("""{ "formatVersion": 3, "tabs": [ {} ] }""");

        var tab = Assert.Single(document.Book.Tabs);
        Assert.Equal("", tab.Name);
        Assert.Empty(tab.Plan.Nodes);
        Assert.Equal(PlanView.Default, document.View);
    }

    // 別のタブには同じ ID の箱があってよい．知らない kind の箱は，タブごとに中身を保つ
    [Fact]
    public void SameNodeIdsAndUnknownKinds_ArePreservedPerTab()
    {
        var document = PlanFile.Deserialize("""
            { "formatVersion": 3, "tabs": [
              { "name": "Sample_A", "nodes": [ { "id": "n1", "kind": "group", "note": "Sample_First", "x": 1, "y": 2 } ] },
              { "name": "Sample_B", "nodes": [ { "id": "n1", "kind": "frame", "size": [3, 4], "x": 5, "y": 6 } ] }
            ] }
            """);

        var json = PlanFile.Serialize(document);
        var again = PlanFile.Deserialize(json);

        using var parsed = JsonDocument.Parse(json);
        var tabs = parsed.RootElement.GetProperty("tabs");
        var first = tabs[0].GetProperty("nodes")[0];
        Assert.Equal("group", first.GetProperty("kind").GetString());
        Assert.Equal("Sample_First", first.GetProperty("note").GetString());
        Assert.False(first.TryGetProperty("size", out _));
        var second = tabs[1].GetProperty("nodes")[0];
        Assert.Equal("frame", second.GetProperty("kind").GetString());
        Assert.Equal("[3,4]", JsonSerializer.Serialize(second.GetProperty("size")));
        Assert.False(second.TryGetProperty("note", out _));
        Assert.All(again.Book.Tabs, tab => Assert.Equal("n1", Assert.Single(tab.Plan.Nodes).Id));
        Assert.Equal(json, PlanFile.Serialize(again));
    }

    // activeTab は緩く読む: 無い・数でない・範囲の外なら，最初のタブ
    [Theory]
    [InlineData("", 0)]
    [InlineData("""
        "activeTab": 1,
        """, 1)]
    [InlineData("""
        "activeTab": -1,
        """, 0)]
    [InlineData("""
        "activeTab": 99,
        """, 0)]
    [InlineData("""
        "activeTab": "1",
        """, 0)]
    [InlineData("""
        "activeTab": 1.5,
        """, 0)]
    [InlineData("""
        "activeTab": null,
        """, 0)]
    public void ActiveTab_IsReadLeniently(string activeTab, int expected)
    {
        var document = PlanFile.Deserialize(
            $$"""{ "formatVersion": 3, {{activeTab}} "tabs": [ { "name": "Sample_A" }, { "name": "Sample_B" } ] }""");

        Assert.Equal(expected, document.ActiveTab);
    }

    // 範囲の外の ActiveTab は，書くときも最初のタブ
    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    public void ActiveTabOutOfRange_IsTreatedAsTheFirstTab(int activeTab)
    {
        var document = ThreeTabs() with { ActiveTab = activeTab };

        using var parsed = JsonDocument.Parse(PlanFile.Serialize(document));

        Assert.Equal(0, parsed.RootElement.GetProperty("activeTab").GetInt32());
        Assert.Same(document.Book.Tabs[0].Plan, document.Plan);
        Assert.Equal(document.Views[0], document.View);
    }

    // 見え方がタブの数に足りない分は，既定の見え方として書く
    [Fact]
    public void MissingViews_AreWrittenAsDefault()
    {
        var document = ThreeTabs() with { Views = [SampleView] };

        var again = PlanFile.Deserialize(PlanFile.Serialize(document));

        Assert.Equal<PlanView>([SampleView, PlanView.Default, PlanView.Default], again.Views);
        Assert.Equal(PlanView.Default, document.View);
    }

    // Plan と View を with で入れ替えると，選んでいたタブだけが変わる
    [Fact]
    public void WithPlanAndView_ChangeTheActiveTabOnly()
    {
        var document = ThreeTabs() with { Views = [] };
        var plan = OneMachine(9);

        var changed = document with { Plan = plan, View = SampleView };

        Assert.Same(plan, changed.Book.Tabs[1].Plan);
        Assert.Same(document.Book.Tabs[0].Plan, changed.Book.Tabs[0].Plan);
        Assert.Same(document.Book.Tabs[2].Plan, changed.Book.Tabs[2].Plan);
        Assert.Equal(["鉄", "食料", ""], changed.Book.Tabs.Select(tab => tab.Name));
        Assert.Equal<PlanView>([PlanView.Default, SampleView], changed.Views);
        Assert.Equal(SampleView, changed.View);
    }

    // タブの形や中身がおかしいもの，形が混ざっているものは開かない（開くと，保存で中身が消える）
    [Theory]
    [InlineData("""{ "formatVersion": 3 }""")]
    [InlineData("""{ "formatVersion": 3, "tabs": [] }""")]
    [InlineData("""{ "formatVersion": 3, "tabs": {} }""")]
    [InlineData("""{ "formatVersion": 3, "tabs": null }""")]
    [InlineData("""{ "formatVersion": 3, "tabs": [ 1 ] }""")]
    [InlineData("""{ "formatVersion": 3, "tabs": [ {}, null ] }""")]
    [InlineData("""{ "formatVersion": 3, "tabs": [ { "name": 5 } ] }""")]
    [InlineData("""{ "formatVersion": 3, "tabs": [ { "name": null } ] }""")]
    [InlineData("""{ "formatVersion": 3, "tabs": [ { "nodes": {} } ] }""")]
    [InlineData("""{ "formatVersion": 3, "tabs": [ {}, { "nodes": [ { "id": "n1", "kind": "machine", "building": "B", "recipe": "R", "count": 0 } ] } ] }""")]
    [InlineData("""{ "formatVersion": 3, "tabs": [ {} ], "nodes": [] }""")]
    [InlineData("""{ "formatVersion": 3, "tabs": [ {} ], "links": [] }""")]
    [InlineData("""{ "formatVersion": 3, "tabs": [ {} ], "settlement": {} }""")]
    [InlineData("""{ "formatVersion": 3, "tabs": [ {} ], "chain": {} }""")]
    [InlineData("""{ "formatVersion": 3, "tabs": [ {} ], "view": {} }""")]
    [InlineData("""{ "formatVersion": 1, "tabs": [ {} ] }""")]
    [InlineData("""{ "formatVersion": 2, "tabs": [] }""")]
    public void BadTabs_AreRejected(string json) => Assert.Equal(PlanFileError.InvalidContent, ErrorOf(json).Error);

    // どのタブがおかしいかを，文の先頭に入れる
    [Theory]
    [InlineData("""{ "name": "食料", "nodes": {} }""", "タブ 2（食料）: ")]
    [InlineData("""{ "name": "食料", "settlement": { "population": -1 } }""", "タブ 2（食料）: ")]
    [InlineData("""{ "nodes": {} }""", "タブ 2: ")]
    [InlineData("""{ "name": "", "nodes": {} }""", "タブ 2: ")]
    [InlineData("""{ "name": 5 }""", "タブ 2: ")]
    [InlineData("5", "タブ 2: ")]
    public void BadTabContent_MessageNamesTheTab(string tab, string prefix)
    {
        var error = ErrorOf($$"""{ "formatVersion": 3, "tabs": [ { "name": "鉄" }, {{tab}} ] }""");

        Assert.Equal(PlanFileError.InvalidContent, error.Error);
        Assert.StartsWith(prefix, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Version4_IsNewerVersion() =>
        Assert.Equal(PlanFileError.NewerVersion, ErrorOf("""{ "formatVersion": 4, "tabs": [ {} ] }""").Error);

    // Core は，名前を整形しない
    [Fact]
    public void TabNames_AreKeptAsTheyAre()
    {
        string[] names = ["　鉄 🏭 ", new('あ', 200)];
        var document = new PlanDocument(
            new PlanBook([.. names.Select((name, i) => new PlanTab($"x{i}", name, Plan.Empty))]), null, [], 0);

        var again = PlanFile.Deserialize(PlanFile.Serialize(document));

        Assert.Equal(names, again.Book.Tabs.Select(tab => tab.Name));
    }

    [Fact]
    public void FiftyTabs_KeepTheirOrder()
    {
        var tabs = Enumerable.Range(1, 50)
            .Select(i => new PlanTab($"x{i}", $"Sample_{i}", OneMachine(i)))
            .ToImmutableList();
        var document = new PlanDocument(new PlanBook(tabs), "G", [], 49);

        var again = PlanFile.Deserialize(PlanFile.Serialize(document));

        Assert.Equal(tabs.Select(tab => tab.Name), again.Book.Tabs.Select(tab => tab.Name));
        Assert.Equal(Enumerable.Range(1, 50), again.Book.Tabs.Select(tab => Assert.IsType<MachineNode>(Assert.Single(tab.Plan.Nodes)).Count));
        Assert.Equal(49, again.ActiveTab);
    }
}
