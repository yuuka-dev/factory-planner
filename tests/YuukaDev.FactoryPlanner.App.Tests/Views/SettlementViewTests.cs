using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.App.Panels;
using YuukaDev.FactoryPlanner.App.State;
using YuukaDev.FactoryPlanner.App.Themes;
using YuukaDev.FactoryPlanner.App.Views;
using YuukaDev.FactoryPlanner.Core.Settlements;

namespace YuukaDev.FactoryPlanner.App.Tests;

/// <summary>「集落」のページの画面のテスト．幅は，窓の幅が 1000 のときの中央と同じくらい．</summary>
public sealed class SettlementViewTests
{
    private static void OnScreen(SettlementInput input, Action<SettlementView, PlannerState, BindingErrorWatch, ViewHost> body,
        Action<PlannerState>? prepare = null, double height = 660) => Sta.Run(() =>
    {
        Loc.Instance.Language = UiLanguage.Japanese;
        try
        {
            using var watch = new BindingErrorWatch();
            var state = new PlannerState(Loc.Instance);
            state.SetDataset(SampleData.Load());
            prepare?.Invoke(state);
            state.Apply(PlanEdits.SetSettlement(state.Plan, input));
            var view = new SettlementView { DataContext = new SettlementViewModel(state) };
            using var host = new ViewHost(view, 480, height);
            body(view, state, watch, host);
        }
        finally
        {
            Loc.Instance.Language = UiLanguage.Japanese;
        }
    });

    // 入力と結果が出る．
    [Fact]
    public void Filled_Renders()
    {
        OnScreen(Filled(), (view, _, watch, _) =>
        {
            Assert.Empty(watch.Messages);
            var texts = Texts(view);
            foreach (var expected in new[]
                     {
                         "入力", "人口", "住宅", "食料", "見本のたんぱく質", "見本の主食", "見本の豆", "需要", "見本の給水", "未解放",
                         "医療", "病院", "医療品", "月あたりに要る量", "水・電力など", "電力", "1440 kW", "出てくる物", "見本の汚水",
                         "見本のごみ（目安）",
                     })
            {
                Assert.Contains(expected, texts);
            }

            Assert.DoesNotContain("このデータには集落の情報がありません．MOD を新しくして書き出し直してください．", texts);
            Assert.DoesNotContain("人口と供給する物を入れると，ここに量が出ます．", texts);
            Assert.Equal("4000", view.PopulationBox.Text);
            Assert.Equal("見本の住宅", Assert.IsType<SettlementChoice>(view.HousingList.SelectedItem).Label);
            Assert.Equal("見本の飲み薬", Assert.IsType<SettlementChoice>(view.MedicineList.SelectedItem).Label);
            string[] below =
            [
                "Unity（目安）", "全員が満たされているときの目安．", "住宅の増加率", "+15%", "食料の種類", "合計", "4.78",
                "ライン", "農場", "肥料", "替える", "全部作る", "計画に入れる", "外から要る物", "余る物",
            ];
            Assert.Empty(below.Except(texts));
            WindowShot.Save(view, "settlement-view");
        }, height: 1700);
    }

    // 「農場」「肥料」を選んで「替える」を押すと，作物の工程が入れ替わる．入力が空なら，集落向けの案内文．
    [Fact]
    public void FarmSwitch_AndEmptyHint()
    {
        OnScreen(SettlementInput.Empty, (view, state, watch, host) =>
        {
            Assert.Contains("人口と供給する物を入れると，ここにラインが出ます．", Texts(view));
            Assert.False(view.ReplaceFarm.IsEnabled);

            state.Apply(PlanEdits.SetSettlement(state.Plan, Filled()));
            host.Flush();
            view.FarmList.SelectedIndex = 2;
            host.Flush();
            Assert.True(view.ReplaceFarm.IsEnabled);

            ((IInvokeProvider)new ButtonAutomationPeer(view.ReplaceFarm).GetPattern(PatternInterface.Invoke)).Invoke();
            host.Flush();

            Assert.Equal("SampleGreenhouse", state.Plan.Chain.Choices["Sample_Grain"].BuildingId);
            Assert.DoesNotContain("人口と供給する物を入れると，ここにラインが出ます．", Texts(view));
            Assert.Empty(watch.Messages);
        });
    }

    // 英語でも，結び付けの失敗なく，選んだ項目の文字まで変わる．
    [Fact]
    public void English_SwitchesTexts()
    {
        OnScreen(Filled(), (view, _, watch, host) =>
        {
            Loc.Instance.Language = UiLanguage.English;
            host.Flush();

            var texts = Texts(view);
            foreach (var expected in new[]
                     {
                         "Inputs", "Population", "Food", "Sample bean", "Needed per month", "Water, power, etc.", "Power",
                         "Sample house", "Sample clinic", "Sample tonic",
                     })
            {
                Assert.Contains(expected, texts);
            }

            Assert.DoesNotContain("見本の住宅", texts);
            Assert.Empty(watch.Messages);
        });
    }

    // チェックと選ぶ欄を画面で変えると，計画と結果が変わる．チェックした部品は作り直さない（フォーカスが残る）．
    [Fact]
    public void Controls_ChangeThePlan()
    {
        OnScreen(SettlementInput.Empty with { Population = 4000 }, (view, state, watch, host) =>
        {
            var bean = Check(view, "見本の豆");
            Assert.True(bean.Focus());

            bean.IsChecked = true;
            host.Flush();

            Assert.Contains("Sample_Bean", state.Plan.Settlement.FoodProductIds);
            Assert.Same(bean, Check(view, "見本の豆"));
            Assert.Same(bean, Keyboard.FocusedElement);
            Assert.Contains("100", Texts(view));

            view.HousingList.SelectedIndex = 2;
            host.Flush();
            Assert.Equal("SampleHut", state.Plan.Settlement.HousingId);

            // 病院を選ぶまで，医療品は選べない
            Assert.False(view.MedicineList.IsEnabled);
            view.HospitalList.SelectedIndex = 1;
            host.Flush();
            Assert.True(view.MedicineList.IsEnabled);
            view.MedicineList.SelectedIndex = 1;
            host.Flush();
            Assert.Equal("Sample_Salve", state.Plan.Settlement.MedicalProductId);

            state.History.Undo();
            state.History.Undo();
            state.History.Undo();
            state.History.Undo();
            host.Flush();
            Assert.False(Check(view, "見本の豆").IsChecked);
            Assert.Equal(0, view.HousingList.SelectedIndex);
            Assert.Equal(0, view.HospitalList.SelectedIndex);
            Assert.Empty(watch.Messages);
        });
    }

    // 人口の欄は，Enter で確定する．読めない値は戻る．
    [Fact]
    public void Population_CommitsOnEnter()
    {
        OnScreen(SettlementInput.Empty, (view, state, watch, host) =>
        {
            Type(view.PopulationBox, "1200", Key.Enter);
            host.Flush();

            Assert.Equal(1200, state.Plan.Settlement.Population);
            Assert.NotSame(view.PopulationBox, Keyboard.FocusedElement);

            Type(view.PopulationBox, "たくさん", Key.Enter);
            host.Flush();
            Assert.Equal("1200", view.PopulationBox.Text);

            Type(view.PopulationBox, "77", Key.Escape);
            host.Flush();
            Assert.Equal("1200", view.PopulationBox.Text);
            Assert.Equal(1200, state.Plan.Settlement.Population);
            Assert.Empty(watch.Messages);
        });
    }

    // 今の人口が既定で出ている欄は，ページを開いても，欄を出入りしても，Enter を押しても，計画を変えない．
    [Fact]
    public void Population_Default_FocusingTheBox_DoesNotChangeThePlan()
    {
        using var temp = new TempFolder();
        OnScreen(SettlementInput.Empty, (view, state, watch, host) =>
        {
            var plan = state.Plan;
            Assert.Equal("1234", view.PopulationBox.Text);

            Assert.True(view.PopulationBox.Focus());
            host.Flush();
            Assert.True(view.HousingList.Focus());
            host.Flush();
            Type(view.PopulationBox, "1234", Key.Enter);
            host.Flush();

            Assert.Same(plan, state.Plan);
            Assert.False(state.History.CanUndo);
            Assert.Equal("1234", view.PopulationBox.Text);
            Assert.Empty(watch.Messages);
        }, state => state.SetDataset(SettlementTests.LoadChanged(temp,
            root => root["settlement"]!["currentPopulation"] = 1234)));
    }

    // テーマごとの，人口の欄と上下のボタンの見た目（人が目で見るための写し）．ボタンは入力の欄からはみ出さない．
    [Theory]
    [InlineData("dark")]
    [InlineData("white")]
    [InlineData("menhera-pink")]
    [InlineData("jirai")]
    public void PopulationSpin_FitsInTheInputs_InEveryTheme(string id)
    {
        OnScreen(Filled(), (view, _, watch, host) =>
        {
            try
            {
                AppTheme.Apply(AppTheme.Find(id));
                host.Flush();

                var box = view.PopulationBox;
                var boxRight = box.TranslatePoint(new Point(box.ActualWidth, 0), view.Inputs).X;
                foreach (var button in new[] { view.PopulationUp, view.PopulationDown })
                {
                    var area = button.TransformToAncestor(view.Inputs).TransformBounds(new Rect(button.RenderSize));
                    Assert.True(area.Width >= 10 && area.Height >= 8, $"{button.Name}: {area}");
                    Assert.True(area.Left >= boxRight, $"{button.Name} が欄に重なる: {area.Left} < {boxRight}");
                    Assert.True(area.Right <= view.Inputs.ActualWidth, $"{button.Name}: {area}");
                    Assert.False(button.Focusable);
                    Assert.Equal((400, 80), (button.Delay, button.Interval));
                }

                Assert.Empty(watch.Messages);
                WindowShot.Save(view, "spin-population-" + id);
            }
            finally
            {
                AppTheme.Apply(AppTheme.Default);
            }
        });
    }

    // 閉じた選ぶ欄の上で車輪を回しても，選択（計画）は変えず，ページを送る．
    [Fact]
    public void Wheel_OnClosedCombo_DoesNotChangeThePlan()
    {
        OnScreen(Filled(), (view, state, _, host) =>
        {
            var plan = state.Plan;
            Assert.True(view.HousingList.Focus());

            var preview = new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, -120)
            {
                RoutedEvent = UIElement.PreviewMouseWheelEvent,
            };
            view.HousingList.RaiseEvent(preview);
            host.Flush();

            Assert.True(preview.Handled);
            Assert.Same(plan, state.Plan);
        });
    }

    // データに無い ID の行は，「不明: ID」で出て，画面から外せる．
    [Fact]
    public void UnknownIds_Render_AndCanBeRemoved()
    {
        var input = SettlementInput.Empty with
        {
            HousingId = "Gone_House",
            FoodProductIds = SettlementInput.Empty.FoodProductIds.Add("Gone_Food"),
            ModuleByNeed = SettlementInput.Empty.ModuleByNeed.Add("Gone_Need", "Gone_Module"),
        };
        OnScreen(input, (view, state, watch, host) =>
        {
            var texts = Texts(view);
            Assert.Contains("不明: Gone_House", texts);
            Assert.Contains("不明: Gone_Food", texts);
            Assert.Contains("不明: Gone_Module", texts);

            Check(view, "不明: Gone_Food").IsChecked = false;
            host.Flush();
            Check(view, "不明: Gone_Module").IsChecked = false;
            host.Flush();
            view.HousingList.SelectedIndex = 0;
            host.Flush();

            Assert.True(state.Plan.Settlement.IsEmpty);
            Assert.DoesNotContain(Texts(view), text => text.Contains("Gone_", StringComparison.Ordinal));
            Assert.Empty(watch.Messages);
        });
    }

    // 施設が 2 つある需要は，選ぶ欄が出る．
    [Fact]
    public void Need_WithTwoModules_ShowsCombo()
    {
        using var temp = new TempFolder();
        var input = SettlementInput.Empty with
        {
            Population = 100,
            ModuleByNeed = SettlementInput.Empty.ModuleByNeed.Add("SampleNeedWater", "SampleWaterPost"),
        };
        OnScreen(input, (view, state, watch, host) =>
        {
            var combo = Assert.Single(VisualTree.Descendants<ComboBox>(view.NeedList), found => found.IsVisible);
            Assert.True(combo.IsEnabled);
            Assert.Equal(1, combo.SelectedIndex);

            combo.SelectedIndex = 0;
            host.Flush();

            Assert.Equal("SampleAWaterPost", state.Plan.Settlement.ModuleByNeed["SampleNeedWater"]);
            Assert.Contains("見本の古い給水所（未解放）", Texts(view));
            Assert.Empty(watch.Messages);
        }, state => state.SetDataset(SettlementTests.LoadChanged(temp, SettlementTests.AddLockedWaterPost)));
    }

    // 施設を選ぶ欄の項目を，マウスで押して選んでも，計画が変わる（例外にならない）．
    [Fact]
    public void NeedCombo_ChangesThePlan_WhenAnItemIsClicked()
    {
        using var temp = new TempFolder();
        var input = SettlementInput.Empty with
        {
            Population = 100,
            ModuleByNeed = SettlementInput.Empty.ModuleByNeed.Add("SampleNeedWater", "SampleWaterPost"),
        };
        OnScreen(input, (view, state, watch, host) =>
        {
            var combo = Assert.Single(VisualTree.Descendants<ComboBox>(view.NeedList), found => found.IsVisible);

            ComboClick.Select(combo, 0, host.Flush);

            Assert.Equal("SampleAWaterPost", state.Plan.Settlement.ModuleByNeed["SampleNeedWater"]);
            Assert.Equal(0, combo.SelectedIndex);
            Assert.Empty(watch.Messages);
        }, state => state.SetDataset(SettlementTests.LoadChanged(temp, SettlementTests.AddLockedWaterPost)));
    }

    // 住居・病院・薬・農場・肥料の欄の項目を，マウスで押して選べる（例外にならない）．
    [Fact]
    public void NamedCombos_Select_WhenAnItemIsClicked()
    {
        OnScreen(SettlementInput.Empty with { Population = 100 }, (view, _, watch, host) =>
        {
            foreach (var combo in new[] { view.HousingList, view.HospitalList, view.MedicineList, view.FarmList, view.FertilizerList })
            {
                Assert.True(combo.IsVisible, combo.Name);
                Assert.True(combo.Items.Count >= 2, combo.Name);
                var index = (combo.SelectedIndex + 1) % combo.Items.Count;

                ComboClick.Select(combo, index, host.Flush);

                Assert.True(index == combo.SelectedIndex, $"{combo.Name}: {combo.SelectedIndex}");
            }

            Assert.Empty(watch.Messages);
        });
    }

    // 集落の情報が無ければ，案内の文だけを出す．
    [Fact]
    public void NoData_ShowsOnlyTheGuide()
    {
        OnScreen(Filled(), (view, _, watch, _) =>
        {
            Assert.Equal(["このデータには集落の情報がありません．MOD を新しくして書き出し直してください．"], Texts(view));
            Assert.Empty(watch.Messages);
        }, state => state.SetDataset(null));
    }

    private static SettlementInput Filled() => SettlementInput.Empty with
    {
        Population = 4000,
        HousingId = "SampleHouse",
        FoodProductIds = SettlementInput.Empty.FoodProductIds.Add("Sample_Bean").Add("Sample_Grain"),
        ModuleByNeed = SettlementInput.Empty.ModuleByNeed
            .Add("SampleNeedWater", "SampleWaterPost")
            .Add("SampleNeedPower", "SamplePowerPost"),
        HospitalId = "SampleClinic",
        MedicalProductId = "Sample_Tonic",
    };

    private static void Type(TextBox box, string text, Key key)
    {
        Assert.True(box.Focus());
        box.Text = text;
        box.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(box)!, 0, key)
        {
            RoutedEvent = Keyboard.KeyDownEvent,
        });
    }

    private static CheckBox Check(DependencyObject root, string name) =>
        VisualTree.Descendants<CheckBox>(root)
            .Single(box => VisualTree.Descendants<TextBlock>(box).Any(text => text.Text == name));

    private static List<string> Texts(DependencyObject root) =>
        VisualTree.Descendants<TextBlock>(root).Where(text => text.IsVisible).Select(text => text.Text).ToList();
}
