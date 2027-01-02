using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.App.Panels;
using YuukaDev.FactoryPlanner.App.State;

namespace YuukaDev.FactoryPlanner.App.Tests;

public sealed class ManualEditorTests
{
    // 新しい箱は，題が既定の文字で，行が無く，全部の製品が出て，そのまま決定できる．
    [Fact]
    public void New_StartsWithDefaultTitle_NoRows_AllProducts()
    {
        var editor = Create();

        Assert.Equal("手入力", editor.Title);
        Assert.Empty(editor.Inputs);
        Assert.Empty(editor.Outputs);
        Assert.Equal(26, editor.Products.Length);
        Assert.Equal("Sample_Ore", editor.Products[0].ProductId);
        Assert.Equal("見本の鉱石", editor.Products[0].Name);
        Assert.EndsWith("Sample_Ore.png", editor.Products[0].IconPath);
        Assert.Equal("Sample_Lump", editor.Products[^1].ProductId);
        Assert.Null(editor.Products[^1].IconPath);
        Assert.False(editor.HasNoProducts);
        Assert.True(editor.CanAccept);

        var result = editor.Result();
        Assert.NotNull(result);
        Assert.Equal("手入力", result.Title);
        Assert.Empty(result.Inputs);
        Assert.Empty(result.Outputs);
    }

    // いまの箱の行を順に読み，量は打ち直せる形にする．同じ側の同じ製品は，量を足して 1 行にする．
    [Fact]
    public void Existing_LoadsRows_FormatsAmounts_MergesDuplicates()
    {
        var editor = Create(Node("買う",
            inputs: "Sample_Ore:10, Sample_Ore:5, Sample_Fuel:2.50",
            outputs: "Sample_Water:0.1234"));

        Assert.Equal("買う", editor.Title);
        Assert.Equal([("Sample_Ore", "15"), ("Sample_Fuel", "2.5")], Amounts(editor.Inputs));
        Assert.Equal([("Sample_Water", "0.1234")], Amounts(editor.Outputs));
    }

    // データに無い製品の行も残し，名前は ID にする．
    [Fact]
    public void Existing_UnknownProduct_IsKept()
    {
        var editor = Create(Node("買う", outputs: "Nope:3"));

        var row = Assert.Single(editor.Outputs);
        Assert.Equal("Nope", row.Name);
        Assert.Null(row.IconPath);
        Assert.Equal([new ManualItem("Nope", 3m)], editor.Result()!.Outputs);
    }

    // 合計が decimal の上限を超える重複でも例外にせず，読めない量として直してもらう．
    [Fact]
    public void Existing_HugeDuplicates_DoNotThrow()
    {
        var huge = new ManualItem("Sample_Ore", decimal.MaxValue);
        var node = new ManualNode("n1", "買う", [huge, huge], [], 0, 0);

        var editor = Create(node);

        var row = Assert.Single(editor.Inputs);
        Assert.False(row.IsValid);
        Assert.False(editor.CanAccept);
        Assert.Null(editor.Result());
    }

    // 製品の名前か ID で絞る．当たらなければ空になる．検索が空なら全部の 26 個（絞ったあとで消しても戻る）．
    [Theory]
    [InlineData("鉱石", new[] { "Sample_Ore" }, false)]
    [InlineData("sample_f", new[] { "Sample_Fuel", "Sample_Fume" }, false)]
    [InlineData("zzz", new string[0], true)]
    [InlineData("", null, false)]
    public void Search_FiltersProducts(string text, string[]? expected, bool none)
    {
        var editor = Create();
        var all = editor.Products.Select(product => product.ProductId).ToArray();
        Assert.Equal(26, all.Length);
        editor.SearchText = "zzz";

        editor.SearchText = text;

        Assert.Equal(expected ?? all, editor.Products.Select(product => product.ProductId).ToArray());
        Assert.Equal(none, editor.HasNoProducts);
    }

    // 検索の文字を変えるたびに，Products の知らせが 1 回上がる．
    [Fact]
    public void Search_RaisesProductsEachTime()
    {
        var editor = Create();
        var raised = Watch(editor);

        editor.SearchText = "zzz";
        editor.SearchText = "";

        Assert.Equal(2, raised.Count(name => name == nameof(ManualEditorViewModel.Products)));
    }

    // 入口に足すと，量 0 の行が入口にだけ増える．
    [Fact]
    public void AddInput_AddsRowWithZero()
    {
        var editor = Create();

        editor.AddInputCommand.Execute(Choice(editor, "Sample_Ore"));

        var row = Assert.Single(editor.Inputs);
        Assert.Equal("見本の鉱石", row.Name);
        Assert.Equal("0", row.AmountText);
        Assert.True(row.IsValid);
        Assert.Empty(editor.Outputs);
    }

    // 同じ側に同じ製品を 2 回足しても，1 行のまま．
    [Fact]
    public void Add_SameProductTwiceOnOneSide_IsIgnored()
    {
        var editor = Create();

        editor.AddInputCommand.Execute(Choice(editor, "Sample_Ore"));
        editor.AddInputCommand.Execute(Choice(editor, "Sample_Ore"));

        Assert.Single(editor.Inputs);
    }

    // 入口と出口に同じ製品があるのは構わない．
    [Fact]
    public void Add_SameProductOnBothSides_IsAllowed()
    {
        var editor = Create();

        editor.AddInputCommand.Execute(Choice(editor, "Sample_Ore"));
        editor.AddOutputCommand.Execute(Choice(editor, "Sample_Ore"));

        Assert.Single(editor.Inputs);
        Assert.Single(editor.Outputs);
    }

    // 消すと，その行がある側からだけ消える．
    [Fact]
    public void Remove_RemovesRowFromItsSide()
    {
        var editor = Create();
        editor.AddInputCommand.Execute(Choice(editor, "Sample_Ore"));
        editor.AddOutputCommand.Execute(Choice(editor, "Sample_Ore"));

        editor.RemoveCommand.Execute(editor.Outputs[0]);

        Assert.Single(editor.Inputs);
        Assert.Empty(editor.Outputs);
    }

    // 読めない量があると，その行が無効になり，決定できない．
    [Theory]
    [InlineData("abc")]
    [InlineData("-1")]
    [InlineData("")]
    [InlineData("1e3")]
    public void Amount_Invalid_BlocksAccept(string text)
    {
        var editor = Create();
        editor.AddInputCommand.Execute(Choice(editor, "Sample_Ore"));
        var raised = Watch(editor);

        editor.Inputs[0].AmountText = text;

        Assert.False(editor.Inputs[0].IsValid);
        Assert.False(editor.CanAccept);
        Assert.Contains(nameof(ManualEditorViewModel.CanAccept), raised);
        Assert.Null(editor.Result());
    }

    // 読めない量を直すと，また決定できる．
    [Fact]
    public void Amount_FixedAgain_AllowsAccept()
    {
        var editor = Create();
        editor.AddInputCommand.Execute(Choice(editor, "Sample_Ore"));
        editor.Inputs[0].AmountText = "abc";
        var raised = Watch(editor);

        editor.Inputs[0].AmountText = "60";

        Assert.True(editor.CanAccept);
        Assert.Contains(nameof(ManualEditorViewModel.CanAccept), raised);
    }

    // 行の量の知らせが上がる（画面の枠の色などが追える）．
    [Fact]
    public void Amount_Change_RaisesRowNotifications()
    {
        var editor = Create();
        editor.AddInputCommand.Execute(Choice(editor, "Sample_Ore"));
        var raised = new List<string?>();
        editor.Inputs[0].PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        editor.Inputs[0].AmountText = "abc";

        Assert.Contains(nameof(ManualRowViewModel.AmountText), raised);
        Assert.Contains(nameof(ManualRowViewModel.IsValid), raised);
    }

    // 読めない量の行を消すと，決定できるようになる．
    [Fact]
    public void Remove_InvalidRow_AllowsAccept()
    {
        var editor = Create();
        editor.AddOutputCommand.Execute(Choice(editor, "Sample_Ore"));
        editor.Outputs[0].AmountText = "abc";
        var raised = Watch(editor);

        editor.RemoveCommand.Execute(editor.Outputs[0]);

        Assert.True(editor.CanAccept);
        Assert.Contains(nameof(ManualEditorViewModel.CanAccept), raised);
    }

    // 全角の数字と小数点も読む．
    [Fact]
    public void Amount_FullWidth_IsRead()
    {
        var editor = Create();
        editor.AddInputCommand.Execute(Choice(editor, "Sample_Ore"));
        editor.AddOutputCommand.Execute(Choice(editor, "Sample_Water"));

        editor.Inputs[0].AmountText = "６０";
        editor.Outputs[0].AmountText = "２．５";

        var result = editor.Result();
        Assert.NotNull(result);
        Assert.Equal(60m, Assert.Single(result.Inputs).PerMonth);
        Assert.Equal(2.5m, Assert.Single(result.Outputs).PerMonth);
    }

    // 量は小数第 4 位に丸める．
    [Fact]
    public void Amount_RoundsToFourDecimals()
    {
        var editor = Create();
        editor.AddInputCommand.Execute(Choice(editor, "Sample_Ore"));

        editor.Inputs[0].AmountText = "1.23456";

        Assert.Equal(1.2346m, Assert.Single(editor.Result()!.Inputs).PerMonth);
    }

    // 触っていない行は，欄の文字が丸めて見えていても，読み込んだ量をそのまま返す．
    [Fact]
    public void Result_UntouchedRows_KeepExactAmounts()
    {
        var editor = Create(FineBox());

        Assert.Equal("1.2346", editor.Outputs[0].AmountText);
        Assert.Equal("0", editor.Inputs[0].AmountText);
        Assert.True(editor.CanAccept);

        var result = editor.Result();
        Assert.NotNull(result);
        Assert.Equal(1.23456m, Assert.Single(result.Outputs).PerMonth);
        Assert.Equal(0.00001m, Assert.Single(result.Inputs).PerMonth);
    }

    // 打ち替えた行だけが打った量になり，触っていない行はそのまま．
    [Fact]
    public void Result_EditedRow_UsesTheTypedAmount()
    {
        var editor = Create(FineBox());

        editor.Outputs[0].AmountText = "2.5";

        var result = editor.Result()!;
        Assert.Equal(2.5m, Assert.Single(result.Outputs).PerMonth);
        Assert.Equal(0.00001m, Assert.Single(result.Inputs).PerMonth);
    }

    // 打ち替えたあと，読み込んだときと同じ文字に戻すと，元の量に戻る．
    [Fact]
    public void Result_RetypedSameText_KeepsOriginal()
    {
        var editor = Create(FineBox());

        editor.Outputs[0].AmountText = "9";
        editor.Outputs[0].AmountText = "1.2346";

        Assert.Equal(1.23456m, Assert.Single(editor.Result()!.Outputs).PerMonth);
    }

    // 上限を超える量の行は，触らなければ有効のまま．打ち替えると上限が効き，元の文字に戻すと有効に戻る．
    [Fact]
    public void Untouched_AboveMax_IsStillValid()
    {
        var editor = Create(Node("買う", outputs: "Sample_Ore:2000000000"));
        var row = editor.Outputs[0];

        Assert.True(row.IsValid);
        Assert.True(editor.CanAccept);
        Assert.Equal(2000000000m, Assert.Single(editor.Result()!.Outputs).PerMonth);

        row.AmountText = "2000000001";
        Assert.False(row.IsValid);
        Assert.False(editor.CanAccept);
        Assert.Null(editor.Result());

        row.AmountText = "2000000000";
        Assert.True(row.IsValid);
        Assert.True(editor.CanAccept);
    }

    // 同じ製品をまとめた行は，丸めない合計を覚える（その側のほかの行を変えたときに，この合計で返す）．
    [Fact]
    public void Result_MergedRows_KeepExactSum()
    {
        var editor = Create(Node("買う", inputs: "Sample_Ore:0.00001, Sample_Ore:0.00002"));

        editor.AddInputCommand.Execute(Choice(editor, "Sample_Fuel"));

        Assert.Equal([("Sample_Ore", 0.00003m), ("Sample_Fuel", 0m)], Items(editor.Result()!.Inputs));
    }

    // 何も触らずに決定した結果を当てても，計画は変わらない．
    [Fact]
    public void Result_Untouched_LeavesPlanUnchanged()
    {
        var (plan, id) = Plans.Manual(Plan.Empty, "買う",
            outputs: "Sample_Ore:1.23456, Sample_Water:2000000000", inputs: "Sample_Fuel:0.00001");
        var result = Create((ManualNode)plan.FindNode(id)!).Result()!;

        var updated = PlanEdits.UpdateManualNode(plan, id, result.Title, result.Inputs, result.Outputs);

        Assert.Same(plan, updated);
    }

    // 同じ製品の行が 2 つある箱（手で書いた計画ファイル）でも，何も触らずに決定した結果を当てると，計画は変わらない
    // （窓では 1 行にまとめて見せるが，返すのは箱にあった行のまま）．
    [Fact]
    public void Result_Untouched_WithDuplicateRows_LeavesPlanUnchanged()
    {
        var (plan, id) = Plans.Manual(Plan.Empty, "買う",
            outputs: "Sample_Water:1, Sample_Water:2", inputs: "Sample_Ore:10, Sample_Fuel:3, Sample_Ore:5");
        var editor = Create((ManualNode)plan.FindNode(id)!);
        Assert.Equal([("Sample_Ore", "15"), ("Sample_Fuel", "3")], Amounts(editor.Inputs));

        var result = editor.Result()!;

        Assert.Equal([("Sample_Ore", 10m), ("Sample_Fuel", 3m), ("Sample_Ore", 5m)], Items(result.Inputs));
        Assert.Equal([("Sample_Water", 1m), ("Sample_Water", 2m)], Items(result.Outputs));
        Assert.Same(plan, PlanEdits.UpdateManualNode(plan, id, result.Title, result.Inputs, result.Outputs));
    }

    // まとめた行に触ったら，その側は窓の行のとおりになる（1 行にまとまる）．触っていない側は，箱にあった行のまま．
    [Fact]
    public void Result_EditedSide_UsesTheRows_OtherSideKeepsItsItems()
    {
        var editor = Create(Node("買う",
            inputs: "Sample_Ore:10, Sample_Fuel:3, Sample_Ore:5", outputs: "Sample_Water:1, Sample_Water:2"));

        editor.Inputs[1].AmountText = "4";

        var result = editor.Result()!;
        Assert.Equal([("Sample_Ore", 15m), ("Sample_Fuel", 4m)], Items(result.Inputs));
        Assert.Equal([("Sample_Water", 1m), ("Sample_Water", 2m)], Items(result.Outputs));
    }

    // 行を消したら，その側は窓の行のとおりになる．
    [Fact]
    public void Result_RowRemoved_UsesTheRows()
    {
        var editor = Create(Node("買う", inputs: "Sample_Ore:10, Sample_Fuel:3, Sample_Ore:5"));

        editor.RemoveCommand.Execute(editor.Inputs[1]);

        Assert.Equal([("Sample_Ore", 15m)], Items(editor.Result()!.Inputs));
    }

    // 行を足したら，その側は窓の行のとおりになる（足した行が後ろに付く）．
    [Fact]
    public void Result_RowAdded_UsesTheRows()
    {
        var editor = Create(Node("買う", inputs: "Sample_Ore:10, Sample_Ore:5"));

        editor.AddInputCommand.Execute(Choice(editor, "Sample_Fuel"));

        Assert.Equal([("Sample_Ore", 15m), ("Sample_Fuel", 0m)], Items(editor.Result()!.Inputs));
    }

    // 打ち直して元の文字に戻したら，箱にあった行のまま返す．
    [Fact]
    public void Result_RetypedSameText_WithDuplicateRows_KeepsItems()
    {
        var editor = Create(Node("買う", inputs: "Sample_Ore:10, Sample_Ore:5"));

        editor.Inputs[0].AmountText = "99";
        editor.Inputs[0].AmountText = "15";

        Assert.Equal([("Sample_Ore", 10m), ("Sample_Ore", 5m)], Items(editor.Result()!.Inputs));
    }

    // 題は前後の空白を除き，行の順はそのまま．
    [Fact]
    public void Result_TrimsTitle_KeepsRowOrder()
    {
        var editor = Create();
        editor.Title = "  買う  ";
        editor.AddOutputCommand.Execute(Choice(editor, "Sample_Fuel"));
        editor.AddOutputCommand.Execute(Choice(editor, "Sample_Ore"));

        var result = editor.Result();

        Assert.NotNull(result);
        Assert.Equal("買う", result.Title);
        Assert.Equal(["Sample_Fuel", "Sample_Ore"], result.Outputs.Select(item => item.ProductId).ToArray());
    }

    // 箱にあった題は，変えなければ，前後の空白もそのまま返す（開いた計画を，黙って書き換えない）．変えたら，空白を除く．
    [Fact]
    public void Result_UntouchedTitle_KeepsItsSpaces()
    {
        var editor = Create(Node(" 買う ", outputs: "Sample_Ore:60"));

        Assert.Equal(" 買う ", editor.Result()!.Title);

        editor.Title = "  売る  ";
        Assert.Equal("売る", editor.Result()!.Title);

        editor.Title = " 買う ";
        Assert.Equal(" 買う ", editor.Result()!.Title);
    }

    // 題に空白のある箱でも，何も触らずに決定した結果を当てると，計画は変わらない．
    [Fact]
    public void Result_UntouchedTitleWithSpaces_LeavesPlanUnchanged()
    {
        var (plan, id) = Plans.Manual(Plan.Empty, " 買う ", outputs: "Sample_Ore:60");
        var result = Create((ManualNode)plan.FindNode(id)!).Result()!;

        Assert.Same(plan, PlanEdits.UpdateManualNode(plan, id, result.Title, result.Inputs, result.Outputs));
    }

    // 題は空でもよい．
    [Fact]
    public void Result_EmptyTitle_IsAllowed()
    {
        var editor = Create();

        editor.Title = "";

        Assert.Equal("", editor.Result()!.Title);
    }

    // 英語では，既定の題と製品の名前が英語になる．
    [Fact]
    public void English_UsesEnglishNames()
    {
        var editor = Create(language: UiLanguage.English);

        Assert.Equal("Manual", editor.Title);
        Assert.Equal("Sample ore", editor.Products[0].Name);
    }

    // 見本のデータを選んだ状態で，窓の裏側を作る．
    private static ManualEditorViewModel Create(ManualNode? node = null, UiLanguage? language = null)
    {
        var state = new PlannerState(new Loc(language ?? UiLanguage.Japanese));
        state.SetDataset(SampleData.Load());
        return new ManualEditorViewModel(state, node);
    }

    // 欄の文字（小数第 4 位まで）では表せない量を持つ箱．
    private static ManualNode FineBox() =>
        Node("買う", inputs: "Sample_Fuel:0.00001", outputs: "Sample_Ore:1.23456");

    // 手入力の箱を作る．
    private static ManualNode Node(string title, string inputs = "", string outputs = "")
    {
        var (plan, id) = Plans.Manual(Plan.Empty, title, outputs, inputs);
        return (ManualNode)plan.FindNode(id)!;
    }

    private static ProductChoice Choice(ManualEditorViewModel editor, string productId) =>
        editor.Products.Single(product => product.ProductId == productId);

    // 行を（製品の ID，量の文字）の並びにする．
    private static (string, string)[] Amounts(IEnumerable<ManualRowViewModel> rows) =>
        rows.Select(row => (row.ProductId, row.AmountText)).ToArray();

    // 結果の行を（製品の ID，量）の並びにする．
    private static (string, decimal)[] Items(IEnumerable<ManualItem> items) =>
        items.Select(item => (item.ProductId, item.PerMonth)).ToArray();

    // 上がった PropertyChanged の名前を覚える．
    private static List<string?> Watch(ManualEditorViewModel editor)
    {
        var raised = new List<string?>();
        editor.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        return raised;
    }
}
