using System.Diagnostics;

namespace YuukaDev.FactoryPlanner.Core.Tests;

public class FactoryImportAssemblerTests
{
    private static readonly DateTime Now = new(2027, 1, 2, 12, 34, 56, DateTimeKind.Utc);

    private readonly RawSelection _selection = new();

    // ---- 組み立ての補助 ----

    private RawSelectionEntity Entity(int id, RawEntityKind kind, string protoId, bool inArea = true)
    {
        var entity = new RawSelectionEntity { Id = id, Kind = kind, ProtoId = protoId, InArea = inArea };
        _selection.Entities.Add(entity);
        return entity;
    }

    private RawSelectionEntity Machine(int id, string protoId, params string[] recipeIds) =>
        With(Entity(id, RawEntityKind.Machine, protoId), recipeIds);

    private RawSelectionEntity OutsideMachine(int id, string protoId, params string[] recipeIds) =>
        With(Entity(id, RawEntityKind.Machine, protoId, inArea: false), recipeIds);

    private static RawSelectionEntity With(RawSelectionEntity entity, string[] recipeIds)
    {
        entity.RecipeIds.AddRange(recipeIds);
        return entity;
    }

    private RawSelectionEntity Belt(int id, bool inArea = true) =>
        Entity(id, RawEntityKind.Connector, "Sample_Belt", inArea);

    // 入力と出力は "Sample_Ore,Sample_Fuel" のように書く
    private void Recipe(string id, string inputs, string outputs)
    {
        var recipe = new RawSelectionRecipe();
        recipe.InputProductIds.AddRange(inputs.Split(',', StringSplitOptions.RemoveEmptyEntries));
        recipe.OutputProductIds.AddRange(outputs.Split(',', StringSplitOptions.RemoveEmptyEntries));
        _selection.Recipes[id] = recipe;
    }

    // from の出口を to の入口へつなぐ．返すのは from の出口
    private static RawSelectionPort Connect(RawSelectionEntity from, RawSelectionEntity to)
    {
        var output = new RawSelectionPort { Role = RawPortRole.Output, ConnectedEntityId = to.Id };
        from.Ports.Add(output);
        to.Ports.Add(new RawSelectionPort { Role = RawPortRole.Input, ConnectedEntityId = from.Id });
        return output;
    }

    // Sample_Smelt（鉱石 → 板）と Sample_Shape（板 → 棒）
    private void SmeltAndShape()
    {
        Recipe("Sample_Smelt", "Sample_Ore", "Sample_Plate");
        Recipe("Sample_Shape", "Sample_Plate", "Sample_Rod");
    }

    private RawSelectionEntity Furnace(int id) => Machine(id, "Sample_Furnace", "Sample_Smelt");

    private RawSelectionEntity Press(int id) => Machine(id, "Sample_Press", "Sample_Shape");

    private FactoryImportDto Assemble() => FactoryImportAssembler.Assemble(_selection, Now);

    private static string[] BoxesOf(FactoryImportDto import) =>
        [.. import.Boxes.Select(box => $"{box.BuildingId}/{box.RecipeId}×{box.Count}")];

    // 線を "出す箱のレシピ>受ける箱のレシピ:製品" にする
    private static string[] LinksOf(FactoryImportDto import) =>
        [.. import.Links.Select(link =>
            $"{import.Boxes[link.From].RecipeId}>{import.Boxes[link.To].RecipeId}:{link.ProductId}")];

    private const string SmeltToShape = "Sample_Smelt>Sample_Shape:Sample_Plate";

    // ---- 箱 ----

    // 同じ種類 × 同じレシピの機械は，1 つの箱
    [Fact]
    public void Boxes_SameMachineAndRecipeAreOneBox()
    {
        Furnace(1);
        Furnace(2);
        Furnace(3);

        Assert.Equal(["Sample_Furnace/Sample_Smelt×3"], BoxesOf(Assemble()));
    }

    // 建物の種類かレシピが違えば別の箱．順は（建物，レシピ）の序数の順
    [Fact]
    public void Boxes_AreOrderedByBuildingAndRecipe()
    {
        Machine(1, "Sample_b", "Sample_a");
        Machine(2, "Sample_a", "Sample_b");
        Machine(3, "Sample_a", "Sample_B");
        Machine(4, "Sample_B", "Sample_z");

        Assert.Equal(
            ["Sample_B/Sample_z×1", "Sample_a/Sample_B×1", "Sample_a/Sample_b×1", "Sample_b/Sample_a×1"],
            BoxesOf(Assemble()));
    }

    // 複数レシピの機械は，1 台をレシピの数で割る．レシピ 2 つの機械 4 台 → 2 台ずつ
    [Fact]
    public void Boxes_TwoRecipesFourMachines()
    {
        for (var id = 1; id <= 4; id++)
        {
            Machine(id, "Sample_Mixer", "Sample_a", "Sample_b");
        }

        var import = Assemble();

        Assert.Equal(["Sample_Mixer/Sample_a×2", "Sample_Mixer/Sample_b×2"], BoxesOf(import));
        Assert.Equal(4, import.Report.MachinesWithSeveralRecipes);
    }

    // 端数は分数で足すので，誤差で 1 台多くならない（double や decimal では，6 分の 1 を 6 回足すと 1 を超えうる）
    [Theory]
    [InlineData(3, 3)]
    [InlineData(6, 6)]
    [InlineData(7, 6)]
    [InlineData(7, 7)]
    [InlineData(11, 11)]
    public void Boxes_SharesAreExact(int recipes, int machines)
    {
        var recipeIds = Enumerable.Range(0, recipes).Select(i => $"Sample_{i:00}").ToArray();
        for (var id = 1; id <= machines; id++)
        {
            Machine(id, "Sample_Mixer", recipeIds);
        }

        var import = Assemble();

        Assert.Equal(recipes, import.Boxes.Count);
        Assert.All(import.Boxes, box => Assert.Equal(1, box.Count));
    }

    // 分母の違う端数の合計が，ちょうど 1（1/2 + 1/3 + 1/6）
    [Fact]
    public void Boxes_MixedSharesSumToOne()
    {
        Machine(1, "Sample_Mixer", "Sample_a", "Sample_b");
        Machine(2, "Sample_Mixer", "Sample_a", "Sample_c", "Sample_d");
        Machine(3, "Sample_Mixer", "Sample_a", "Sample_e", "Sample_f", "Sample_g", "Sample_h", "Sample_i");

        Assert.Equal(1, Assemble().Boxes.Single(box => box.RecipeId == "Sample_a").Count);
    }

    // 合計は切り上げる（1.5 → 2，0.5 → 1）
    [Fact]
    public void Boxes_SharesRoundUp()
    {
        Machine(1, "Sample_Mixer", "Sample_a", "Sample_b");
        Machine(2, "Sample_Mixer", "Sample_a");

        Assert.Equal(["Sample_Mixer/Sample_a×2", "Sample_Mixer/Sample_b×1"], BoxesOf(Assemble()));
    }

    // 同じレシピが 2 回入っていても，1 つと数える
    [Fact]
    public void Boxes_RepeatedRecipeIsOne()
    {
        Machine(1, "Sample_Mixer", "Sample_a", "Sample_a");

        var import = Assemble();

        Assert.Equal(["Sample_Mixer/Sample_a×1"], BoxesOf(import));
        Assert.Equal(0, import.Report.MachinesWithSeveralRecipes);
    }

    // 四角の外の機械は，箱にも報告にも入らない
    [Fact]
    public void Boxes_OutsideMachinesAreIgnored()
    {
        OutsideMachine(1, "Sample_Furnace", "Sample_Smelt");
        OutsideMachine(2, "Sample_Furnace");
        OutsideMachine(3, "Sample_Mixer", "Sample_a", "Sample_b");
        Entity(4, RawEntityKind.Other, "Sample_Reactor", inArea: false);

        var import = Assemble();

        Assert.Empty(import.Boxes);
        Assert.Empty(import.Links);
        Assert.Equal(0, import.Report.MachinesWithoutRecipe);
        Assert.Equal(0, import.Report.MachinesWithSeveralRecipes);
        Assert.Empty(import.Report.OtherBuildings);
    }

    // レシピの無い機械は数だけ．機械でない建物は種類ごとに数える（通すだけの建物は数えない）
    [Fact]
    public void Report_CountsWhatIsNotBoxed()
    {
        Machine(1, "Sample_Furnace");
        Machine(2, "Sample_Press");
        Entity(3, RawEntityKind.Other, "Sample_b");
        Entity(4, RawEntityKind.Other, "Sample_B");
        Entity(5, RawEntityKind.Other, "Sample_b");
        Belt(6);

        var report = Assemble().Report;

        Assert.Equal(2, report.MachinesWithoutRecipe);
        Assert.Equal(["Sample_B×1", "Sample_b×2"], report.OtherBuildings.Select(b => $"{b.Id}×{b.Count}"));
        Assert.False(report.Truncated);
    }

    // 何も無ければ，箱も線も無い
    [Fact]
    public void Assemble_Empty()
    {
        var import = Assemble();

        Assert.Empty(import.Boxes);
        Assert.Empty(import.Links);
        Assert.Empty(import.Report.OtherBuildings);
    }

    // 時刻は UTC の ISO 8601．上限に当たった印は，そのまま写す
    [Fact]
    public void Assemble_TimeAndTruncated()
    {
        _selection.Truncated = true;

        var import = Assemble();

        Assert.Equal("2027-01-02T12:34:56Z", import.CreatedAtUtc);
        Assert.Equal(1, import.FormatVersion);
        Assert.True(import.Report.Truncated);
    }

    // 同じ番号の建物が 2 つあれば，最初の 1 つを使う
    [Fact]
    public void Assemble_DuplicateEntityId()
    {
        Machine(1, "Sample_Furnace", "Sample_Smelt");
        Machine(1, "Sample_Press", "Sample_Shape");
        Entity(1, RawEntityKind.Other, "Sample_Reactor");

        var import = Assemble();

        Assert.Equal(["Sample_Furnace/Sample_Smelt×1"], BoxesOf(import));
        Assert.Empty(import.Report.OtherBuildings);
    }

    // ---- 線 ----

    // 機械 → コンベア → 機械 で 1 本
    [Fact]
    public void Links_ThroughBelt()
    {
        SmeltAndShape();
        var furnace = Furnace(1);
        var belt = Belt(2);
        var press = Press(3);
        Connect(furnace, belt);
        Connect(belt, press);

        Assert.Equal([SmeltToShape], LinksOf(Assemble()));
    }

    // 機械どうしが直につながる
    [Fact]
    public void Links_Direct()
    {
        SmeltAndShape();
        Connect(Furnace(1), Press(2));

        Assert.Equal([SmeltToShape], LinksOf(Assemble()));
    }

    // 分岐で 2 つの機械へ → 2 本
    [Fact]
    public void Links_Branch()
    {
        SmeltAndShape();
        Recipe("Sample_Roll", "Sample_Plate", "Sample_Sheet");
        var splitter = Belt(2);
        Connect(Furnace(1), splitter);
        Connect(splitter, Press(3));
        Connect(splitter, Machine(4, "Sample_Roller", "Sample_Roll"));

        Assert.Equal(["Sample_Smelt>Sample_Shape:Sample_Plate", "Sample_Smelt>Sample_Roll:Sample_Plate"],
            LinksOf(Assemble()));
    }

    // 合流で 2 つの機械から → 2 本
    [Fact]
    public void Links_Merge()
    {
        SmeltAndShape();
        Recipe("Sample_Recast", "Sample_Scrap", "Sample_Plate");
        var merger = Belt(3);
        Connect(Furnace(1), merger);
        Connect(Machine(2, "Sample_Caster", "Sample_Recast"), merger);
        Connect(merger, Press(4));

        Assert.Equal(["Sample_Recast>Sample_Shape:Sample_Plate", "Sample_Smelt>Sample_Shape:Sample_Plate"],
            LinksOf(Assemble()));
    }

    // 輪になった道（分岐 → コンベア → 合流 → 同じ分岐）でも終わり，線は重ならない
    [Fact]
    public void Links_Loop()
    {
        SmeltAndShape();
        var furnace = Furnace(1);
        var merger = Belt(2);
        var splitter = Belt(3);
        var back = Belt(4);
        Connect(furnace, merger);
        Connect(merger, splitter);
        Connect(splitter, back);
        Connect(back, merger);
        Connect(splitter, Press(5));

        Assert.Equal([SmeltToShape], LinksOf(Assemble()));
    }

    // 四角の外を回る道もたどる
    [Fact]
    public void Links_RouteOutsideArea()
    {
        SmeltAndShape();
        var furnace = Furnace(1);
        var first = Belt(2, inArea: false);
        var second = Belt(3, inArea: false);
        Connect(furnace, first);
        Connect(first, second);
        Connect(second, Press(4));

        Assert.Equal([SmeltToShape], LinksOf(Assemble()));
    }

    // 倉庫は通すだけ
    [Fact]
    public void Links_ThroughStorage()
    {
        SmeltAndShape();
        var furnace = Furnace(1);
        var storage = Entity(2, RawEntityKind.Connector, "Sample_Storage");
        var press = Press(3);
        Connect(furnace, storage);
        Connect(storage, press);

        var import = Assemble();

        Assert.Equal([SmeltToShape], LinksOf(import));
        Assert.Empty(import.Report.OtherBuildings);
    }

    // 着いた機械の口が入口でなければ，線にしない
    [Fact]
    public void Links_TargetPortIsNotInput()
    {
        SmeltAndShape();
        var furnace = Furnace(1);
        var belt = Belt(2);
        var press = Press(3);
        Connect(furnace, belt);
        belt.Ports.Add(new RawSelectionPort { Role = RawPortRole.Output, ConnectedEntityId = press.Id });
        press.Ports.Add(new RawSelectionPort { Role = RawPortRole.Output, ConnectedEntityId = belt.Id });

        Assert.Empty(Assemble().Links);
    }

    // 入口があっても，つながった先が直前の建物でなければ，線にしない
    [Fact]
    public void Links_TargetInputIsFromAnotherBuilding()
    {
        SmeltAndShape();
        var furnace = Furnace(1);
        var press = Press(2);
        furnace.Ports.Add(new RawSelectionPort { Role = RawPortRole.Output, ConnectedEntityId = press.Id });
        press.Ports.Add(new RawSelectionPort { Role = RawPortRole.Input, ConnectedEntityId = 99 });

        Assert.Empty(Assemble().Links);
    }

    // 四角の外の機械に着いたら，線にしない（その先へも進まない）
    [Fact]
    public void Links_TargetOutsideArea()
    {
        SmeltAndShape();
        var outside = OutsideMachine(2, "Sample_Press", "Sample_Shape");
        Connect(Furnace(1), outside);
        Connect(outside, Press(3));

        Assert.Empty(Assemble().Links);
    }

    // 箱にならない機械や，ほかの建物は，通り抜けない
    [Theory]
    [InlineData(RawEntityKind.Machine)]
    [InlineData(RawEntityKind.Other)]
    public void Links_StopAtOtherBuildings(RawEntityKind kind)
    {
        SmeltAndShape();
        var middle = Entity(2, kind, "Sample_Middle");
        Connect(Furnace(1), middle);
        Connect(middle, Press(3));

        Assert.Empty(Assemble().Links);
    }

    // 箱の機械は，入口に着いたら止まる（通り抜けない）
    [Fact]
    public void Links_StopAtBoxedMachine()
    {
        SmeltAndShape();
        Recipe("Sample_Sort", "Sample_Plate", "Sample_Plate");
        var sorter = Machine(2, "Sample_Checker", "Sample_Sort");
        Connect(Furnace(1), sorter);
        Connect(sorter, Press(3));

        Assert.Equal(["Sample_Sort>Sample_Shape:Sample_Plate", "Sample_Smelt>Sample_Sort:Sample_Plate"],
            LinksOf(Assemble()));
    }

    // 出力と入力に同じ製品が無ければ，線にしない
    [Fact]
    public void Links_NoCommonProduct()
    {
        Recipe("Sample_Smelt", "Sample_Ore", "Sample_Plate");
        Recipe("Sample_Shape", "Sample_Wire", "Sample_Rod");
        Connect(Furnace(1), Press(2));

        Assert.Empty(Assemble().Links);
    }

    // 入出力の分からないレシピは，線にしない
    [Fact]
    public void Links_UnknownRecipe()
    {
        Recipe("Sample_Smelt", "Sample_Ore", "Sample_Plate");
        Connect(Furnace(1), Press(2));

        Assert.Empty(Assemble().Links);
    }

    // 出発の口を通れる製品だけが線になる
    [Fact]
    public void Links_AllowedProducts()
    {
        Recipe("Sample_Smelt", "Sample_Ore", "Sample_Plate,Sample_Slag");
        Recipe("Sample_Shape", "Sample_Plate,Sample_Slag", "Sample_Rod");
        Connect(Furnace(1), Press(2)).AllowedProductIds = ["Sample_Slag"];

        Assert.Equal(["Sample_Smelt>Sample_Shape:Sample_Slag"], LinksOf(Assemble()));
    }

    // 通れる製品が空なら，何も通れない
    [Fact]
    public void Links_NothingAllowed()
    {
        SmeltAndShape();
        Connect(Furnace(1), Press(2)).AllowedProductIds = [];

        Assert.Empty(Assemble().Links);
    }

    // 同じ箱の機械どうしは，線にしない
    [Fact]
    public void Links_SameBox()
    {
        Recipe("Sample_Loop", "Sample_Water", "Sample_Water");
        Connect(Machine(1, "Sample_Cooler", "Sample_Loop"), Machine(2, "Sample_Cooler", "Sample_Loop"));

        var import = Assemble();

        Assert.Single(import.Boxes);
        Assert.Empty(import.Links);
    }

    // 複数レシピの機械は，レシピごとの箱から線が出る（受ける側も同じ）
    [Fact]
    public void Links_MultiRecipeMachines()
    {
        Recipe("Sample_a", "", "Sample_Iron");
        Recipe("Sample_b", "", "Sample_Copper");
        Recipe("Sample_c", "Sample_Iron", "Sample_Rod");
        Recipe("Sample_d", "Sample_Copper", "Sample_Wire");
        Connect(Machine(1, "Sample_Maker", "Sample_a", "Sample_b"), Machine(2, "Sample_User", "Sample_c", "Sample_d"));

        Assert.Equal(["Sample_a>Sample_c:Sample_Iron", "Sample_b>Sample_d:Sample_Copper"], LinksOf(Assemble()));
    }

    // 同じ組の機械が何台あっても，線は 1 本
    [Fact]
    public void Links_AreMerged()
    {
        SmeltAndShape();
        var belt = Belt(10);
        Connect(Furnace(1), belt);
        Connect(Furnace(2), belt);
        Connect(belt, Press(3));
        Connect(belt, Press(4));

        Assert.Equal([SmeltToShape], LinksOf(Assemble()));
    }

    // 線の順は（出す箱，受ける箱，製品）
    [Fact]
    public void Links_AreOrdered()
    {
        Recipe("Sample_a", "", "Sample_y,Sample_X");
        Recipe("Sample_b", "Sample_y,Sample_X", "");
        Recipe("Sample_c", "Sample_y", "");
        var splitter = Belt(9);
        Connect(Machine(3, "Sample_M", "Sample_a"), splitter);
        Connect(splitter, Machine(1, "Sample_M", "Sample_c"));
        Connect(splitter, Machine(2, "Sample_M", "Sample_b"));

        Assert.Equal(
            ["Sample_a>Sample_b:Sample_X", "Sample_a>Sample_b:Sample_y", "Sample_a>Sample_c:Sample_y"],
            LinksOf(Assemble()));
    }

    // つながっていない口と，無い建物へつながる口は無視する
    [Fact]
    public void Links_IgnoreDanglingPorts()
    {
        SmeltAndShape();
        var furnace = Furnace(1);
        var press = Press(2);
        furnace.Ports.Add(new RawSelectionPort { Role = RawPortRole.None });
        furnace.Ports.Add(new RawSelectionPort { Role = RawPortRole.Output });
        furnace.Ports.Add(new RawSelectionPort { Role = RawPortRole.Output, ConnectedEntityId = 99 });
        Connect(furnace, press);

        Assert.Equal([SmeltToShape], LinksOf(Assemble()));
    }

    // ---- 出発の口をまとめてたどっても，結果が変わらないこと ----

    // 同じ箱の機械でも，口を通れる製品が違えば，行き先ごとの製品は混ざらない
    [Fact]
    public void Links_SameBoxDifferentAllowedProducts()
    {
        Recipe("Sample_Smelt", "Sample_Ore", "Sample_Plate,Sample_Slag");
        Recipe("Sample_Shape", "Sample_Plate,Sample_Slag", "Sample_Rod");
        Recipe("Sample_Roll", "Sample_Plate,Sample_Slag", "Sample_Sheet");
        Recipe("Sample_Pack", "Sample_Plate,Sample_Slag", "Sample_Box");
        Connect(Furnace(1), Press(11)).AllowedProductIds = ["Sample_Plate"];
        Connect(Furnace(2), Machine(12, "Sample_Roller", "Sample_Roll")).AllowedProductIds = ["Sample_Slag"];
        Connect(Furnace(3), Machine(13, "Sample_Packer", "Sample_Pack")).AllowedProductIds = [];

        // 順と重なりが違っても，同じ製品の集まり
        Connect(Furnace(4), Press(14)).AllowedProductIds = ["Sample_Plate", "Sample_Plate"];

        Assert.Equal(["Sample_Smelt>Sample_Shape:Sample_Plate", "Sample_Smelt>Sample_Roll:Sample_Slag"],
            LinksOf(Assemble()));
    }

    // 通れる製品が分からない口と，絞られた口は，別に扱う
    [Fact]
    public void Links_SameBoxAllowedAndUnknown()
    {
        Recipe("Sample_Smelt", "Sample_Ore", "Sample_Plate,Sample_Slag");
        Recipe("Sample_Shape", "Sample_Plate,Sample_Slag", "Sample_Rod");
        Recipe("Sample_Roll", "Sample_Plate,Sample_Slag", "Sample_Sheet");
        Connect(Furnace(1), Press(11)).AllowedProductIds = ["Sample_Slag"];
        Connect(Furnace(2), Machine(12, "Sample_Roller", "Sample_Roll"));

        Assert.Equal(
            [
                "Sample_Smelt>Sample_Shape:Sample_Slag",
                "Sample_Smelt>Sample_Roll:Sample_Plate",
                "Sample_Smelt>Sample_Roll:Sample_Slag",
            ],
            LinksOf(Assemble()));
    }

    // 建物の種類かレシピの組が違う機械の行き先は，混ざらない
    [Fact]
    public void Links_DifferentSourcesKeepTheirTargets()
    {
        Recipe("Sample_a", "", "Sample_Plate");
        Recipe("Sample_b", "", "Sample_Plate");
        Recipe("Sample_c", "Sample_Plate", "");
        Recipe("Sample_d", "Sample_Plate", "");
        Recipe("Sample_e", "Sample_Plate", "");
        Connect(Machine(1, "Sample_Maker", "Sample_a"), Machine(11, "Sample_User", "Sample_c"));
        Connect(Machine(2, "Sample_Maker", "Sample_a", "Sample_b"), Machine(12, "Sample_User", "Sample_d"));
        Connect(Machine(3, "Sample_Other", "Sample_a"), Machine(13, "Sample_User", "Sample_e"));

        var import = Assemble();

        Assert.Equal(
            [
                "Sample_Maker/Sample_a>Sample_c",
                "Sample_Maker/Sample_a>Sample_d",
                "Sample_Maker/Sample_b>Sample_d",
                "Sample_Other/Sample_a>Sample_e",
            ],
            import.Links.Select(link =>
                $"{import.Boxes[link.From].BuildingId}/{import.Boxes[link.From].RecipeId}>{import.Boxes[link.To].RecipeId}"));
    }

    // 分岐・合流・輪・四角の外を通る共用の道．別の箱が同じ道を通っても，それぞれの線になる
    [Fact]
    public void Links_SharedBusWithBranchesAndLoop()
    {
        SmeltAndShape();
        Recipe("Sample_Recast", "Sample_Scrap", "Sample_Plate");
        Recipe("Sample_Roll", "Sample_Plate", "Sample_Sheet");
        var merger = Belt(20);
        var outside = Belt(21, inArea: false);
        var splitter = Belt(22, inArea: false);
        var back = Belt(23);
        Connect(Furnace(1), merger);
        Connect(Furnace(2), merger);
        Connect(Machine(3, "Sample_Caster", "Sample_Recast"), outside);
        Connect(merger, outside);
        Connect(outside, splitter);
        Connect(splitter, back);
        Connect(back, merger);
        Connect(splitter, Press(11));
        Connect(back, Machine(12, "Sample_Roller", "Sample_Roll"));

        // Furnace 3 は，共用の道を通らず，別の行き先へ直につながる
        Recipe("Sample_Pack", "Sample_Plate", "Sample_Box");
        Connect(Furnace(4), Machine(13, "Sample_Packer", "Sample_Pack"));

        var import = Assemble();

        Assert.Equal(
            [
                "Sample_Caster/Sample_Recast×1", "Sample_Furnace/Sample_Smelt×3", "Sample_Packer/Sample_Pack×1",
                "Sample_Press/Sample_Shape×1", "Sample_Roller/Sample_Roll×1",
            ],
            BoxesOf(import));
        Assert.Equal(
            [
                "Sample_Recast>Sample_Shape:Sample_Plate",
                "Sample_Recast>Sample_Roll:Sample_Plate",
                "Sample_Smelt>Sample_Pack:Sample_Plate",
                "Sample_Smelt>Sample_Shape:Sample_Plate",
                "Sample_Smelt>Sample_Roll:Sample_Plate",
            ],
            LinksOf(import));
    }

    // 着いた機械の入口は，つながり 1 本ごとに確かめる．合わないつながりで先に着いても，合うつながりがあれば線になる．
    // 同じ箱の別の機械の入口があっても，合わないつながりは線にならない
    [Fact]
    public void Links_ArrivalIsCheckedPerConnection()
    {
        SmeltAndShape();
        Recipe("Sample_Roll", "Sample_Plate", "Sample_Sheet");
        var first = Furnace(1);
        var second = Furnace(2);
        var press = Press(11);
        var roller = Machine(12, "Sample_Roller", "Sample_Roll");
        first.Ports.Add(new RawSelectionPort { Role = RawPortRole.Output, ConnectedEntityId = press.Id });
        first.Ports.Add(new RawSelectionPort { Role = RawPortRole.Output, ConnectedEntityId = roller.Id });
        Connect(second, press);
        roller.Ports.Add(new RawSelectionPort { Role = RawPortRole.Input, ConnectedEntityId = 99 });

        Assert.Equal([SmeltToShape], LinksOf(Assemble()));
    }

    // 手間が「出口の口の数 × 通すだけの建物の数」にならないこと（同じ箱の口は，まとめて 1 回たどる）．
    // 口ごとにたどると 5000 万歩になって，時間の上限を大きく超える．まとめれば 5 万歩ほど．
    // 上限は，遅い CI の実行環境でも落ちないように 5 秒にする（口ごとにたどる前の作りは 8.7 秒かかるので，区別できる）
    [Fact]
    public void Links_ManyMachinesOnOneLongBus()
    {
        const int Machines = 1_000;
        const int Belts = 50_000;
        const int FirstBelt = 10_000;
        SmeltAndShape();
        var belts = Enumerable.Range(0, Belts).Select(i => Belt(FirstBelt + i)).ToList();
        for (var i = 1; i < Belts; i++)
        {
            Connect(belts[i - 1], belts[i]);
        }

        for (var id = 1; id <= Machines; id++)
        {
            Connect(Furnace(id), belts[0]);
        }

        Connect(belts[^1], Press(Machines + 1));

        var watch = Stopwatch.StartNew();
        var import = Assemble();
        watch.Stop();

        Assert.Equal([SmeltToShape], LinksOf(import));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"時間がかかりすぎます: {watch.Elapsed}");
    }

    // まとめた結果は，書き手と読み手を通る
    [Fact]
    public void Assemble_CanBeReadBack()
    {
        SmeltAndShape();
        Connect(Furnace(1), Press(2));

        var import = FactoryImportReader.Read(FactoryImportJsonWriter.Write(Assemble()));

        Assert.Equal(Now, import.CreatedAtUtc);
        Assert.Equal(
            [new ImportBox("Sample_Furnace", "Sample_Smelt", 1), new ImportBox("Sample_Press", "Sample_Shape", 1)],
            import.Boxes);
        Assert.Equal([new ImportLink(0, 1, "Sample_Plate")], import.Links);
    }
}
