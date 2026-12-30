using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.App.Panels;
using YuukaDev.FactoryPlanner.App.State;
using YuukaDev.FactoryPlanner.App.Views;
using YuukaDev.FactoryPlanner.Core.Chains;

namespace YuukaDev.FactoryPlanner.App.Tests;

/// <summary>「ライン」のページの画面のテスト．幅は，窓の幅が 1000 のときの中央と同じくらい．</summary>
public sealed class ChainViewTests
{
    private static void OnScreen(ChainInput input, Action<ChainView, PlannerState, BindingErrorWatch, ViewHost> body,
        double height = 700) => Sta.Run(() =>
    {
        Loc.Instance.Language = UiLanguage.Japanese;
        try
        {
            using var watch = new BindingErrorWatch();
            var state = new PlannerState(Loc.Instance);
            state.SetDataset(SampleData.Load());
            state.Apply(PlanEdits.SetChain(state.Plan, input));
            var view = new ChainView { DataContext = new ChainViewModel(state) };
            using var host = new ViewHost(view, 480, height);
            body(view, state, watch, host);
        }
        finally
        {
            Loc.Instance.Language = UiLanguage.Japanese;
        }
    });

    // 3 段の鎖と，副産物・余る物・合計が出る．
    [Fact]
    public void Chain_Renders()
    {
        OnScreen(Deep(), (view, _, watch, _) =>
        {
            Assert.Empty(watch.Messages);
            var texts = Texts(view);
            string[] expected =
            [
                "目標", "見本の部品", "全部作る", "全部外から", "計画に入れる",
                "台数は工程ごとに切り上げるので，計画の収支に不足や余りが出ることがあります．",
                "入力", "副産物", "作る", "処理", "外から要る物", "余る物", "合計", "建物", "建設コスト", "0.3 台 → 1 台",
            ];
            Assert.Empty(expected.Except(texts));

            Assert.DoesNotContain("目標の製品と量を足すと，ここにラインが出ます．", texts);
            Assert.DoesNotContain("副産物で足りています", texts);
            WindowShot.Save(view, "chain-view");
        }, height: 1150);
    }

    // 作物の工程があると，作付けの欄が出る．無ければ出ない．
    [Fact]
    public void Rotation_Renders()
    {
        OnScreen(ChainTests.Input([("Sample_Grain", 400), ("Sample_Bean", 120)]), (view, _, watch, _) =>
        {
            var results = VisualTree.Descendants<ChainResultView>(view).Single();
            Assert.True(results.Rotation.IsVisible);
            var texts = Texts(results.Rotation);
            string[] expected =
            [
                "作付け", "面数は，同じ作物を続けない前提の目安．作付けは自動で決めた一例．", "見本の畑（肥料: 見本の鉱物肥料）",
                "面 1", "作物", "必要な面数", "実際の面数", "需要", "できる量", "見本の豆の作物", "見本の穀物の作物",
            ];
            Assert.Empty(expected.Except(texts));
            Assert.DoesNotContain("足りない作物があります．", texts);
            Assert.Empty(watch.Messages);
            WindowShot.Save(view, "chain-rotation");
        }, height: 900);
        OnScreen(Deep(), (view, _, _, _) =>
            Assert.False(VisualTree.Descendants<ChainResultView>(view).Single().Rotation.IsVisible));
    }

    // 何も無ければ，案内の文と，押せないボタン．
    [Fact]
    public void Empty_ShowsHint()
    {
        OnScreen(ChainInput.Empty, (view, _, watch, _) =>
        {
            Assert.Contains("目標の製品と量を足すと，ここにラインが出ます．", Texts(view));
            var results = VisualTree.Descendants<ChainResultView>(view).Single();
            Assert.False(results.MakeAll.IsEnabled);
            Assert.False(results.ExternalAll.IsEnabled);
            Assert.False(results.AppendToPlan.IsEnabled);
            Assert.False(view.AddButton.IsEnabled);
            Assert.False(view.MatchList.IsVisible);
            Assert.Empty(watch.Messages);
        });
    }

    // 探す欄に打つと一覧が開き，押して選んで，足す．
    [Fact]
    public void Picker_PickAndAdd()
    {
        OnScreen(ChainInput.Empty, (view, state, watch, host) =>
        {
            Assert.True(view.SearchBox.Focus());
            view.SearchBox.Text = "板";
            host.Flush();
            Assert.True(view.MatchList.IsVisible);
            var match = Assert.Single(VisualTree.Descendants<Button>(view.Matches));
            view.SearchBox.Text = "見本";
            host.Flush();
            Assert.Single(VisualTree.Descendants<VirtualizingStackPanel>(view.Matches));    // 見える分だけを作る
            WindowShot.Save(view, "chain-picker");
            view.SearchBox.Text = "板";
            host.Flush();
            match = Assert.Single(VisualTree.Descendants<Button>(view.Matches));

            Invoke(match, host);

            Assert.False(view.MatchList.IsVisible);
            Assert.Equal("見本の板", view.SearchBox.Text);
            Assert.Same(view.SearchBox, Keyboard.FocusedElement);
            Assert.True(view.AddButton.IsEnabled);

            Invoke(view.AddButton, host);

            Assert.Equal("Sample_Plate", Assert.Single(state.Plan.Chain.Targets).ProductId);
            Assert.Equal("", view.SearchBox.Text);
            Assert.Empty(watch.Messages);
        });
    }

    // Enter で選んで足せる．Esc と，フォーカスが外れたときは，一覧を閉じる．
    [Fact]
    public void Picker_Keys()
    {
        OnScreen(ChainInput.Empty, (view, state, _, host) =>
        {
            Assert.True(view.SearchBox.Focus());
            view.SearchBox.Text = "部品";
            Press(view.SearchBox, Key.Enter);
            Press(view.SearchBox, Key.Enter);
            host.Flush();
            Assert.Equal("Sample_Part", Assert.Single(state.Plan.Chain.Targets).ProductId);

            view.OpenList.IsChecked = true;
            host.Flush();
            Assert.True(view.MatchList.IsVisible);

            // ↓ で一覧へ移っても，閉じない
            Press(view.SearchBox, Key.Down);
            host.Flush();
            var focused = Assert.IsType<Button>(Keyboard.FocusedElement);
            Assert.Same(VisualTree.Descendants<Button>(view.Matches).First(), focused);
            Assert.True(view.MatchList.IsVisible);

            Assert.True(view.SearchBox.Focus());
            Press(view.SearchBox, Key.Escape);
            host.Flush();
            Assert.False(view.MatchList.IsVisible);

            view.SearchBox.Text = "板";
            host.Flush();
            var amount = VisualTree.Descendants<TextBox>(view.TargetList).Single();
            Assert.True(amount.Focus());
            host.Flush();
            Assert.False(view.MatchList.IsVisible);
        });
    }

    // 量の欄は Enter で確定する．
    [Fact]
    public void Amount_CommitsOnEnter()
    {
        OnScreen(Deep(), (view, state, watch, host) =>
        {
            var amount = VisualTree.Descendants<TextBox>(view.TargetList).Single();
            Assert.True(amount.Focus());
            amount.Text = "24";
            Press(amount, Key.Enter);
            host.Flush();

            Assert.Equal(24, state.Plan.Chain.Targets[0].PerMonth);
            Assert.NotSame(amount, Keyboard.FocusedElement);
            Assert.Empty(watch.Messages);
        });
    }

    // 「作る」・工程の選ぶ欄・「処理」の欄・「全部外から」が，画面から効く．
    [Fact]
    public void Buttons_AndCombos_ChangeThePlan()
    {
        var input = ChainTests.Input([("Sample_Plate", 24)]);
        OnScreen(input, (view, state, watch, host) =>
        {
            var make = VisualTree.Descendants<Button>(view)
                .First(button => button.IsVisible && Equals(button.Content, "作る")
                    && button.DataContext is ChainInputRow { ProductId: "Sample_Melt" });
            Invoke(make, host);
            Assert.True(state.Plan.Chain.Choices.ContainsKey("Sample_Melt"));

            var surplus = VisualTree.Descendants<ComboBox>(view)
                .Single(combo => combo.IsVisible && combo.DataContext is ChainFlowRow { ProductId: "Sample_Fume" });
            surplus.SelectedIndex = 1;
            host.Flush();
            Assert.True(state.Plan.Chain.Choices.ContainsKey("Sample_Fume"));

            var melt = VisualTree.Descendants<ComboBox>(view)
                .Single(combo => combo.IsVisible && combo.DataContext is ChainAssignmentRow { ProductId: "Sample_Melt" });
            melt.SelectedIndex = 0;
            host.Flush();
            Assert.False(state.Plan.Chain.Choices.ContainsKey("Sample_Melt"));

            var results = VisualTree.Descendants<ChainResultView>(view).Single();
            Invoke(results.MakeAll, host);
            Assert.True(state.Plan.Chain.Choices.ContainsKey("Sample_Melt"));
            Invoke(results.ExternalAll, host);
            Assert.Empty(state.Plan.Chain.Choices);
            Assert.Empty(watch.Messages);
        });
    }

    // 選ぶ欄の項目を，マウスで押して選んでも，計画が変わる（例外にならない）．
    [Fact]
    public void Combos_ChangeThePlan_WhenAnItemIsClicked()
    {
        var input = ChainTests.Input([("Sample_Plate", 24)]);
        OnScreen(input, (view, state, watch, host) =>
        {
            var make = VisualTree.Descendants<Button>(view)
                .First(button => button.IsVisible && Equals(button.Content, "作る")
                    && button.DataContext is ChainInputRow { ProductId: "Sample_Melt" });
            Invoke(make, host);

            var surplus = VisualTree.Descendants<ComboBox>(view)
                .Single(combo => combo.IsVisible && combo.DataContext is ChainFlowRow { ProductId: "Sample_Fume" });
            ComboClick.Select(surplus, 1, host.Flush);
            Assert.True(state.Plan.Chain.Choices.ContainsKey("Sample_Fume"));

            var melt = VisualTree.Descendants<ComboBox>(view)
                .Single(combo => combo.IsVisible && combo.DataContext is ChainAssignmentRow { ProductId: "Sample_Melt" });
            ComboClick.Select(melt, 0, host.Flush);
            Assert.False(state.Plan.Chain.Choices.ContainsKey("Sample_Melt"));
            Assert.Empty(watch.Messages);
        });
    }

    // 閉じた選ぶ欄の上の車輪は，計画を変えない．
    [Fact]
    public void Wheel_OnClosedCombo_DoesNotChangeThePlan()
    {
        OnScreen(Deep(), (view, state, _, host) =>
        {
            var plan = state.Plan;
            var combo = VisualTree.Descendants<ComboBox>(view).First(found => found.IsVisible);
            Assert.True(combo.Focus());

            var preview = new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, -120)
            {
                RoutedEvent = UIElement.PreviewMouseWheelEvent,
            };
            combo.RaiseEvent(preview);
            host.Flush();

            Assert.True(preview.Handled);
            Assert.Same(plan, state.Plan);
        });
    }

    // データが無ければ，案内の文だけ．
    [Fact]
    public void NoData_ShowsOnlyTheGuide()
    {
        OnScreen(Deep(), (view, state, watch, host) =>
        {
            state.SetDataset(null);
            host.Flush();

            Assert.Equal(["データを選ぶと，ここでラインを組めます．"], Texts(view));
            Assert.Empty(watch.Messages);
        });
    }

    // 部品 → 板 → 溶湯の 3 段と，煙の処理
    internal static ChainInput Deep() => ChainTests.Input([("Sample_Part", 12)],
        ("Sample_Plate", "SampleCaster", "SampleCastPlate"),
        ("Sample_Melt", "SampleSmelter", "SampleSmeltOre"),
        ("Sample_Fume", "SampleVent", "SampleVentFume"));

    private static void Invoke(Button button, ViewHost host)
    {
        ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)).Invoke();
        host.Flush();
    }

    private static void Press(UIElement target, Key key)
    {
        var source = PresentationSource.FromVisual(target)!;
        var preview = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        target.RaiseEvent(preview);
        if (!preview.Handled)
        {
            target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.KeyDownEvent });
        }
    }

    private static List<string> Texts(DependencyObject root) =>
        VisualTree.Descendants<TextBlock>(root).Where(text => text.IsVisible).Select(text => text.Text).ToList();
}
