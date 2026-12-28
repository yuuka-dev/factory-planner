namespace YuukaDev.FactoryPlanner.Core.Tests;

public class PlanCalculatorTests
{
    private static readonly Dataset Data = TestData.MakeDataset(
        TestData.MakeBuilding("Smelter", 6, TestData.MakeRecipe("Smelt", 300, "Ore:12, Fuel:3", "Melt:9, Dross:3, Fume:6")),      // 1 台: 24, 6 → 18, 6, 12
        TestData.MakeBuilding("Caster", 2, TestData.MakeRecipe("Cast", 400, "Melt:8", "Plate:8", electricityKw: 40)),             // 1 台: 12 → 12
        TestData.MakeBuilding("Bench", 4, TestData.MakeRecipe("Assemble", 200, "Plate:5", "Part:4", electricityKw: 60)),          // 1 台: 15 → 12
        TestData.MakeBuilding("Vent", 0, TestData.MakeRecipe("VentFume", 200, "Fume:15", "Haze:5", disposal: true)),              // 1 台: 45 → 15
        TestData.MakeBuilding("Dynamo", 1, TestData.MakeRecipe("Generate", 100, "Torque:500!", "", generatedKw: 450)),
        TestData.MakeBuilding("Mixer", 2, TestData.MakeRecipe("Mix", 240, "Water:10", "Gel:6, Lump:?")),
        TestData.MakeBuilding("LoopA", 1, TestData.MakeRecipe("XtoY", 100, "X:10", "Y:10")),
        TestData.MakeBuilding("LoopB", 1, TestData.MakeRecipe("YtoX", 100, "Y:10", "X:10")));

    private static Rational R(long n, long d = 1) => new(n, d);
    private static MachineNode Machine(string id, string building, string recipe, int count) => new(id, building, recipe, count, 0, 0);
    private static ManualNode Manual(string id, string inputs, string outputs) => new(id, id, Items(inputs), Items(outputs), 0, 0);

    // "Ore:48, Fuel:2.5" → 手入力の行
    private static ImmutableList<ManualItem> Items(string text) => text.Length == 0
        ? ImmutableList<ManualItem>.Empty
        : text.Split(',').Select(part => part.Trim().Split(':')).Select(p => new ManualItem(p[0], decimal.Parse(p[1], CultureInfo.InvariantCulture))).ToImmutableList();

    private static PlanLink Link(string from, string to, string product) => new(new PortRef(from, product), new PortRef(to, product));
    private static Plan PlanOf(PlanNode[] nodes, params PlanLink[] links) => new(nodes.ToImmutableList(), links.ToImmutableList());
    private static PortResult In(CalcResult result, string node, string product) => result.Nodes[node].Inputs.Single(p => p.ProductId == product);
    private static PortResult Out(CalcResult result, string node, string product) => result.Nodes[node].Outputs.Single(p => p.ProductId == product);

    // 見本と同じ形の計画: 鉱山（手入力）→ 炉 ×2 → 鋳型 ×4 → 作業台 ×3，炉の煙 → 排気口 ×1
    private static Plan SamplePlan() => PlanOf(
        [Manual("mine", "", "Ore:48"), Machine("s", "Smelter", "Smelt", 2), Machine("c", "Caster", "Cast", 4), Machine("b", "Bench", "Assemble", 3), Machine("v", "Vent", "VentFume", 1)],
        Link("mine", "s", "Ore"), Link("s", "c", "Melt"), Link("c", "b", "Plate"), Link("s", "v", "Fume"));

    // 線の流量
    [Fact]
    public void SamplePlan_LinkFlows()
    {
        var result = PlanCalculator.Calculate(SamplePlan(), Data);
        Assert.Equal(new LinkResult(R(48), false), result.Links[Link("mine", "s", "Ore")]);
        Assert.Equal(new LinkResult(R(36), false), result.Links[Link("s", "c", "Melt")]);
        Assert.Equal(new LinkResult(R(45), false), result.Links[Link("c", "b", "Plate")]);
        Assert.Equal(new LinkResult(R(24), true), result.Links[Link("s", "v", "Fume")]);
    }

    // 口ごとの余り・不足・外から・余力
    [Fact]
    public void SamplePlan_PortStates()
    {
        var result = PlanCalculator.Calculate(SamplePlan(), Data);
        Assert.Equal(new PortResult("Ore", PortDirection.Input, R(48), PortState.Balanced, R(48), R(0), null), In(result, "s", "Ore"));
        Assert.Equal(new PortResult("Fuel", PortDirection.Input, R(12), PortState.External, R(0), R(12), null), In(result, "s", "Fuel"));
        Assert.Equal(new PortResult("Melt", PortDirection.Output, R(36), PortState.Balanced, R(36), R(0), null), Out(result, "s", "Melt"));
        Assert.Equal(new PortResult("Dross", PortDirection.Output, R(12), PortState.Surplus, R(0), R(12), null), Out(result, "s", "Dross"));
        Assert.Equal(new PortResult("Melt", PortDirection.Input, R(48), PortState.Shortage, R(36), R(12), new MoreMachinesHint("s", "Smelter", 1)), In(result, "c", "Melt"));
        Assert.Equal(new PortResult("Plate", PortDirection.Output, R(48), PortState.Surplus, R(45), R(3), null), Out(result, "c", "Plate"));
        Assert.Equal(new PortResult("Part", PortDirection.Output, R(36), PortState.Surplus, R(0), R(36), null), Out(result, "b", "Part"));
        Assert.Equal(new PortResult("Fume", PortDirection.Input, R(45), PortState.Headroom, R(24), R(21), null), In(result, "v", "Fume"));
        Assert.Equal(new PortResult("Haze", PortDirection.Output, R(15), PortState.Surplus, R(0), R(15), null), Out(result, "v", "Haze"));     // 仮想の製品も「余り」
        Assert.Equal(new PortResult("Ore", PortDirection.Output, R(48), PortState.Balanced, R(48), R(0), null), Out(result, "mine", "Ore"));
    }

    // 収支と合計
    [Fact]
    public void SamplePlan_BalanceAndTotals()
    {
        var result = PlanCalculator.Calculate(SamplePlan(), Data);
        Assert.Equal([new ShortageRow("Melt", R(12), R(36), R(48))], result.Balance.Shortages);
        Assert.Equal([new ExternalRow("Ore", R(0), R(48)), new ExternalRow("Fuel", R(12), R(0))], result.Balance.External);
        Assert.Equal([new SurplusRow("Part", R(36)), new SurplusRow("Haze", R(15)), new SurplusRow("Dross", R(12)), new SurplusRow("Plate", R(3))], result.Balance.Surplus);
        Assert.Equal([new DisposalRow("Fume", R(24), R(21))], result.Balance.Disposal);
        Assert.Equal(new Totals(10, 32, R(340), R(0)), result.Totals);      // 機械 2+4+3+1．労働者 12+8+12+0．電力 160+180
    }

    // 箱と線の並び順を入れ替えても，同じ結果
    [Fact]
    public void Result_DoesNotDependOnOrder()
    {
        var plan = SamplePlan();
        var shuffled = new Plan(plan.Nodes.Reverse(), plan.Links.Reverse());
        var a = PlanCalculator.Calculate(plan, Data);
        var b = PlanCalculator.Calculate(shuffled, Data);
        foreach (var node in plan.Nodes)
        {
            Assert.Equal(a.Nodes[node.Id].Inputs, b.Nodes[node.Id].Inputs);
            Assert.Equal(a.Nodes[node.Id].Outputs, b.Nodes[node.Id].Outputs);
        }

        foreach (var link in plan.Links)
        {
            Assert.Equal(a.Links[link], b.Links[link]);
        }

        Assert.Equal(a.Balance.Surplus, b.Balance.Surplus);
        Assert.Equal(a.Totals, b.Totals);
    }

    // 出口 2 つと入口 2 つがつながる網と，量が同じ収支の行がある計画でも，箱と線の並び順で結果は変わらない
    [Fact]
    public void Result_DoesNotDependOnOrder_WithSharedNetsAndTiedRows()
    {
        var plan = PlanOf(
            [Machine("s1", "Smelter", "Smelt", 1), Machine("s2", "Smelter", "Smelt", 2),     // Melt の出口 2 つ: 18 と 36
             Machine("c1", "Caster", "Cast", 3), Machine("c2", "Caster", "Cast", 4),         // Melt の入口 2 つ: 36 と 48
             Machine("v", "Vent", "VentFume", 1),
             Machine("a", "LoopA", "XtoY", 1), Manual("useY", "Y:70", ""),                   // Y の不足は 10
             Machine("b", "LoopB", "YtoX", 1), Manual("useX", "X:70", ""),                   // X の不足も 10
             Manual("m1", "Zeta:5", ""), Manual("m2", "Alpha:5", "")],                       // 外から 5 ずつ
            Link("s1", "c1", "Melt"), Link("s1", "c2", "Melt"), Link("s2", "c2", "Melt"), Link("s2", "v", "Fume"),
            Link("a", "useY", "Y"), Link("b", "useX", "X"));
        var shuffled = new Plan(plan.Nodes.Reverse(), plan.Links.Reverse());
        var a = PlanCalculator.Calculate(plan, Data);
        var b = PlanCalculator.Calculate(shuffled, Data);

        // 量が同じ行（不足の X・Y，外から要る X・Y と Alpha・Zeta）は，製品の ID の順
        Assert.Equal(["Melt", "X", "Y"], a.Balance.Shortages.Select(row => row.ProductId));
        Assert.Equal(["Ore", "X", "Y", "Fuel", "Alpha", "Zeta"], a.Balance.External.Select(row => row.ProductId));

        foreach (var node in plan.Nodes)
        {
            Assert.Equal(a.Nodes[node.Id].Status, b.Nodes[node.Id].Status);
            Assert.Equal(a.Nodes[node.Id].Inputs, b.Nodes[node.Id].Inputs);
            Assert.Equal(a.Nodes[node.Id].Outputs, b.Nodes[node.Id].Outputs);
        }

        foreach (var link in plan.Links)
        {
            Assert.Equal(a.Links[link], b.Links[link]);
        }

        Assert.Equal(a.Balance.Shortages, b.Balance.Shortages);
        Assert.Equal(a.Balance.External, b.Balance.External);
        Assert.Equal(a.Balance.Surplus, b.Balance.Surplus);
        Assert.Equal(a.Balance.Disposal, b.Balance.Disposal);
        Assert.Equal(a.Totals, b.Totals);
    }

    // 台数を変えると，不足が減り，足りるようになり，出口の余りに変わる（炉 1 台 = 18，鋳型 4 台 = 48）
    [Theory]
    [InlineData(1, PortState.Shortage, 30, 0)]
    [InlineData(2, PortState.Shortage, 12, 0)]
    [InlineData(3, PortState.Balanced, 0, 6)]
    public void ChangingTheCount_ChangesShortageAndSurplus(int smelters, PortState expectedState, long expectedGap, long expectedSurplus)
    {
        var plan = PlanOf([Machine("s", "Smelter", "Smelt", smelters), Machine("c", "Caster", "Cast", 4)], Link("s", "c", "Melt"));
        var result = PlanCalculator.Calculate(plan, Data);
        Assert.Equal(expectedState, In(result, "c", "Melt").State);
        Assert.Equal(R(expectedGap), In(result, "c", "Melt").Gap);
        Assert.Equal(R(expectedSurplus), Out(result, "s", "Melt").Gap);
    }

    // 台数が大きくても，あふれない
    [Fact]
    public void LargeCount_DoesNotOverflow()
    {
        var result = PlanCalculator.Calculate(PlanOf([Machine("s", "Smelter", "Smelt", 2_000_000_000)]), Data);
        Assert.Equal(R(48_000_000_000), In(result, "s", "Ore").Quantity);
        Assert.Equal(new Totals(2_000_000_000, 12_000_000_000, R(0), R(0)), result.Totals);
    }

    // 「あと k 台」の境目: ちょうど割り切れる（54 − 18 = 36 → 2 台），少しだけ足りない（55 − 18 = 37 → 3 台）
    [Theory]
    [InlineData("Melt:54", 2)]
    [InlineData("Melt:55", 3)]
    public void Hint_RoundsUp(string demand, int expected)
    {
        var plan = PlanOf([Machine("s", "Smelter", "Smelt", 1), Manual("use", demand, "")], Link("s", "use", "Melt"));
        Assert.Equal(new MoreMachinesHint("s", "Smelter", expected), In(PlanCalculator.Calculate(plan, Data), "use", "Melt").Hint);
    }

    // 「あと k 台」を出さない場合: 出口を持つ箱が 2 つ，出口を持つ箱が手入力の箱
    [Fact]
    public void Hint_OnlyWhenTheNetHasExactlyOneMachineOutlet()
    {
        var two = PlanOf([Machine("s1", "Smelter", "Smelt", 1), Machine("s2", "Smelter", "Smelt", 1), Manual("use", "Melt:100", "")],
            Link("s1", "use", "Melt"), Link("s2", "use", "Melt"));
        var manual = PlanOf([Manual("src", "", "Melt:10"), Manual("use", "Melt:100", "")], Link("src", "use", "Melt"));

        var a = In(PlanCalculator.Calculate(two, Data), "use", "Melt");
        var b = In(PlanCalculator.Calculate(manual, Data), "use", "Melt");
        Assert.Equal(PortState.Shortage, a.State);
        Assert.Equal(R(64), a.Gap);
        Assert.Null(a.Hint);
        Assert.Equal(PortState.Shortage, b.State);
        Assert.Null(b.Hint);
    }

    // 不足の入口が 2 つある網では，両方に同じ文が付く（不足の合計で数える）
    [Fact]
    public void Hint_IsSharedByAllShortInletsOfTheNet()
    {
        var plan = PlanOf([Machine("s", "Smelter", "Smelt", 1), Manual("u1", "Melt:20", ""), Manual("u2", "Melt:20", "")],
            Link("s", "u1", "Melt"), Link("s", "u2", "Melt"));
        var result = PlanCalculator.Calculate(plan, Data);
        var hint = new MoreMachinesHint("s", "Smelter", 2);          // 不足の合計 22 ÷ 18 → 2 台
        Assert.Equal(hint, In(result, "u1", "Melt").Hint);
        Assert.Equal(hint, In(result, "u2", "Melt").Hint);
        Assert.Equal(R(9), In(result, "u1", "Melt").Delivered);
    }

    // 同じ箱の同じ製品でも，出口と入口は，線でつながっていなければ別の網（手がかりは網ごとに決まる）
    [Fact]
    public void Hint_NetIsSplitByPortSide()
    {
        var plan = PlanOf([Machine("s", "Smelter", "Smelt", 1), Manual("m", "Melt:50", "Melt:30"), Manual("use", "Melt:100", "")],
            Link("s", "m", "Melt"), Link("m", "use", "Melt"));
        var result = PlanCalculator.Calculate(plan, Data);
        var middle = In(result, "m", "Melt");
        Assert.Equal(PortState.Shortage, middle.State);
        Assert.Equal(R(32), middle.Gap);
        Assert.Equal(new MoreMachinesHint("s", "Smelter", 2), middle.Hint);      // 32 ÷ 18 → 2 台
        var last = In(result, "use", "Melt");
        Assert.Equal(PortState.Shortage, last.State);
        Assert.Equal(R(70), last.Gap);
        Assert.Null(last.Hint);                                                  // この網で出口を持つのは，手入力の箱
    }

    // 1 台あたりの量が 0 の出口だけの網は，不足していても「あと k 台」を出さない（0 で割らない）
    [Fact]
    public void Hint_IsOmittedWhenTheOutletMakesNothing()
    {
        var data = TestData.MakeDataset(TestData.MakeBuilding("Idle", 1, TestData.MakeRecipe("Nothing", 100, "", "Melt:0")));
        var plan = PlanOf([Machine("s", "Idle", "Nothing", 1), Manual("use", "Melt:10", "")], Link("s", "use", "Melt"));
        var inlet = In(PlanCalculator.Calculate(plan, data), "use", "Melt");
        Assert.Equal(PortState.Shortage, inlet.State);
        Assert.Null(inlet.Hint);
    }

    // 足す台数が int に入らないほどの不足には，「あと k 台」を出さない（境目は，不足 18 × 2147483647 = 38654705646）
    [Theory]
    [InlineData("Melt:38654705664", int.MaxValue)]
    [InlineData("Melt:38654705665", null)]
    public void Hint_IsOmittedWhenTheCountDoesNotFitInInt(string demand, int? expected)
    {
        var plan = PlanOf([Machine("s", "Smelter", "Smelt", 1), Manual("use", demand, "")], Link("s", "use", "Melt"));
        var inlet = In(PlanCalculator.Calculate(plan, Data), "use", "Melt");
        Assert.Equal(PortState.Shortage, inlet.State);
        Assert.Equal(expected, inlet.Hint?.Count);
    }

    // つながっていない捨てる入口は，「外から」ではなく，全量が余力．収支の「外から要る」「捨てる」には出ない
    [Fact]
    public void UnconnectedDisposalInlet_IsHeadroom()
    {
        var result = PlanCalculator.Calculate(PlanOf([Machine("v", "Vent", "VentFume", 2)]), Data);
        Assert.Equal(new PortResult("Fume", PortDirection.Input, R(90), PortState.Headroom, R(0), R(90), null), In(result, "v", "Fume"));
        Assert.Empty(result.Balance.External);
        Assert.Empty(result.Balance.Disposal);
        Assert.Equal([new SurplusRow("Haze", R(30))], result.Balance.Surplus);
    }

    // 手入力の箱の出口は，足りない分だけを出す．使われなかった分は箱の「余り」になるが，収支の「余る・できる」には入らない
    [Fact]
    public void ManualOutlet_GivesOnlyWhatIsNeeded()
    {
        var plan = PlanOf([Manual("src", "", "Melt:60"), Machine("c", "Caster", "Cast", 4)], Link("src", "c", "Melt"));
        var result = PlanCalculator.Calculate(plan, Data);
        Assert.Equal(new PortResult("Melt", PortDirection.Output, R(60), PortState.Surplus, R(48), R(12), null), Out(result, "src", "Melt"));
        Assert.Equal([new ExternalRow("Melt", R(0), R(48))], result.Balance.External);
        Assert.Equal([new SurplusRow("Plate", R(48))], result.Balance.Surplus);
    }

    // 手入力の箱の入口も，つながっていなければ「外から」
    [Fact]
    public void ManualInlet_Unconnected_IsExternal()
    {
        var result = PlanCalculator.Calculate(PlanOf([Manual("town", "Part:2.5", "")]), Data);
        Assert.Equal(new PortResult("Part", PortDirection.Input, R(5, 2), PortState.External, R(0), R(5, 2), null), In(result, "town", "Part"));
        Assert.Equal([new ExternalRow("Part", R(5, 2), R(0))], result.Balance.External);
    }

    // つながっていない，量が 0 の，ふつうの入口は「過不足なし」で，「外から要る」の行も出ない
    [Fact]
    public void UnconnectedInlet_WithZeroDemand_IsBalanced()
    {
        var result = PlanCalculator.Calculate(PlanOf([Manual("town", "Part:0", "")]), Data);
        Assert.Equal(new PortResult("Part", PortDirection.Input, R(0), PortState.Balanced, R(0), R(0), null), In(result, "town", "Part"));
        Assert.Empty(result.Balance.External);
    }

    // 収支の行は量の大きい順．量が同じなら製品の ID の順（Ordinal なので，大文字が小文字より先）
    [Fact]
    public void Balance_SameAmounts_AreOrderedByProductId()
    {
        var result = PlanCalculator.Calculate(PlanOf([Manual("town", "b:1, a:1, C:1, d:2", "")]), Data);
        Assert.Equal(["d", "C", "a", "b"], result.Balance.External.Select(row => row.ProductId));
    }

    // 不足の行の「作る量」には手入力の箱の出口も入り，「使う量」はふつうの入口だけ（捨てる入口は入らない）
    [Fact]
    public void Shortage_ProducedIncludesManualOutlets_ConsumedExcludesDisposal()
    {
        var plan = PlanOf([Machine("s", "Smelter", "Smelt", 1), Manual("src", "", "Fume:10"), Manual("use", "Fume:100", ""), Machine("v", "Vent", "VentFume", 1)],
            Link("s", "use", "Fume"), Link("src", "use", "Fume"), Link("s", "v", "Fume"));
        var result = PlanCalculator.Calculate(plan, Data);
        // 作る量 = 炉の 12 + 手入力の 10．使う量は 100 だけ（排気口の 45 は入らない）．不足 = 100 − 22
        Assert.Equal([new ShortageRow("Fume", R(78), R(22), R(100))], result.Balance.Shortages);
    }

    // 「不足」も「捨てる」も，行は量の大きい順で，量が同じなら製品の ID の順（計画の中の並び順ではない）
    [Fact]
    public void Balance_ShortagesAndDisposal_AreOrderedByAmountThenId()
    {
        var data = TestData.MakeDataset(
            TestData.MakeBuilding("Maker", 1, TestData.MakeRecipe("Make", 600, "", "W:5, U:5, V:20")),
            TestData.MakeBuilding("Pit", 0, TestData.MakeRecipe("Dump", 600, "W:50, U:50, V:50", "", disposal: true)));
        var plan = PlanOf(
            [Manual("src", "", "K3:1, K1:1, K2:1"), Manual("use", "K3:4, K1:4, K2:11", ""), Machine("m", "Maker", "Make", 1), Machine("p", "Pit", "Dump", 1)],
            Link("src", "use", "K3"), Link("src", "use", "K1"), Link("src", "use", "K2"), Link("m", "p", "W"), Link("m", "p", "U"), Link("m", "p", "V"));
        var result = PlanCalculator.Calculate(plan, data);

        Assert.Equal([new ShortageRow("K2", R(10), R(1), R(11)), new ShortageRow("K1", R(3), R(1), R(4)), new ShortageRow("K3", R(3), R(1), R(4))],
            result.Balance.Shortages);
        Assert.Equal([new DisposalRow("V", R(20), R(30)), new DisposalRow("U", R(5), R(45)), new DisposalRow("W", R(5), R(45))],
            result.Balance.Disposal);
    }

    // 量が決まっていない出口は計算に入れない．そこからの線は流量なし．先の入口は「外から」
    [Fact]
    public void UnknownQuantityOutlet_IsLeftOut()
    {
        var plan = PlanOf([Machine("x", "Mixer", "Mix", 1), Manual("use", "Lump:5", "")], Link("x", "use", "Lump"));
        var result = PlanCalculator.Calculate(plan, Data);
        Assert.Equal(PortState.UnknownQuantity, Out(result, "x", "Lump").State);
        Assert.Equal(new LinkResult(null, false), result.Links[Link("x", "use", "Lump")]);
        Assert.Equal(PortState.External, In(result, "use", "Lump").State);
    }

    // データに無い箱は計算に入れない．そこへの線は流量なし．合計にも数えない
    [Fact]
    public void MissingNode_IsLeftOut()
    {
        var plan = PlanOf([Machine("s", "Smelter", "Smelt", 1), Machine("gone", "Nope", "Nope", 5), new UnknownNode("g", "group", "{}", 0, 0)],
            Link("s", "gone", "Melt"), Link("s", "g", "Dross"));
        var result = PlanCalculator.Calculate(plan, Data);
        Assert.Equal(NodeStatus.MissingInDataset, result.Nodes["gone"].Status);
        Assert.Equal(NodeStatus.UnknownKind, result.Nodes["g"].Status);
        Assert.Empty(result.Nodes["gone"].Inputs);
        Assert.Equal(new LinkResult(null, false), result.Links[Link("s", "gone", "Melt")]);
        Assert.Equal(new LinkResult(null, false), result.Links[Link("s", "g", "Dross")]);
        Assert.Equal(PortState.Surplus, Out(result, "s", "Melt").State);
        Assert.Equal(new Totals(1, 6, R(0), R(0)), result.Totals);
    }

    // レシピに無い口を指す線，先の箱が無い線は，落ちずに，その線だけを計算から外す
    [Fact]
    public void Calculate_LinkToPortNotInRecipe_IsIgnored()
    {
        var plan = PlanOf([Machine("s", "Smelter", "Smelt", 1), Machine("c", "Caster", "Cast", 1)],
            Link("s", "c", "Dross"),          // 鋳型に Dross の入口は無い
            Link("s", "c", "Nothing"),        // どちらにも無い製品
            Link("s", "nowhere", "Melt"),     // 先の箱が無い
            Link("s", "c", "Melt"));
        var result = PlanCalculator.Calculate(plan, Data);
        Assert.Equal(new LinkResult(null, false), result.Links[Link("s", "c", "Dross")]);
        Assert.Equal(new LinkResult(null, false), result.Links[Link("s", "c", "Nothing")]);
        Assert.Equal(new LinkResult(null, false), result.Links[Link("s", "nowhere", "Melt")]);
        Assert.Equal(new LinkResult(R(12), false), result.Links[Link("s", "c", "Melt")]);
        Assert.Equal(4, result.Links.Count);
    }

    // 両端の製品が違う線は，落ちずに，その線だけを計算から外す．両端の口は，つながっていない口として扱う
    [Fact]
    public void Calculate_LinkBetweenDifferentProducts_IsIgnored()
    {
        var link = new PlanLink(new PortRef("s", "Dross"), new PortRef("c", "Melt"));
        var plan = PlanOf([Machine("s", "Smelter", "Smelt", 1), Machine("c", "Caster", "Cast", 1)], link);
        var result = PlanCalculator.Calculate(plan, Data);
        Assert.Equal(new LinkResult(null, false), result.Links[link]);
        Assert.Equal(new PortResult("Dross", PortDirection.Output, R(6), PortState.Surplus, R(0), R(6), null), Out(result, "s", "Dross"));
        Assert.Equal(new PortResult("Melt", PortDirection.Input, R(12), PortState.External, R(0), R(12), null), In(result, "c", "Melt"));
    }

    // 同じ箱の出口から入口への線は，製品が同じでも，計算に入れない
    [Fact]
    public void Calculate_LinkFromANodeToItself_IsIgnored()
    {
        var plan = PlanOf([Manual("m", "Melt:50", "Melt:30")], Link("m", "m", "Melt"));
        var result = PlanCalculator.Calculate(plan, Data);
        Assert.Equal(new LinkResult(null, false), result.Links[Link("m", "m", "Melt")]);
        Assert.Equal(new PortResult("Melt", PortDirection.Input, R(50), PortState.External, R(0), R(50), null), In(result, "m", "Melt"));
        Assert.Equal(new PortResult("Melt", PortDirection.Output, R(30), PortState.Surplus, R(0), R(30), null), Out(result, "m", "Melt"));
    }

    // まったく同じ線が 2 回ある計画でも，落ちずに，1 本として扱う
    [Fact]
    public void Calculate_DuplicateLinks_AreTreatedAsOne()
    {
        var plan = PlanOf([Machine("s", "Smelter", "Smelt", 1), Machine("c", "Caster", "Cast", 1)],
            Link("s", "c", "Melt"), Link("s", "c", "Melt"));
        var result = PlanCalculator.Calculate(plan, Data);
        Assert.Single(result.Links);
        Assert.Equal(new LinkResult(R(12), false), result.Links[Link("s", "c", "Melt")]);
    }

    // 読み込みと編集では作れない壊れた計画（台数が負，箱の ID の重なり）を渡されても，落ちない
    [Fact]
    public void Calculate_BrokenPlan_DoesNotThrow()
    {
        var plan = PlanOf([Machine("s", "Smelter", "Smelt", -1), Machine("c", "Caster", "Cast", 1), Machine("c", "Caster", "Cast", 2)],
            Link("s", "c", "Melt"));
        var result = PlanCalculator.Calculate(plan, Data);
        Assert.Equal(2, result.Nodes.Count);
        Assert.Equal(new LinkResult(null, false), result.Links[Link("s", "c", "Melt")]);    // 量が負の口につながる線は，外す
        Assert.Equal(R(12), In(result, "c", "Melt").Quantity);                              // 同じ ID の箱は，最初の 1 つ
    }

    // 輪になっている計画でも，計算が終わり，結果が決まる
    [Fact]
    public void Calculate_CycleBetweenTwoMachines_Terminates()
    {
        var plan = PlanOf([Machine("a", "LoopA", "XtoY", 1), Machine("b", "LoopB", "YtoX", 1)], Link("a", "b", "Y"), Link("b", "a", "X"));
        var result = PlanCalculator.Calculate(plan, Data);
        Assert.Equal(new LinkResult(R(60), false), result.Links[Link("a", "b", "Y")]);
        Assert.Equal(new LinkResult(R(60), false), result.Links[Link("b", "a", "X")]);
        Assert.All(result.Nodes.Values.SelectMany(n => n.Inputs.Concat(n.Outputs)), p => Assert.Equal(PortState.Balanced, p.State));
        Assert.Empty(result.Balance.Shortages);
        Assert.Empty(result.Balance.External);
        Assert.Empty(result.Balance.Surplus);
    }

    // 割り切れない流量でも，余りがちょうど 0 になる
    [Fact]
    public void NonDivisibleFlows_LeaveExactlyZero()
    {
        var plan = PlanOf([Manual("src", "", "Melt:100"), Manual("u1", "Melt:100", ""), Manual("u2", "Melt:100", ""), Manual("u3", "Melt:100", "")],
            Link("src", "u1", "Melt"), Link("src", "u2", "Melt"), Link("src", "u3", "Melt"));
        var result = PlanCalculator.Calculate(plan, Data);
        Assert.Equal(R(100, 3), result.Links[Link("src", "u1", "Melt")].Flow);
        Assert.Equal(new PortResult("Melt", PortDirection.Output, R(100), PortState.Balanced, R(100), R(0), null), Out(result, "src", "Melt"));
        Assert.Equal(R(200, 3), In(result, "u2", "Melt").Gap);
    }

    // 発電と isRate の量
    [Fact]
    public void Generator_TotalsAndRateQuantity()
    {
        var result = PlanCalculator.Calculate(PlanOf([Machine("d", "Dynamo", "Generate", 2)]), Data);
        Assert.Equal(R(1000), In(result, "d", "Torque").Quantity);
        Assert.Equal(new Totals(2, 2, R(0), R(900)), result.Totals);
    }

    // 労働者や電力が不明（null）の箱は，合計では 0 として数える
    [Fact]
    public void Totals_CountUnknownWorkersAndElectricityAsZero()
    {
        var data = TestData.MakeDataset(
            TestData.MakeBuilding("Silent", 0, TestData.MakeRecipe("Hum", 100, "", "X:1") with { ElectricityKw = null, GeneratedKw = null }) with { Workers = null },
            TestData.MakeBuilding("Known", 6, TestData.MakeRecipe("Run", 100, "", "Y:1", electricityKw: 40, generatedKw: 10)));
        var result = PlanCalculator.Calculate(PlanOf([Machine("u", "Silent", "Hum", 3), Machine("k", "Known", "Run", 2)]), data);
        Assert.Equal(new Totals(5, 12, R(80), R(20)), result.Totals);       // 不明の 3 台は，台数にだけ数える
    }

    // 空の計画
    [Fact]
    public void EmptyPlan_GivesEmptyResult()
    {
        var result = PlanCalculator.Calculate(Plan.Empty, Data);
        Assert.Empty(result.Nodes);
        Assert.Empty(result.Links);
        Assert.Empty(result.Balance.Shortages);
        Assert.Empty(result.Balance.External);
        Assert.Empty(result.Balance.Surplus);
        Assert.Empty(result.Balance.Disposal);
        Assert.Equal(new Totals(0, 0, R(0), R(0)), result.Totals);
    }

    // 建設コストを持つ建物（レシピは "r" の 1 つ）
    private static Building Costly(string id, params (string Product, long Quantity)[] cost) =>
        TestData.MakeBuilding(id, 1, TestData.MakeRecipe("r", 600, "", "Out:1")) with
        {
            BuildCost = [.. cost.Select(item => new BuildCostItem(item.Product, item.Quantity))],
        };

    // Old はコストが不明，Free はただで建つ
    private static readonly Dataset CostData = TestData.MakeDataset(
        Costly("Press", ("A", 40), ("B", 20)),
        Costly("Oven", ("A", 10)),
        Costly("Free"),
        TestData.MakeBuilding("Old", 1, TestData.MakeRecipe("r", 600, "", "Out:1")));

    private static BuildCostTotal CostOf(Dataset data, params PlanNode[] nodes) =>
        PlanCalculator.Calculate(PlanOf(nodes), data).BuildCost;

    // 1 台あたり × 台数を，製品ごとに足す．同じ建物の箱が分かれていても同じ
    [Fact]
    public void BuildCost_IsMultipliedByCountAndSummed()
    {
        var cost = CostOf(CostData, Machine("p1", "Press", "r", 1), Machine("p2", "Press", "r", 1), Machine("o", "Oven", "r", 3));

        Assert.Equal([new BuildCostRow("A", 110), new BuildCostRow("B", 40)], cost.Rows);
        Assert.Equal(0, cost.UnknownMachines);
    }

    // 行は個数の多い順．同じなら製品の ID の順（Ordinal）
    [Fact]
    public void BuildCost_Rows_AreSortedByQuantityThenId()
    {
        var data = TestData.MakeDataset(Costly("Mixed", ("b", 5), ("X", 5), ("Y", 9), ("C", 5)));

        var cost = CostOf(data, Machine("m", "Mixed", "r", 1));

        Assert.Equal(["Y", "C", "X", "b"], cost.Rows.Select(row => row.ProductId));
    }

    // コストが不明な機械は台数だけを数え，行は分かる分だけ．ただで建つ建物は，不明に数えない
    [Fact]
    public void BuildCost_UnknownMachines_AreCountedSeparately()
    {
        var cost = CostOf(CostData, Machine("u1", "Old", "r", 1), Machine("u2", "Old", "r", 2), Machine("f", "Free", "r", 4),
            Machine("o", "Oven", "r", 2));

        Assert.Equal([new BuildCostRow("A", 20)], cost.Rows);
        Assert.Equal(3, cost.UnknownMachines);
    }

    // 手入力の箱，データに無い建物やレシピの箱，0 台の箱は数えない
    [Fact]
    public void BuildCost_CountsOnlyMachinesWithPorts()
    {
        var cost = CostOf(CostData, Manual("mine", "A:1", "B:2"), Machine("g", "Gone", "r", 5),
            Machine("n", "Press", "none", 5), Machine("z", "Press", "r", 0));

        Assert.Empty(cost.Rows);
        Assert.Equal(0, cost.UnknownMachines);
    }

    // 空の計画
    [Fact]
    public void BuildCost_EmptyPlan_IsEmpty()
    {
        var cost = CostOf(CostData);

        Assert.Empty(cost.Rows);
        Assert.Equal(0, cost.UnknownMachines);
    }

    // 台数が大きくても，long で足すのであふれない
    [Fact]
    public void BuildCost_LargeCounts_DoNotOverflow()
    {
        var data = TestData.MakeDataset(Costly("Big", ("A", 3)));

        var cost = CostOf(data, Machine("b1", "Big", "r", int.MaxValue), Machine("b2", "Big", "r", int.MaxValue));

        Assert.Equal([new BuildCostRow("A", 6L * int.MaxValue)], cost.Rows);
    }

    // long にも収まらないほど大きい個数（壊れたデータ）は，long の上限で止める（負の数にしない）
    [Fact]
    public void BuildCost_HugeQuantity_Saturates()
    {
        var data = TestData.MakeDataset(Costly("Huge", ("A", long.MaxValue)));

        var cost = CostOf(data, Machine("h1", "Huge", "r", 2), Machine("h2", "Huge", "r", int.MaxValue));

        Assert.Equal([new BuildCostRow("A", long.MaxValue)], cost.Rows);
    }

    // 箱 200・線 400 の計画でも，すぐに終わる（目安: 2 秒以内）
    [Fact]
    public void LargePlan_IsFastEnough()
    {
        // 出す箱 100 個（Smelter ×1）と，受ける箱 100 個（Caster ×1）．出す箱 i を，受ける箱 i, i+1, i+2, i+3（100 で折り返す）に Melt でつなぐ
        var nodes = new List<PlanNode>();
        var links = new List<PlanLink>();
        for (var i = 0; i < 100; i++)
        {
            nodes.Add(Machine($"s{i}", "Smelter", "Smelt", 1));
            nodes.Add(Machine($"c{i}", "Caster", "Cast", 1));
            for (var k = 0; k < 4; k++)
            {
                links.Add(Link($"s{i}", $"c{(i + k) % 100}", "Melt"));
            }
        }

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var result = PlanCalculator.Calculate(new Plan(nodes.ToImmutableList(), links.ToImmutableList()), Data);
        watch.Stop();

        Assert.Equal(400, result.Links.Count);
        Assert.Empty(result.Balance.Shortages);          // 出す量 18 × 100 ≥ 要る量 12 × 100
        Assert.True(watch.ElapsedMilliseconds < 2000, $"{watch.ElapsedMilliseconds} ms かかった");
    }

    // 量が割り切れない大きい計画（箱 200・線 400．出口 100 と入口 100 が 1 つの網）でも，すぐに終わる（目安: 2 秒以内）
    [Fact]
    public void LargePlan_WithFractions_IsFastEnough()
    {
        // 作る箱と使う箱の所要ティックを 7・11・13 にして，1 台あたりの量を分数にする（台数は 1〜5）．
        // 作る箱 i を，使う箱 i, i+1, i+2, i+3（100 で折り返す）に Melt でつなぐ
        var data = TestData.MakeDataset(
            TestData.MakeBuilding("Maker", 1,
                TestData.MakeRecipe("Make7", 7, "", "Melt:1"),
                TestData.MakeRecipe("Make11", 11, "", "Melt:2"),
                TestData.MakeRecipe("Make13", 13, "", "Melt:3")),
            TestData.MakeBuilding("User", 1,
                TestData.MakeRecipe("Use7", 7, "Melt:1", ""),
                TestData.MakeRecipe("Use11", 11, "Melt:3", ""),
                TestData.MakeRecipe("Use13", 13, "Melt:2", "")));
        string[] makers = ["Make7", "Make11", "Make13"];
        string[] users = ["Use11", "Use13", "Use7"];
        var nodes = new List<PlanNode>();
        var links = new List<PlanLink>();
        for (var i = 0; i < 100; i++)
        {
            nodes.Add(Machine($"s{i}", "Maker", makers[i % 3], 1 + i % 5));
            nodes.Add(Machine($"c{i}", "User", users[i % 3], 1 + (i + 2) % 5));
            for (var k = 0; k < 4; k++)
            {
                links.Add(Link($"s{i}", $"c{(i + k) % 100}", "Melt"));
            }
        }

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var result = PlanCalculator.Calculate(new Plan(nodes.ToImmutableList(), links.ToImmutableList()), data);
        watch.Stop();

        Assert.Equal(400, result.Links.Count);
        Assert.All(result.Links.Values, link => Assert.NotNull(link.Flow));             // 全部の線が計算に入る
        Assert.Contains(result.Links.Values, link => !link.Flow!.Value.IsInteger);      // 分数の流量がある
        Assert.True(watch.ElapsedMilliseconds < 2000, $"{watch.ElapsedMilliseconds} ms かかった");
    }
}
