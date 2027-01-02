namespace YuukaDev.FactoryPlanner.Core.Tests;

public class ImportToPlanTests
{
    private const double Width = 280;
    private const double Height = 120;

    private static readonly Dataset Data = TestData.MakeDataset(
        TestData.MakeBuilding("Sample_Furnace", 1,
            TestData.MakeRecipe("Sample_Smelt", 100, "Sample_Ore:2", "Sample_Plate:1, Sample_Slag:1")),
        TestData.MakeBuilding("Sample_Press", 1,
            TestData.MakeRecipe("Sample_Shape", 100, "Sample_Plate:1", "Sample_Rod:1")));

    private static readonly ImportBox Furnace = new("Sample_Furnace", "Sample_Smelt", 4);
    private static readonly ImportBox Press = new("Sample_Press", "Sample_Shape", 2);

    private static FactoryImport Import(ImportBox[] boxes, params ImportLink[] links) =>
        new(new DateTime(2027, 1, 2, 12, 34, 56, DateTimeKind.Utc), [.. boxes], [.. links],
            new ImportReport(0, 0, [], false));

    private static ImportResult Build(FactoryImport import) =>
        ImportToPlan.Build(import, Data, _ => (Width, Height));

    private static void AssertNoOverlap(Plan plan)
    {
        for (var i = 0; i < plan.Nodes.Count; i++)
        {
            for (var j = i + 1; j < plan.Nodes.Count; j++)
            {
                var (a, b) = (plan.Nodes[i], plan.Nodes[j]);
                Assert.True(Math.Abs(a.X - b.X) >= Width || Math.Abs(a.Y - b.Y) >= Height,
                    $"箱 {a.Id} と {b.Id} が重なっています．");
            }
        }
    }

    // 箱と線が，そのまま計画になる．並びは PlanLayout（出す側が左）
    [Fact]
    public void Build_BoxesAndLink()
    {
        var result = Build(Import([Furnace, Press], new ImportLink(0, 1, "Sample_Plate")));

        Assert.Equal((2, 1, 0, 0), (result.Boxes, result.Links, result.DroppedBoxes, result.DroppedLinks));
        var nodes = result.Plan.Nodes.Cast<MachineNode>().ToList();
        Assert.Equal(["Sample_Furnace/Sample_Smelt×4", "Sample_Press/Sample_Shape×2"],
            nodes.Select(node => $"{node.BuildingId}/{node.RecipeId}×{node.Count}"));
        Assert.Equal(
            [new PlanLink(new PortRef(nodes[0].Id, "Sample_Plate"), new PortRef(nodes[1].Id, "Sample_Plate"))],
            result.Plan.Links);
        Assert.True(nodes[0].X < nodes[1].X);
        AssertNoOverlap(result.Plan);
    }

    // 集落とラインの入力は空のまま
    [Fact]
    public void Build_SettlementAndChainStayEmpty()
    {
        var plan = Build(Import([Furnace])).Plan;

        Assert.Equal(Plan.Empty.Settlement, plan.Settlement);
        Assert.Equal(Plan.Empty.Chain, plan.Chain);
    }

    // データに無い建物の箱は捨て，その線も捨てる
    [Fact]
    public void Build_UnknownBuilding()
    {
        var result = Build(Import(
            [new ImportBox("Sample_Gone", "Sample_Smelt", 1), Furnace, Press],
            new ImportLink(0, 2, "Sample_Plate"), new ImportLink(1, 2, "Sample_Plate")));

        Assert.Equal((2, 1, 1, 1), (result.Boxes, result.Links, result.DroppedBoxes, result.DroppedLinks));

        // 残った線は，番号がずれずに，残った 2 つの箱を結ぶ
        var link = Assert.Single(result.Plan.Links);
        Assert.Equal("Sample_Furnace", ((MachineNode)result.Plan.FindNode(link.From.NodeId)!).BuildingId);
        Assert.Equal("Sample_Press", ((MachineNode)result.Plan.FindNode(link.To.NodeId)!).BuildingId);
    }

    // 建物はあるが，レシピがその建物のものでない
    [Theory]
    [InlineData("Sample_Shape")]
    [InlineData("Sample_Gone")]
    public void Build_RecipeNotOfBuilding(string recipeId)
    {
        var result = Build(Import(
            [new ImportBox("Sample_Furnace", recipeId, 1), Press], new ImportLink(0, 1, "Sample_Plate")));

        Assert.Equal((1, 0, 1, 1), (result.Boxes, result.Links, result.DroppedBoxes, result.DroppedLinks));
        Assert.Empty(result.Plan.Links);
    }

    // 出す箱の出力にない製品と，受ける箱の入力にない製品の線は捨てる
    [Theory]
    [InlineData("Sample_Rod")]      // どちらの側にも合わない（出す側の出力にない）
    [InlineData("Sample_Slag")]     // 出す側の出力にはあるが，受ける側の入力にない
    [InlineData("Sample_Gone")]
    public void Build_ProductNotInRecipes(string productId)
    {
        var result = Build(Import([Furnace, Press], new ImportLink(0, 1, productId)));

        Assert.Equal((2, 0, 0, 1), (result.Boxes, result.Links, result.DroppedBoxes, result.DroppedLinks));
        Assert.Empty(result.Plan.Links);
    }

    // 受ける側の入力にはあるが，出す側の出力にない製品も捨てる
    [Fact]
    public void Build_ProductNotInSourceOutputs()
    {
        var result = Build(Import([Press, Press], new ImportLink(0, 1, "Sample_Plate")));

        Assert.Equal((2, 0, 0, 1), (result.Boxes, result.Links, result.DroppedBoxes, result.DroppedLinks));
    }

    // 足せない線（同じ箱，2 本目の同じ線，番号が範囲の外）は捨てる
    [Fact]
    public void Build_LinksThatCannotBeAdded()
    {
        var result = Build(Import([Furnace, Press],
            new ImportLink(0, 1, "Sample_Plate"), new ImportLink(0, 1, "Sample_Plate"),
            new ImportLink(0, 0, "Sample_Plate"), new ImportLink(0, 5, "Sample_Plate"),
            new ImportLink(-1, 1, "Sample_Plate")));

        Assert.Equal((2, 1, 0, 4), (result.Boxes, result.Links, result.DroppedBoxes, result.DroppedLinks));
    }

    // 全部落ちれば，箱の無い計画
    [Fact]
    public void Build_AllDropped()
    {
        var result = Build(Import(
            [new ImportBox("Sample_Gone", "Sample_Smelt", 1), new ImportBox("Sample_Lost", "Sample_Shape", 1)],
            new ImportLink(0, 1, "Sample_Plate")));

        Assert.Equal((0, 0, 2, 1), (result.Boxes, result.Links, result.DroppedBoxes, result.DroppedLinks));
        Assert.Empty(result.Plan.Nodes);
        Assert.Empty(result.Plan.Links);
    }

    // 同じ（建物，レシピ）の箱が 2 つあれば，別々の箱として置く
    [Fact]
    public void Build_SameBoxTwice()
    {
        var result = Build(Import([Furnace, Furnace]));

        Assert.Equal(2, result.Boxes);
        Assert.Equal(2, result.Plan.Nodes.Select(node => node.Id).Distinct().Count());
        AssertNoOverlap(result.Plan);
    }

    // 同じ入力なら，同じ計画（箱の ID も位置も）
    [Fact]
    public void Build_IsDeterministic()
    {
        var import = Import([Furnace, Press, Furnace],
            new ImportLink(0, 1, "Sample_Plate"), new ImportLink(2, 1, "Sample_Plate"));

        var first = Build(import).Plan;
        var second = Build(import).Plan;

        Assert.Equal(first.Nodes, second.Nodes);
        Assert.Equal(first.Links, second.Links);
    }

    // いちばん大きい台数でも，計画ファイルに書いて読み戻せる
    [Fact]
    public void Build_LargestCountSurvivesPlanFile()
    {
        var plan = Build(Import([Furnace with { Count = int.MaxValue }])).Plan;

        var loaded = PlanFile.Deserialize(
            PlanFile.Serialize(new PlanDocument(plan, Data.GameName, PlanView.Default))).Plan;

        Assert.Equal(int.MaxValue, Assert.IsType<MachineNode>(Assert.Single(loaded.Nodes)).Count);
    }
}
