using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Nodify;
using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.App.Services;
using YuukaDev.FactoryPlanner.App.Shell;
using YuukaDev.FactoryPlanner.App.State;
using YuukaDev.FactoryPlanner.App.Themes;
using YuukaDev.FactoryPlanner.App.Views;
using YuukaDev.FactoryPlanner.Core.Settlements;

namespace YuukaDev.FactoryPlanner.App.Tests;

/// <summary>
/// 窓の全体のテスト．裏側は一時フォルダの根で本物を組み，窓は <see cref="FakeDialogs"/> が受ける．
/// 出すときは，画面の外に出し，前に出さない（作者が同じ PC を使っている）．
/// </summary>
public sealed class MainWindowTests
{
    private sealed class Fixture : IDisposable
    {
        private MainWindow? _window;

        public Fixture(bool withDataset)
        {
            Paths = new AppPaths(Temp.Path);
            Log = new AppLog(Paths);
            Settings = new SettingsStore(Paths, Log);
            Settings.Save(new AppSettings("ja", null, [], null));
            if (withDataset)
            {
                SampleData.CopyTo(Paths.DatasetsRoot, "A-factory");
            }

            ViewModel = new MainViewModel(new PlannerState(Loc.Instance), new DatasetLibrary(Paths, Log), Settings,
                IconCache.Shared, Log, Dialogs);
        }

        public TempFolder Temp { get; } = new();

        public AppPaths Paths { get; }

        public AppLog Log { get; }

        public SettingsStore Settings { get; }

        public FakeDialogs Dialogs { get; } = new();

        public MainViewModel ViewModel { get; }

        public MainWindow Window => _window ??= new MainWindow(ViewModel);

        // 画面の外に，前に出さずに出す（XAML の既定は画面の中央なので，位置の決め方も変える）
        public MainWindow Show(double width = 1280, double height = 760)
        {
            var window = Window;
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = -32000;
            window.Top = -32000;
            window.ShowActivated = false;
            window.ShowInTaskbar = false;
            window.Width = width;
            window.Height = height;
            window.Show();
            Flush();
            return window;
        }

        public void Flush() => ViewHost.Flush(Window);

        public EditorView Editor => VisualTree.Descendants<EditorView>(Window).Single();

        public void Dispose()
        {
            if (_window is not null)
            {
                // 未保存の確認で閉じられないことが無いように，捨てる答えにして閉じる
                Dialogs.NextSaveChoice = SaveChoice.Discard;
                Mouse.Capture(null);
                _window.Close();
            }

            Temp.Dispose();
        }
    }

    private static void Run(Action<Fixture> body, bool withDataset = true) => Sta.Run(() =>
    {
        Loc.Instance.Language = UiLanguage.Japanese;
        try
        {
            using var fixture = new Fixture(withDataset);
            body(fixture);
        }
        finally
        {
            Loc.Instance.Language = UiLanguage.Japanese;
        }
    });

    // ----- 作る・出す -----

    // 窓を出している間は取り込みのフォルダを見張り，閉じたらやめる．
    [Fact]
    public void Window_WatchesImports_UntilClosed()
    {
        Run(fixture =>
        {
            var dataset = Path.Combine(fixture.Paths.DatasetsRoot, "A-factory");
            fixture.ViewModel.Start(null);
            var window = fixture.Show();

            var first = ImportFiles.Write(dataset, "a.json", ImportFiles.Chain());
            Assert.True(Pump.Until(() => fixture.ViewModel.State.Book.Tabs.Count == 2));
            Assert.False(File.Exists(first));

            fixture.Dialogs.NextSaveChoice = SaveChoice.Discard;
            window.Close();
            var second = ImportFiles.Write(dataset, "b.json", ImportFiles.Chain());
            Pump.For(TimeSpan.FromMilliseconds(1000));

            Assert.Equal(2, fixture.ViewModel.State.Book.Tabs.Count);
            Assert.True(File.Exists(second));
        });
    }

    // 窓は，Application なしでも作れる（見せはしない）．
    [Fact]
    public void Window_CanBeCreated()
    {
        Run(fixture => Assert.Equal("無題 — Factory Planner", fixture.Window.Title));
    }

    // 見本のデータ（dataset.json と，アイコン 19 個）が，EXE に入っている．
    [Fact]
    public void Sample_IsEmbedded()
    {
        var names = typeof(MainWindow).Assembly.GetManifestResourceNames();

        Assert.Contains("sample/dataset.json", names);
        Assert.Equal(19, names.Count(name => name.StartsWith("sample/icons", StringComparison.Ordinal)));
    }

    // 計画 P を出して，結び付けの失敗が無い．3 つの画面が 1 つずつある．
    [Fact]
    public void PlanP_Renders_WithoutBindingErrors()
    {
        Run(fixture =>
        {
            using var watch = new BindingErrorWatch();
            fixture.ViewModel.Start(null);
            fixture.ViewModel.State.Apply(ViewPlans.P().Plan);
            var window = fixture.Show();

            Assert.Empty(watch.Messages);
            Assert.Single(VisualTree.Descendants<EditorView>(window));
            Assert.Single(VisualTree.Descendants<RecipeListView>(window));
            Assert.Single(VisualTree.Descendants<BalanceView>(window));
            WindowShot.Save((FrameworkElement)window.Content, "main-plan-p");
        });
    }

    // 題は裏側に合わせる（未保存の印）．
    [Fact]
    public void Title_FollowsViewModel()
    {
        Run(fixture =>
        {
            fixture.ViewModel.Start(null);
            var window = fixture.Show();

            AddBox(fixture.ViewModel);
            fixture.Flush();

            Assert.Equal("無題* — Factory Planner", window.Title);
        });
    }

    // 上の帯の「データ」の一覧は右に寄り，窓が狭くても見出しが隠れない．
    [Fact]
    public void Bar_DatasetListStaysRight_AndItsLabelStaysVisible()
    {
        Run(fixture =>
        {
            fixture.ViewModel.Start(null);
            var window = fixture.Show(1400, 720);
            var content = (FrameworkElement)window.Content;
            double Left(FrameworkElement element) => element.TransformToAncestor(content).Transform(new Point()).X;
            double Right(FrameworkElement element) => Left(element) + element.ActualWidth;

            // 広い窓: 一覧は右（読み込み直しのボタンのすぐ左），見出しはその左
            Assert.InRange(Left(window.ReloadButton) - Right(window.DatasetList), 0, 12);
            Assert.True(Right(window.DatasetLabel) <= Left(window.DatasetList));
            Assert.True(Left(window.DatasetLabel) - Right(window.ArrangeButton) > 100);

            // 最小の幅: 一覧のほうが縮み，見出しは「整列」のボタンと一覧の間に残る
            window.Width = window.MinWidth;
            fixture.Flush();
            Assert.True(window.DatasetLabel.ActualWidth > 10);
            Assert.True(Left(window.DatasetLabel) >= Right(window.ArrangeButton));
            Assert.True(Right(window.DatasetLabel) <= Left(window.DatasetList));
            Assert.InRange(Left(window.ReloadButton) - Right(window.DatasetList), 0, 12);
        });
    }

    // 「データ」の一覧は，選んでいるときは狭くまで縮み，吹き出しに選んでいるデータの名前が出る．
    [Fact]
    public void Bar_DatasetList_Selected_ShrinksAndShowsTooltip()
    {
        Run(fixture =>
        {
            using var watch = new BindingErrorWatch();
            fixture.ViewModel.Start(null);
            var window = fixture.Show();

            Assert.Equal(60, window.DatasetList.MinWidth);
            Assert.Equal(fixture.ViewModel.SelectedDataset!.Label, window.DatasetList.ToolTip);
            Assert.Empty(watch.Messages);
        });
    }

    // 項目があっても何も選んでいなければ（どれも使えないとき），一覧は広めの幅のままで，吹き出しは出ない．
    [Fact]
    public void Bar_DatasetList_NothingSelected_KeepsWidth_AndHasNoTooltip()
    {
        Run(fixture =>
        {
            using var watch = new BindingErrorWatch();
            var folder = Path.Combine(fixture.Paths.DatasetsRoot, "Broken");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "dataset.json"), "{");
            fixture.ViewModel.Start(null);
            var window = fixture.Show();

            Assert.NotEmpty(window.DatasetList.Items);
            Assert.Null(window.DatasetList.SelectedItem);
            Assert.Equal(140, window.DatasetList.MinWidth);
            Assert.Null(window.DatasetList.ToolTip);
            Assert.Empty(watch.Messages);
        }, withDataset: false);
    }

    // 上の帯の「整列」は，裏側の命令に結び付き，箱が 2 つ以上になると押せる．
    [Fact]
    public void ArrangeButton_IsBoundToArrangeCommand()
    {
        Run(fixture =>
        {
            using var watch = new BindingErrorWatch();
            fixture.ViewModel.Start(null);
            var window = fixture.Show();

            Assert.Same(fixture.ViewModel.ArrangeCommand, window.ArrangeButton.Command);
            Assert.Equal("整列", window.ArrangeButton.Content);
            Assert.Equal("箱を，線の向きに沿って並べ直す", window.ArrangeButton.ToolTip);
            Assert.False(window.ArrangeButton.IsEnabled);

            AddBox(fixture.ViewModel);
            AddBox(fixture.ViewModel);
            fixture.Flush();

            Assert.True(window.ArrangeButton.IsEnabled);
            Assert.Empty(watch.Messages);
        });
    }

    // ----- 案内 -----

    // データが無ければ，入れ方の案内を出す．
    [Fact]
    public void NoDataset_ShowsGuide()
    {
        Run(fixture =>
        {
            using var watch = new BindingErrorWatch();
            fixture.ViewModel.Start(null);
            var window = fixture.Show();

            Assert.True(VisualTree.Descendants<EmptyStateView>(window).Single().IsVisible);
            var texts = VisibleTexts(window);
            Assert.Contains("データがありません", texts);
            Assert.Contains("見本のデータで試す", texts);
            Assert.Empty(watch.Messages);
            WindowShot.Save((FrameworkElement)window.Content, "main-empty");
        }, withDataset: false);
    }

    // 見本を使うと案内が消え，上の一覧に［見本］が出る．
    [Fact]
    public void Guide_HidesAfterUsingSample()
    {
        Run(fixture =>
        {
            fixture.ViewModel.Start(null);
            var window = fixture.Show();

            fixture.ViewModel.UseSampleCommand.Execute(null);
            fixture.Flush();

            Assert.False(VisualTree.Descendants<EmptyStateView>(window).Single().IsVisible);
            Assert.Contains(VisibleTexts(window.DatasetList), text => text.Contains("［見本］", StringComparison.Ordinal));
        }, withDataset: false);
    }

    // ----- ページの切り替え -----

    // 「集落」にすると集落のページが出て編集面が隠れる．左と右の欄はそのまま．戻すと編集面の大きさは変わらない．
    [Fact]
    public void PageTabs_SwitchTheCentre()
    {
        Run(fixture =>
        {
            using var watch = new BindingErrorWatch();
            fixture.ViewModel.Start(null);
            // 窓の幅は，CI の画面（1024 × 768）でも抑えられないものにする
            var window = fixture.Show(1000, 720);
            var settlement = VisualTree.Descendants<SettlementView>(window).Single();
            var viewport = fixture.ViewModel.Editor.ViewportSize;
            Assert.False(settlement.IsVisible);
            Assert.True(fixture.Editor.IsVisible);
            Assert.True(window.PlanTab.IsChecked);

            window.SettlementTab.IsChecked = true;
            fixture.Flush();

            Assert.Equal(MainPage.Settlement, fixture.ViewModel.Page);
            Assert.False(window.PlanTab.IsChecked);
            Assert.True(settlement.IsVisible);
            Assert.False(fixture.Editor.IsVisible);
            Assert.True(VisualTree.Descendants<RecipeListView>(window).Single().IsVisible);
            Assert.True(VisualTree.Descendants<BalanceView>(window).Single().IsVisible);

            fixture.ViewModel.State.Apply(PlanEdits.SetSettlement(fixture.ViewModel.State.Plan, SettlementInput.Empty with
            {
                Population = 10000,
                HousingId = "SampleHouse",
                FoodProductIds = SettlementInput.Empty.FoodProductIds.Add("Sample_Bean").Add("Sample_Grain").Add("Sample_Root"),
                ModuleByNeed = SettlementInput.Empty.ModuleByNeed
                    .Add("SampleNeedWater", "SampleWaterPost")
                    .Add("SampleNeedPower", "SamplePowerPost"),
                HospitalId = "SampleClinic",
                MedicalProductId = "Sample_Tonic",
            }));
            fixture.Flush();

            Assert.Contains("月あたりに要る量", VisibleTexts(window));
            Assert.Contains("3600 kW", VisibleTexts(window));
            WindowShot.Save((FrameworkElement)window.Content, "main-settlement");

            window.PlanTab.IsChecked = true;
            fixture.Flush();

            Assert.False(settlement.IsVisible);
            Assert.True(fixture.Editor.IsVisible);
            Assert.Equal(viewport, fixture.ViewModel.Editor.ViewportSize);
            Assert.Empty(watch.Messages);
        });
    }

    // 切り替えの並びは「計画｜ライン｜集落」．「ライン」にすると，目標と工程の行が出る．
    [Fact]
    public void PageTabs_ChainPage()
    {
        Run(fixture =>
        {
            using var watch = new BindingErrorWatch();
            fixture.ViewModel.Start(null);
            var window = fixture.Show(1040, 760);
            Assert.Equal(["計画", "ライン", "集落"], VisualTree.Descendants<RadioButton>(window.PageTabs)
                .Select(tab => (string)tab.Content).ToArray());
            var chain = VisualTree.Descendants<ChainView>(window).Single();
            Assert.False(chain.IsVisible);
            fixture.ViewModel.State.Apply(PlanEdits.SetChain(fixture.ViewModel.State.Plan, ChainViewTests.Deep()));

            window.ChainTab.IsChecked = true;
            fixture.Flush();

            Assert.True(chain.IsVisible);
            Assert.False(fixture.Editor.IsVisible);
            Assert.False(VisualTree.Descendants<SettlementView>(window).Single().IsVisible);
            Assert.Contains("見本の部品", VisibleTexts(chain));
            WindowShot.Save((FrameworkElement)window.Content, "main-chain");

            // 「計画に入れる」で，「計画」のページへ移り，箱が見える
            var results = VisualTree.Descendants<ChainResultView>(chain).Single();
            Assert.True(results.AppendToPlan.IsEnabled);
            results.AppendToPlan.Command.Execute(null);
            fixture.Flush();

            Assert.True(window.PlanTab.IsChecked);
            Assert.True(fixture.Editor.IsVisible);
            Assert.Equal(4, fixture.ViewModel.State.Plan.Nodes.Count);
            WindowShot.Save((FrameworkElement)window.Content, "main-chain-appended");
            Assert.Empty(watch.Messages);
        });
    }

    // データが無いときの入れ方の案内は「計画」だけ．「集落」では，集落の案内を出す．
    [Fact]
    public void NoDataset_SettlementPage_ShowsItsOwnGuide()
    {
        Run(fixture =>
        {
            fixture.ViewModel.Start(null);
            var window = fixture.Show();

            window.SettlementTab.IsChecked = true;
            fixture.Flush();

            Assert.False(VisualTree.Descendants<EmptyStateView>(window).Single().IsVisible);
            Assert.Contains("このデータには集落の情報がありません．MOD を新しくして書き出し直してください．", VisibleTexts(window));
        }, withDataset: false);
    }

    // 打ちかけの人口は，欄の外を押しても，ページを替えても，確定する．
    [Fact]
    public void Population_TypedThenPressElsewhere_Commits()
    {
        Run(fixture =>
        {
            fixture.ViewModel.Start(null);
            var window = fixture.Show();
            window.SettlementTab.IsChecked = true;
            fixture.Flush();
            var box = VisualTree.Descendants<SettlementView>(window).Single().PopulationBox;
            Assert.True(box.Focus());
            box.Text = "500";

            Press(Place(window, "balance"));
            fixture.Flush();

            Assert.Equal(500, fixture.ViewModel.State.Plan.Settlement.Population);
            Assert.True(window.HasUnsavedChanges());
        });
    }

    // ----- 上下のボタン -----

    // 打ちかけたまま箱の台数のボタンを押すと，打ちかけをもとに 1 回だけ確定する（先に打ちかけを確定しない）．欄のフォーカスは残る．
    [Theory]
    [InlineData("CountUp", 8)]
    [InlineData("CountDown", 6)]
    public void SpinClick_OnTheCount_StepsFromTheTypedValue_Once(string name, int expected)
    {
        Run(fixture =>
        {
            fixture.ViewModel.Start(null);
            fixture.Show();
            var box = TypeCount(fixture, "7");

            PressByMouse(Spin(fixture.Editor, name));
            fixture.Flush();

            Assert.Equal(expected, Count(fixture));
            Assert.Equal(expected.ToString(CultureInfo.InvariantCulture), box.Text);
            Assert.Same(box, Keyboard.FocusedElement);
            fixture.ViewModel.State.History.Undo();
            Assert.Equal(1, Count(fixture));
        });
    }

    // 人口の欄も同じ．打ちかけの "95" で下を押すと 90 になり，元に戻すと，打つ前の人口に戻る．
    [Theory]
    [InlineData("PopulationUp", 100L)]
    [InlineData("PopulationDown", 90L)]
    public void SpinClick_OnThePopulation_StepsFromTheTypedValue_Once(string name, long expected)
    {
        Run(fixture =>
        {
            fixture.ViewModel.Start(null);
            var window = fixture.Show();
            var state = fixture.ViewModel.State;
            state.Apply(PlanEdits.SetSettlement(state.Plan, SettlementInput.Empty with { Population = 1240 }));
            window.SettlementTab.IsChecked = true;
            fixture.Flush();
            var view = VisualTree.Descendants<SettlementView>(window).Single();
            var box = view.PopulationBox;
            Assert.True(box.Focus());
            box.Text = "95";

            PressByMouse(Spin(view, name));
            fixture.Flush();

            Assert.Equal(expected, state.Plan.Settlement.Population);
            Assert.Equal(expected.ToString(CultureInfo.InvariantCulture), box.Text);
            Assert.Same(box, Keyboard.FocusedElement);
            state.History.Undo();
            Assert.Equal(1240, state.Plan.Settlement.Population);
        });
    }

    // 欄にフォーカスがあるまま上下のボタンを押すと，新しい値の全部が選ばれる（続けて打つと，置き換わる）．
    [Theory]
    [InlineData("count", "2")]
    [InlineData("population", "1250")]
    public void SpinClick_WithTheBoxFocused_SelectsAllAgain(string kind, string stepped)
    {
        Run(fixture =>
        {
            var (box, up) = SpinTarget(fixture, kind);
            Assert.True(box.Focus());
            fixture.Flush();
            Assert.Equal(box.Text, box.SelectedText);

            PressByMouse(up);
            fixture.Flush();

            Assert.Equal(stepped, box.Text);
            Assert.Same(box, Keyboard.FocusedElement);
            Assert.True(box.Text == box.SelectedText,
                $"Text={box.Text} SelectedText={box.SelectedText} CaretIndex={box.CaretIndex}");

            // 打ったときと同じく，選んでいる所を置き換える
            box.SelectedText = "5";
            Assert.Equal("5", box.Text);
        });
    }

    // 欄にフォーカスが無ければ，ボタンを押しても，欄へ移さない．
    [Theory]
    [InlineData("count")]
    [InlineData("population")]
    public void SpinClick_WithoutFocus_DoesNotMoveFocusToTheBox(string kind)
    {
        Run(fixture =>
        {
            var (box, up) = SpinTarget(fixture, kind);
            Assert.NotSame(box, Keyboard.FocusedElement);

            PressByMouse(up);
            fixture.Flush();

            Assert.NotSame(box, Keyboard.FocusedElement);
            Assert.False(box.IsKeyboardFocusWithin);
        });
    }

    // ----- データの一覧 -----

    // 使えないデータは，一覧で押せない．
    [Fact]
    public void DatasetCombo_DisablesUnusableItems()
    {
        Run(fixture =>
        {
            AddBrokenDataset(fixture);
            fixture.ViewModel.Start(null);
            var window = fixture.Show();

            var usable = fixture.ViewModel.Datasets.Single(option => option.Choice.IsUsable);
            var broken = fixture.ViewModel.Datasets.Single(option => !option.Choice.IsUsable);

            Assert.True(Item(window, usable).IsEnabled);
            Assert.False(Item(window, broken).IsEnabled);
        });

        // 一覧を開かずに（開くと画面に出る），項目の見た目を 1 件ずつ当てる
        static ComboBoxItem Item(MainWindow window, DatasetOption option) =>
            new() { DataContext = option, Style = window.DatasetList.ItemContainerStyle };
    }

    // 裏側が受け付けなかった選択は，前の項目に戻る．
    [Fact]
    public void DatasetCombo_ResyncsWhenSelectionIsRejected()
    {
        Run(fixture =>
        {
            AddBrokenDataset(fixture);
            fixture.ViewModel.Start(null);
            var window = fixture.Show();
            var before = window.DatasetList.SelectedItem;
            Assert.NotNull(before);

            window.DatasetList.SelectedItem = fixture.ViewModel.Datasets.Single(option => !option.Choice.IsUsable);
            fixture.Flush();

            Assert.Same(before, window.DatasetList.SelectedItem);
            Assert.Same(before, fixture.ViewModel.SelectedDataset);
        });
    }

    // 番号で選んだとき（一覧の中で選んだときに近い道）も，受け付けられなければ前の項目に戻る．
    [Fact]
    public void DatasetCombo_ResyncsAfterRejectedPick()
    {
        Run(fixture =>
        {
            AddBrokenDataset(fixture);
            fixture.ViewModel.Start(null);
            var window = fixture.Show();
            var before = window.DatasetList.SelectedItem;
            var broken = fixture.ViewModel.Datasets.Single(option => !option.Choice.IsUsable);

            window.DatasetList.SelectedIndex = fixture.ViewModel.Datasets.IndexOf(broken);
            fixture.Flush();

            Assert.Same(before, window.DatasetList.SelectedItem);
            Assert.Same(before, fixture.ViewModel.SelectedDataset);
        });
    }

    // 読み直しても，一覧の選択は同じデータのまま．
    [Fact]
    public void Reload_KeepsComboSelection()
    {
        Run(fixture =>
        {
            fixture.ViewModel.Start(null);
            var window = fixture.Show();
            var folder = fixture.ViewModel.SelectedDataset!.Choice.FolderPath;

            fixture.ViewModel.ReloadDatasetsCommand.Execute(null);
            fixture.Flush();

            var selected = Assert.IsType<DatasetOption>(window.DatasetList.SelectedItem);
            Assert.Equal(folder, selected.Choice.FolderPath);
            Assert.Same(fixture.ViewModel.SelectedDataset, selected);
        });
    }

    // 上の帯の選ぶ欄（データ・言語）の項目を，マウスで押して選べる（例外にならない）．
    [Fact]
    public void BarCombos_Select_WhenAnItemIsClicked()
    {
        Run(fixture =>
        {
            using var watch = new BindingErrorWatch();
            SampleData.CopyTo(fixture.Paths.DatasetsRoot, "B-factory");
            fixture.ViewModel.Start(null);
            var window = fixture.Show();
            Assert.Equal(2, window.DatasetList.Items.Count);
            var other = 1 - window.DatasetList.SelectedIndex;
            var folder = fixture.ViewModel.Datasets[other].Choice.FolderPath;

            ComboClick.Select(window.DatasetList, other, fixture.Flush);

            Assert.Equal(folder, fixture.ViewModel.SelectedDataset!.Choice.FolderPath);
            Assert.Same(fixture.ViewModel.SelectedDataset, window.DatasetList.SelectedItem);

            // いまと違う言語を押す（設定は日本語なので，先頭の英語）
            const int target = 0;

            ComboClick.Select(window.LanguageList, target, fixture.Flush);

            Assert.Equal(UiLanguage.All[target], fixture.ViewModel.SelectedLanguage.Language);
            Assert.Equal(target, window.LanguageList.SelectedIndex);
            Assert.Empty(watch.Messages);
        });
    }

    // ----- 言語 -----

    // 言語を変えると，窓の中の文字のフォントが，その言語のものになる（出したまま替わる）．
    [Fact]
    public void Language_SwitchesTheFont()
    {
        Run(fixture =>
        {
            using var watch = new BindingErrorWatch();
            fixture.ViewModel.Start(null);
            fixture.ViewModel.State.Apply(ViewPlans.P().Plan);
            var window = fixture.Show();
            AssertFont(window, "Noto Sans JP");

            foreach (var (code, font) in new[]
                     {
                         ("ko", "Malgun Gothic"), ("zh-Hans", "Microsoft YaHei UI"),
                         ("zh-Hant", "Microsoft JhengHei UI"), ("de", "Segoe UI"), ("ja", "Noto Sans JP"),
                     })
            {
                fixture.ViewModel.SelectedLanguage =
                    fixture.ViewModel.Languages.Single(option => option.Language.Code == code);
                fixture.Flush();

                AssertFont(window, font);
            }

            Assert.Empty(watch.Messages);
        });
    }

    // 起動のときから，設定の言語のフォントで出る（あとから作る画面も）．
    [Fact]
    public void Start_UsesTheFontOfTheSavedLanguage()
    {
        Run(fixture =>
        {
            fixture.Settings.Save(new AppSettings("ko", null, [], null));
            fixture.ViewModel.Start(null);
            var window = fixture.Show();

            AssertFont(window, "Malgun Gothic");
        });
    }

    // 窓の文字，上の帯のメニュー，線のラベルのフォントが，どれも font で始まる．
    private static void AssertFont(MainWindow window, string font)
    {
        var families = VisualTree.Descendants<TextBlock>(window).Where(text => text.IsVisible)
            .Select(text => text.FontFamily)
            .Concat(VisualTree.Descendants<Menu>(window).Select(menu => menu.FontFamily))
            .Concat(VisualTree.Descendants<LabeledConnection>(window).Select(wire => wire.FontFamily))
            .Select(family => family.Source)
            .Distinct()
            .ToArray();

        Assert.NotEmpty(VisualTree.Descendants<Menu>(window));
        var source = Assert.Single(families);
        Assert.StartsWith(font, source, StringComparison.Ordinal);
    }

    // 英語に切り替えると，全部の文字が英語になる．
    [Fact]
    public void English_SwitchesAllTexts()
    {
        Run(fixture =>
        {
            using var watch = new BindingErrorWatch();
            fixture.ViewModel.Start(null);
            fixture.ViewModel.State.Apply(ViewPlans.P().Plan);
            var window = fixture.Show();

            fixture.ViewModel.SelectedLanguage = fixture.ViewModel.Languages.Single(option => option.Language == UiLanguage.English);
            fixture.Flush();

            var texts = VisibleTexts(window);
            Assert.Contains("Balance", texts);
            Assert.Contains("Unlocked only", texts);
            Assert.Contains("Sample smelter", texts);
            Assert.Contains(texts, text => text.Contains("File", StringComparison.Ordinal));
            Assert.DoesNotContain("収支", texts);
            Assert.Empty(watch.Messages);
            WindowShot.Save((FrameworkElement)window.Content, "main-plan-p-en");
        });
    }

    // ----- キー・メニュー・知らせ -----

    // 窓のキーの割り当て．
    [Fact]
    public void KeyBindings_AreRegistered()
    {
        Run(fixture =>
        {
            var viewModel = fixture.ViewModel;
            var bindings = fixture.Window.InputBindings.OfType<KeyBinding>()
                .ToDictionary(binding => (binding.Key, binding.Modifiers), binding => binding.Command);

            var control = ModifierKeys.Control;
            var shift = ModifierKeys.Control | ModifierKeys.Shift;
            Assert.Same(viewModel.UndoCommand, bindings[(Key.Z, control)]);
            Assert.Same(viewModel.RedoCommand, bindings[(Key.Y, control)]);
            Assert.Same(viewModel.RedoCommand, bindings[(Key.Z, shift)]);
            Assert.Same(viewModel.SaveCommand, bindings[(Key.S, control)]);
            Assert.Same(viewModel.SaveAsCommand, bindings[(Key.S, shift)]);
            Assert.Same(viewModel.OpenCommand, bindings[(Key.O, control)]);
            Assert.Same(viewModel.NewCommand, bindings[(Key.N, control)]);
            Assert.Same(viewModel.PlanTabs.NextCommand, bindings[(Key.Tab, control)]);
            Assert.Same(viewModel.PlanTabs.PreviousCommand, bindings[(Key.Tab, shift)]);
        });
    }

    // 「ファイル」の項目は，裏側の命令につながり，キーの表示がある．
    [Fact]
    public void FileMenu_ItemsRunTheCommands()
    {
        Run(fixture =>
        {
            fixture.ViewModel.Start(null);
            var window = fixture.Show();
            var viewModel = fixture.ViewModel;

            var items = window.FileMenu.Items.OfType<MenuItem>().ToList();

            Assert.Equal(5, items.Count);
            Assert.Equal([viewModel.NewCommand, viewModel.OpenCommand, viewModel.SaveCommand, viewModel.SaveAsCommand],
                items.Take(4).Select(item => item.Command));
            Assert.Equal(["Ctrl+N", "Ctrl+O", "Ctrl+S", "Ctrl+Shift+S"], items.Take(4).Select(item => item.InputGestureText));
            Assert.False(items[4].IsEnabled);
        });
    }

    // 最近開いたファイルの項目を押すと，そのファイルを開く．
    [Fact]
    public void RecentFile_Click_OpensIt()
    {
        Run(fixture =>
        {
            fixture.ViewModel.Start(null);
            var window = fixture.Show();
            AddBox(fixture.ViewModel);
            var path = fixture.Temp.File("a.fplan");
            fixture.Dialogs.NextSaveFile = path;
            fixture.ViewModel.SaveCommand.Execute(null);
            fixture.ViewModel.NewCommand.Execute(null);
            Assert.Null(fixture.ViewModel.FilePath);
            fixture.Flush();
            Assert.True(window.RecentMenu.IsEnabled);

            var recent = fixture.ViewModel.RecentFiles.Single();
            var item = new MenuItem { DataContext = recent, Style = window.RecentMenu.ItemContainerStyle };
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

            Assert.Equal(path, fixture.ViewModel.FilePath);
            Assert.Equal("a.fplan", item.Header);
            Assert.Equal(path, item.ToolTip);
        });
    }

    // 保存したら，下の欄に知らせる．
    [Fact]
    public void Notice_IsShown()
    {
        Run(fixture =>
        {
            fixture.ViewModel.Start(null);
            var window = fixture.Show();

            fixture.Dialogs.NextSaveFile = fixture.Temp.File("a.fplan");
            fixture.ViewModel.SaveCommand.Execute(null);
            fixture.Flush();

            Assert.Contains("保存しました: a.fplan", VisibleTexts(window));
        });
    }

    // 窓の大きさを変えると，見えている範囲の大きさも裏側へ写る．
    [Fact]
    public void Resize_UpdatesTheViewportSize()
    {
        Run(fixture =>
        {
            fixture.ViewModel.Start(null);
            // 窓の幅は，下は MinWidth（900），上は画面の幅（＋枠）までに抑えられる．CI の画面（1024 × 768）でも動かせる範囲で確かめる
            var window = fixture.Show(900, 700);
            var before = fixture.ViewModel.Editor.ViewportSize;

            window.Width = 1020;
            fixture.Flush();

            Assert.Equal(before.Width + 120, fixture.ViewModel.Editor.ViewportSize.Width, 1.0);
            Assert.Equal(before.Height, fixture.ViewModel.Editor.ViewportSize.Height, 1.0);
        });
    }

    // ----- 窓の位置 -----

    // 覚えた位置と大きさを当てる．
    [Fact]
    public void ApplyPlacement_UsesSavedBounds()
    {
        Run(fixture =>
        {
            var window = fixture.Window;

            window.ApplyPlacement(new WindowPlacement(100, 80, 1200, 800, false), new Rect(0, 0, 1920, 1080));

            Assert.Equal((100d, 80d, 1200d, 800d), (window.Left, window.Top, window.Width, window.Height));
            Assert.Equal(WindowStartupLocation.Manual, window.WindowStartupLocation);
        });
    }

    // 最大化していたら，最大化する．
    [Fact]
    public void ApplyPlacement_Maximized()
    {
        Run(fixture =>
        {
            var window = fixture.Window;

            window.ApplyPlacement(new WindowPlacement(100, 80, 1200, 800, true), new Rect(0, 0, 1920, 1080));

            Assert.Equal(WindowState.Maximized, window.WindowState);
        });
    }

    // 画面の外の位置と，覚えていないときは，既定のまま．
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ApplyPlacement_OffScreenOrNull_KeepsDefault(bool offScreen)
    {
        Run(fixture =>
        {
            var window = fixture.Window;

            window.ApplyPlacement(offScreen ? new WindowPlacement(5000, 5000, 800, 600, false) : null,
                new Rect(0, 0, 1920, 1080));

            Assert.Equal(WindowStartupLocation.CenterScreen, window.WindowStartupLocation);
            Assert.Equal((1400d, 860d), (window.Width, window.Height));
        });
    }

    // いまの位置と大きさを読む．
    [Fact]
    public void CurrentPlacement_ReadsTheWindow()
    {
        Run(fixture =>
        {
            var placement = fixture.Show(1000, 600).CurrentPlacement();

            Assert.Equal(1000, placement.Width);
            Assert.Equal(600, placement.Height);
            Assert.Equal(-32000, placement.Left);
            Assert.False(placement.IsMaximized);
        });
    }

    // 利用者が窓の端を引いて動かしても，いまの位置と大きさを読む．
    [Fact]
    public void CurrentPlacement_FollowsAWindowMovedOutsideTheApp()
    {
        Run(fixture =>
        {
            var window = fixture.Show(1000, 700);
            var scale = VisualTreeHelper.GetDpi(window).DpiScaleX;
            var handle = new WindowInteropHelper(window).Handle;

            // Windows の側から動かして大きさを変える（画面の外のまま．前にも出さない）．
            // 大きさは，CI の画面（1024 × 768）でも抑えられないものにする
            Assert.True(SetWindowPos(handle, IntPtr.Zero, (int)(-31000 * scale), (int)(-31000 * scale),
                (int)(900 * scale), (int)(650 * scale), 0x0004 | 0x0010));
            fixture.Flush();

            var placement = window.CurrentPlacement();
            Assert.Equal(-31000, placement.Left, 1.0);
            Assert.Equal(-31000, placement.Top, 1.0);
            Assert.Equal(900, placement.Width, 1.0);
            Assert.Equal(650, placement.Height, 1.0);
        });
    }

    // ----- 閉じる -----

    // 未保存で「取り消し」なら，閉じない．
    [Fact]
    public void Closing_Dirty_Cancel_KeepsTheWindowOpen()
    {
        Run(fixture =>
        {
            fixture.ViewModel.Start(null);
            var window = fixture.Show();
            AddBox(fixture.ViewModel);
            fixture.Dialogs.NextSaveChoice = SaveChoice.Cancel;

            window.Close();

            Assert.True(window.IsVisible);
            Assert.Single(fixture.Dialogs.ConfirmSaveCalls);
        });
    }

    // 変更が無ければ，そのまま閉じて，位置を覚える．
    [Fact]
    public void Closing_Clean_SavesPlacement()
    {
        Run(fixture =>
        {
            fixture.ViewModel.Start(null);
            var window = fixture.Show();

            window.Close();

            Assert.False(window.IsVisible);
            Assert.Empty(fixture.Dialogs.ConfirmSaveCalls);
            Assert.NotNull(new SettingsStore(fixture.Paths, fixture.Log).Load().Window);
        });
    }

    // 台数を打っただけで閉じようとしても，確定してから未保存を聞く（打った値を黙って捨てない）．
    [Fact]
    public void Closing_WithTypedCount_CommitsAndAsks()
    {
        Run(fixture =>
        {
            fixture.ViewModel.Start(null);
            var window = fixture.Show();
            TypeCount(fixture, "5");
            fixture.Dialogs.NextSaveChoice = SaveChoice.Cancel;

            window.Close();

            Assert.True(window.IsVisible);
            Assert.Single(fixture.Dialogs.ConfirmSaveCalls);
            Assert.Equal(5, Count(fixture));
        });
    }

    // 別のアプリへ移ってから（窓にキーボードのフォーカスが無い）閉じても，打ちかけの台数を確定する．
    [Fact]
    public void Closing_AfterSwitchingAway_CommitsTheTypedCount()
    {
        Run(fixture =>
        {
            fixture.ViewModel.Start(null);
            var window = fixture.Show();
            TypeCount(fixture, "5");
            Keyboard.ClearFocus();
            Assert.Null(Keyboard.FocusedElement);
            fixture.Dialogs.NextSaveChoice = SaveChoice.Cancel;

            window.Close();

            Assert.True(window.IsVisible);
            Assert.Equal(5, Count(fixture));
        });
    }

    // 「ファイル」のメニューへ移っても（別のフォーカスの範囲），打ちかけの台数を確定する．
    [Fact]
    public void FileMenuFocus_CommitsTheTypedCount()
    {
        Run(fixture =>
        {
            fixture.ViewModel.Start(null);
            var window = fixture.Show();
            TypeCount(fixture, "5");

            Assert.True(window.FileMenu.Focus());
            fixture.Flush();

            Assert.Equal(5, Count(fixture));
        });
    }

    // Windows の終了の前に聞かれる「未保存か」．変更が無ければ偽，箱を足したら真．
    [Fact]
    public void HasUnsavedChanges_FollowsThePlan()
    {
        Run(fixture =>
        {
            fixture.ViewModel.Start(null);
            var window = fixture.Show();
            Assert.False(window.HasUnsavedChanges());

            AddBox(fixture.ViewModel);

            Assert.True(window.HasUnsavedChanges());
            Assert.Empty(fixture.Dialogs.ConfirmSaveCalls);
        });
    }

    // 打ちかけの台数だけでも，確定して「未保存」と答える（打った値を黙って失わない）．
    [Fact]
    public void HasUnsavedChanges_CommitsTheTypedCount()
    {
        Run(fixture =>
        {
            fixture.ViewModel.Start(null);
            var window = fixture.Show();
            TypeCount(fixture, "5");

            Assert.True(window.HasUnsavedChanges());

            Assert.Equal(5, Count(fixture));
        });
    }

    // Ctrl+S・Ctrl+O・Ctrl+N の前に，打ちかけの台数を確定する（古い台数で保存しない）．
    [Theory]
    [InlineData(Key.S)]
    [InlineData(Key.O)]
    [InlineData(Key.N)]
    public void FileShortcut_CommitsTheTypedCountFirst(Key key)
    {
        Run(fixture =>
        {
            fixture.ViewModel.Start(null);
            fixture.Show();
            var box = TypeCount(fixture, "5");

            // Ctrl を押したままのキーボードの代わり（実際の入力には触らない）
            var args = new KeyEventArgs(new HeldKeys(Key.LeftCtrl), PresentationSource.FromVisual(box)!, 0, key)
            {
                RoutedEvent = Keyboard.PreviewKeyDownEvent,
            };
            box.RaiseEvent(args);

            Assert.Equal(5, Count(fixture));
            Assert.False(args.Handled);
        });
    }

    // ----- 欄の外を押す -----

    // 編集面の外の，フォーカスを取らない所（収支の文字，下の知らせ，上の帯）を押しても，打ちかけの台数を確定する．
    // 編集面の空いた所（これまでどおり，編集面が受け持つ）も確かめる．
    [Theory]
    [InlineData("balance")]
    [InlineData("notice")]
    [InlineData("bar")]
    [InlineData("canvas")]
    public void PressElsewhere_CommitsTheTypedCount(string place)
    {
        Run(fixture =>
        {
            fixture.ViewModel.Start(null);
            var window = fixture.Show();
            var box = TypeCount(fixture, "5");

            Press(Place(window, place));
            fixture.Flush();

            Assert.Equal(5, Count(fixture));
            Assert.NotSame(box, Keyboard.FocusedElement);
        });
    }

    // 欄の中と，メニューのポップアップの中を押しても，確定しない．
    [Theory]
    [InlineData("box")]
    [InlineData("popup")]
    public void PressInTheBoxOrAMenuPopup_KeepsTyping(string place)
    {
        Run(fixture =>
        {
            fixture.ViewModel.Start(null);
            var window = fixture.Show();
            var box = TypeCount(fixture, "5");

            // 開いていないメニューの項目は，窓の見た目の木の外にある（ポップアップの中と同じ）
            Press(place == "box" ? VisualTree.Descendants<ScrollViewer>(box).First() : window.RecentMenu);
            fixture.Flush();

            Assert.Equal(1, Count(fixture));
            Assert.Same(box, Keyboard.FocusedElement);
        });
    }

    // 左の検索の欄に打っている途中で収支を押しても，検索の欄はそのまま（確定の命令の無い欄には何もしない）．
    [Fact]
    public void PressElsewhere_LeavesTheSearchBoxAlone()
    {
        Run(fixture =>
        {
            fixture.ViewModel.Start(null);
            var window = fixture.Show();
            var search = VisualTree.Descendants<RecipeListView>(window).Single().SearchBox;
            Assert.True(search.Focus());
            search.Text = "鋳";

            Press(Place(window, "balance"));
            fixture.Flush();

            Assert.Same(search, Keyboard.FocusedElement);
            Assert.Equal("鋳", search.Text);
        });
    }

    // ----- タブ -----

    // 台数を打ちかけたまま次のタブへ行くと，前のタブに確定する．新しいタブの計画は変わらず，欄は新しいタブの値になる．
    [Fact]
    public void Tabs_SwitchWithTypedCount_CommitsToThePreviousTab()
    {
        Run(fixture =>
        {
            using var watch = new BindingErrorWatch();
            fixture.ViewModel.Start(null);
            var window = fixture.Show();
            TwoTabsWithSmelter(fixture);
            var box = CountBox(fixture);
            Assert.True(box.Focus());
            box.Text = "5";
            var next = fixture.ViewModel.State.Book.Tabs[1].Plan;
            var changes = 0;
            fixture.ViewModel.State.History.Changed += (_, _) => changes++;

            fixture.ViewModel.PlanTabs.NextCommand.Execute(null);
            fixture.Flush();

            Assert.Equal((5, 1), (CountOf(fixture, 0), CountOf(fixture, 1)));
            Assert.Same(next, fixture.ViewModel.State.Plan);
            Assert.Equal("1", CountBox(fixture).Text);

            // 前の欄の打ちかけは，あとから新しいタブに書かれない（計画が変わるのは 1 回だけ）
            Press(Place(window, "balance"));
            fixture.Flush();
            Assert.Same(next, fixture.ViewModel.State.Plan);
            Assert.Equal(1, changes);
            Assert.Empty(watch.Messages);
        });
    }

    // Ctrl+Tab は右隣，Ctrl+Shift+Tab は左隣．台数の欄にいても効き，切り替えたあとも続けて効く．
    [Fact]
    public void Tabs_CtrlTab_FromTheCountBox()
    {
        Run(fixture =>
        {
            fixture.ViewModel.Start(null);
            var window = fixture.Show();
            TwoTabsWithSmelter(fixture);
            fixture.ViewModel.PlanTabs.AddCommand.Execute(null);
            fixture.ViewModel.State.SelectTab(fixture.ViewModel.State.Book.Tabs[0].Id);
            fixture.Flush();
            var box = CountBox(fixture);
            Assert.True(box.Focus());
            box.Text = "5";

            PressKey(window, Key.Tab, Key.LeftCtrl);
            fixture.Flush();
            Assert.Equal(1, ActiveIndex(fixture));
            Assert.Equal((5, 1), (CountOf(fixture, 0), CountOf(fixture, 1)));

            PressKey(window, Key.Tab, Key.LeftCtrl);
            fixture.Flush();
            Assert.Equal(2, ActiveIndex(fixture));

            PressKey(window, Key.Tab, Key.LeftCtrl, Key.LeftShift);
            fixture.Flush();
            Assert.Equal(1, ActiveIndex(fixture));
            Assert.Equal((5, 1), (CountOf(fixture, 0), CountOf(fixture, 1)));
        });
    }

    // 編集面（Nodify）にいても，Ctrl+Tab が効く．
    [Fact]
    public void Tabs_CtrlTab_FromTheCanvas()
    {
        Run(fixture =>
        {
            fixture.ViewModel.Start(null);
            var window = fixture.Show();
            TwoTabsWithSmelter(fixture);
            Assert.True(fixture.Editor.Editor.Focus());

            PressKey(window, Key.Tab, Key.LeftCtrl);
            fixture.Flush();
            Assert.Equal(1, ActiveIndex(fixture));

            PressKey(window, Key.Tab, Key.LeftCtrl, Key.LeftShift);
            fixture.Flush();
            Assert.Equal(0, ActiveIndex(fixture));

            // 箱にフォーカスがあるとき．切り替えて箱が消えたあとも，続けて効く
            Assert.True(VisualTree.Descendants<ItemContainer>(fixture.Editor).Single().Focus());
            PressKey(window, Key.Tab, Key.LeftCtrl);
            fixture.Flush();
            Assert.Equal(1, ActiveIndex(fixture));
            PressKey(window, Key.Tab, Key.LeftCtrl);
            fixture.Flush();
            Assert.Equal(0, ActiveIndex(fixture));
        });
    }

    // 元に戻すでタブが替わるときは，打ちかけを捨てる（どちらのタブにも書かない）．
    [Fact]
    public void Tabs_UndoThatSwitches_DropsTheTypedCount()
    {
        Run(fixture =>
        {
            fixture.ViewModel.Start(null);
            var window = fixture.Show();
            TwoTabsWithSmelter(fixture);
            var state = fixture.ViewModel.State;
            state.SelectTab(state.Book.Tabs[1].Id);
            var machine = state.Plan.Nodes.OfType<MachineNode>().Single();
            state.Apply(PlanEdits.SetCount(state.Plan, machine.Id, 3));
            state.SelectTab(state.Book.Tabs[0].Id);
            fixture.Flush();
            var box = CountBox(fixture);
            Assert.True(box.Focus());
            box.Text = "7";

            fixture.ViewModel.UndoCommand.Execute(null);
            fixture.Flush();
            Assert.Equal(1, ActiveIndex(fixture));
            Press(Place(window, "balance"));
            fixture.Flush();

            Assert.Equal((1, 1), (CountOf(fixture, 0), CountOf(fixture, 1)));
            Assert.Equal("1", CountBox(fixture).Text);
        });
    }

    // タブを切り替えると，右の収支と，ラインのページの目標が，そのタブのものになる．
    [Fact]
    public void Tabs_Switch_UpdatesBalanceAndChain()
    {
        Run(fixture =>
        {
            using var watch = new BindingErrorWatch();
            fixture.ViewModel.Start(null);
            var window = fixture.Show();
            var state = fixture.ViewModel.State;
            AddSmelter(fixture.ViewModel);
            state.Apply(PlanEdits.SetChain(state.Plan, ChainTests.Input([("Sample_Plate", 12)])));
            fixture.ViewModel.PlanTabs.AddCommand.Execute(null);
            AddBox(fixture.ViewModel);
            state.Apply(PlanEdits.SetChain(state.Plan, ChainTests.Input([("Sample_Part", 3)])));
            window.ChainTab.IsChecked = true;
            fixture.Flush();
            var balance = VisualTree.Descendants<BalanceView>(window).Single();
            var chain = VisualTree.Descendants<ChainView>(window).Single();
            string[] Targets() =>
            [
                .. VisibleTexts(chain.TargetList),
                .. VisualTree.Descendants<TextBox>(chain.TargetList).Select(amount => amount.Text),
            ];
            // 本物の入力と同じ道でキーを押すので，どこかにフォーカスを置く
            Assert.True(window.ChainTab.Focus());
            var secondBalance = VisibleTexts(balance);
            Assert.Contains("見本の部品", Targets());
            Assert.Contains("3", Targets());

            PressKey(window, Key.Tab, Key.LeftCtrl);
            fixture.Flush();

            Assert.NotEqual(secondBalance, VisibleTexts(balance));
            Assert.Contains("見本の板", Targets());
            Assert.Contains("12", Targets());
            Assert.DoesNotContain("見本の部品", Targets());

            PressKey(window, Key.Tab, Key.LeftCtrl);
            fixture.Flush();

            Assert.Equal(secondBalance, VisibleTexts(balance));
            Assert.Contains("見本の部品", Targets());
            Assert.DoesNotContain("見本の板", Targets());
            Assert.Empty(watch.Messages);
        });
    }

    // 帯は，上の帯のすぐ下で，窓の幅いっぱい．タブの並びは裏側につながる．
    [Fact]
    public void Tabs_StripSitsBelowTheBar()
    {
        Run(fixture =>
        {
            using var watch = new BindingErrorWatch();
            fixture.ViewModel.Start(null);
            var window = fixture.Show(1000, 720);
            var content = (FrameworkElement)window.Content;
            var strip = window.TabStrip;

            Assert.Same(fixture.ViewModel.PlanTabs, strip.DataContext);
            Assert.Equal(content.ActualWidth, strip.ActualWidth, 1.0);
            var top = strip.TransformToAncestor(content).Transform(new Point()).Y;
            var editorTop = fixture.Editor.TransformToAncestor(content).Transform(new Point()).Y;
            Assert.True(top > 0 && top + strip.ActualHeight <= editorTop);
            // 低い帯（編集面の広さを減らさない）．ページの切り替えの高さとは比べない: そちらはフォントで決まり，
            // フォントの無い機械（CI）では低くなる．
            Assert.InRange(strip.ActualHeight, 1, 30);
            Assert.Empty(watch.Messages);

            TwoTabsWithSmelter(fixture);
            WindowShot.Save(content, "main-tabs");
        });
    }

    // タブを押して切り替えても，打ちかけの台数は前のタブに 1 回だけ確定する．
    // 押す前の知らせ（窓が確定する）がある場合と，キーボードで押す（フォーカスが移るだけ）場合の両方．
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Tabs_ClickWithTypedCount_CommitsOnce(bool withMousePress)
    {
        Run(fixture =>
        {
            fixture.ViewModel.Start(null);
            var window = fixture.Show();
            TwoTabsWithSmelter(fixture);
            var box = CountBox(fixture);
            Assert.True(box.Focus());
            box.Text = "5";
            var next = fixture.ViewModel.State.Book.Tabs[1].Plan;
            var changes = 0;
            fixture.ViewModel.State.History.Changed += (_, _) => changes++;
            var tab = StripTabs(window)[1];

            if (withMousePress)
            {
                Press(tab);
            }

            Assert.True(tab.Focus());
            Click(tab);
            fixture.Flush();

            Assert.Equal(1, ActiveIndex(fixture));
            Assert.Equal((5, 1), (CountOf(fixture, 0), CountOf(fixture, 1)));
            Assert.Same(next, fixture.ViewModel.State.Plan);
            Assert.Equal(1, changes);
            Assert.Equal("1", CountBox(fixture).Text);
        });
    }

    // タブの名前を打っている途中で Ctrl+Tab を押すと，名前を確定してから切り替わる．
    [Fact]
    public void Tabs_CtrlTabWhileRenaming_CommitsTheNameFirst()
    {
        Run(fixture =>
        {
            fixture.ViewModel.Start(null);
            var window = fixture.Show();
            TwoTabsWithSmelter(fixture);
            fixture.ViewModel.PlanTabs.Tabs[0].BeginRenameCommand.Execute(null);
            fixture.Flush();
            var box = VisualTree.Descendants<TextBox>(window.TabStrip).First();
            Assert.Same(box, Keyboard.FocusedElement);
            box.Text = "鉄";

            PressKey(window, Key.Tab, Key.LeftCtrl);
            fixture.Flush();

            Assert.Equal("鉄", fixture.ViewModel.State.Book.Tabs[0].Name);
            Assert.Equal("計画 2", fixture.ViewModel.State.Book.Tabs[1].Name);
            Assert.Equal(1, ActiveIndex(fixture));
            Assert.False(box.IsVisible);

            PressKey(window, Key.Tab, Key.LeftCtrl);
            fixture.Flush();
            Assert.Equal(0, ActiveIndex(fixture));
        });
    }

    // × で消したあとも，Ctrl+Tab が効く（消えたボタンにフォーカスが残らない）．
    [Fact]
    public void Tabs_CtrlTab_AfterClosingWithTheButton()
    {
        Run(fixture =>
        {
            fixture.ViewModel.Start(null);
            var window = fixture.Show();
            TwoTabsWithSmelter(fixture);
            fixture.ViewModel.PlanTabs.AddCommand.Execute(null);
            fixture.Flush();
            var close = VisualTree.Descendants<Button>(StripTabs(window)[2]).Single();
            Assert.True(close.Focus());

            Click(close);
            fixture.Flush();
            Assert.Equal(2, fixture.ViewModel.State.Book.Tabs.Count);
            Assert.Equal(1, ActiveIndex(fixture));

            PressKey(window, Key.Tab, Key.LeftCtrl);
            fixture.Flush();
            Assert.Equal(0, ActiveIndex(fixture));
        });
    }

    // ----- 補助 -----

    private static List<RadioButton> StripTabs(MainWindow window) =>
        [.. VisualTree.Descendants<RadioButton>(window.TabStrip)];

    private static void Click(ButtonBase button) =>
        typeof(ButtonBase).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(button, null);

    // 窓のキーを，本物の入力と同じ道（InputManager）で押す．押している修飾キーは，このスレッドの表だけを書き換える
    private static void PressKey(MainWindow window, Key key, params Key[] held)
    {
        ThreadKeys.Hold(held);
        try
        {
            InputManager.Current.ProcessInput(
                new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window)!, 0, key)
                {
                    RoutedEvent = Keyboard.PreviewKeyDownEvent,
                });
        }
        finally
        {
            ThreadKeys.ReleaseAll();
        }
    }

    private static void AddSmelter(MainViewModel viewModel) =>
        viewModel.State.Apply(Plans.Machine(viewModel.State.Plan, "SampleSmelter", "SampleSmeltOre", x: 100, y: 100).Plan);

    // タブ 2 つ．どちらも炉 1 台（箱の ID は同じになる）で，左のタブを選ぶ
    private static void TwoTabsWithSmelter(Fixture fixture)
    {
        var viewModel = fixture.ViewModel;
        AddSmelter(viewModel);
        viewModel.PlanTabs.AddCommand.Execute(null);
        AddSmelter(viewModel);
        viewModel.PlanTabs.PreviousCommand.Execute(null);
        fixture.Flush();
        var tabs = viewModel.State.Book.Tabs;
        Assert.Equal(tabs[0].Plan.Nodes.Single().Id, tabs[1].Plan.Nodes.Single().Id);
    }

    private static TextBox CountBox(Fixture fixture) => VisualTree.Descendants<TextBox>(fixture.Editor).Single();

    private static int CountOf(Fixture fixture, int tab) =>
        fixture.ViewModel.State.Book.Tabs[tab].Plan.Nodes.OfType<MachineNode>().Single().Count;

    private static int ActiveIndex(Fixture fixture) =>
        fixture.ViewModel.State.Book.IndexOf(fixture.ViewModel.State.ActiveTabId);

    // 「設定」→「テーマ」で選ぶと，窓と中の画面の色がその場で替わる（画面は作り直さない）．選んだテーマは，設定に覚える．
    [Theory]
    [InlineData("white")]
    [InlineData("menhera-pink")]
    [InlineData("jirai")]
    public void ThemeMenu_SwitchesTheColors(string id)
    {
        Run(fixture =>
        {
            using var watch = new BindingErrorWatch();
            fixture.ViewModel.Start(null);
            fixture.ViewModel.State.Apply(PlanEdits.SetChain(ViewPlans.P().Plan, ChainViewTests.Deep()));
            var window = fixture.Show();
            var editor = fixture.Editor;
            var before = ((SolidColorBrush)window.Background).Color;
            Assert.Equal(ColorOf(AppTheme.Default, "BgBrush"), before);
            Assert.Equal(["ダーク", "ホワイト", "メンヘラピンク", "地雷系"], fixture.ViewModel.Themes.Select(option => option.Label));
            Assert.Same(fixture.ViewModel.Themes, window.ThemeMenu.ItemsSource);

            var option = fixture.ViewModel.Themes.Single(theme => theme.Theme.Id == id);
            var item = new MenuItem { DataContext = option, Style = window.ThemeMenu.ItemContainerStyle };
            Assert.Equal(option.Label, item.Header);
            Assert.False(item.IsChecked);
            item.Command.Execute(null);
            fixture.Flush();

            Assert.True(item.IsChecked);
            Assert.NotEqual(before, ColorOf(option.Theme, "BgBrush"));
            Assert.Equal(ColorOf(option.Theme, "BgBrush"), ((SolidColorBrush)window.Background).Color);
            Assert.Equal(ColorOf(option.Theme, "TextBrush"), ((SolidColorBrush)window.Foreground).Color);
            // 中の画面も替わる（左の一覧の地は，窓の枠の Border が塗っている）
            var panel = VisualTree.Descendants<Border>(window).First(border => border.Child is RecipeListView);
            Assert.Equal(ColorOf(option.Theme, "PanelBrush"), ((SolidColorBrush)panel.Background).Color);
            Assert.Same(editor, fixture.Editor);
            Assert.Equal(id, fixture.Settings.Load().Theme);
            Assert.Empty(watch.Messages);

            // 人が目で見るための絵（計画・ライン・集落）
            WindowShot.Save((FrameworkElement)window.Content, $"main-plan-p-{id}");
            window.ChainTab.IsChecked = true;
            fixture.Flush();
            WindowShot.Save((FrameworkElement)window.Content, $"main-chain-{id}");
            window.SettlementTab.IsChecked = true;
            fixture.Flush();
            WindowShot.Save((FrameworkElement)window.Content, $"main-settlement-{id}");
            Assert.Empty(watch.Messages);
        });

        static Color ColorOf(ThemeInfo theme, string key) => ((SolidColorBrush)AppTheme.Load(theme)[key]).Color;
    }

    // 押す所: 収支の見出し，下の知らせ，上の帯の「単位」，編集面の地
    private static UIElement Place(MainWindow window, string place)
    {
        TextBlock Text(DependencyObject root, Func<string, bool> match) =>
            VisualTree.Descendants<TextBlock>(root).First(text => text.IsVisible && match(text.Text));

        return place switch
        {
            "balance" => Text(VisualTree.Descendants<BalanceView>(window).Single(), text => text == "収支"),
            "notice" => Text(window, text => text.StartsWith("保存しました", StringComparison.Ordinal)),
            "bar" => Text(window, text => text == "単位"),
            _ => VisualTree.Descendants<EditorView>(window).Single().Editor,
        };
    }

    private static void Press(UIElement target)
    {
        ThreadKeys.ReleaseAll();
        target.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
        {
            RoutedEvent = UIElement.PreviewMouseDownEvent,
        });
    }

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr handle, IntPtr after, int x, int y, int width, int height, uint flags);

    private sealed class HeldKeys(params Key[] held) : KeyboardDevice(InputManager.Current)
    {
        protected override KeyStates GetKeyStatesFromSystem(Key key) =>
            held.Contains(key) ? KeyStates.Down : KeyStates.None;
    }

    private static void AddBox(MainViewModel viewModel) =>
        viewModel.State.Apply(Plans.Machine(viewModel.State.Plan, "SampleCaster", "SampleCastPlate", x: 100, y: 100).Plan);

    // 保存してある炉 1 台の計画で，台数の欄にフォーカスを入れて打つ
    private static TextBox TypeCount(Fixture fixture, string text)
    {
        var viewModel = fixture.ViewModel;
        viewModel.State.Apply(Plans.Machine(viewModel.State.Plan, "SampleSmelter", "SampleSmeltOre", x: 100, y: 100).Plan);
        fixture.Dialogs.NextSaveFile = fixture.Temp.File("count.fplan");
        viewModel.SaveCommand.Execute(null);
        Assert.False(viewModel.State.History.IsDirty);
        fixture.Flush();

        var box = VisualTree.Descendants<TextBox>(fixture.Editor).Single();
        Assert.True(box.Focus());
        box.Text = text;
        return box;
    }

    // 名前で上下のボタンを 1 つ引く
    private static RepeatButton Spin(DependencyObject root, string name) =>
        VisualTree.Descendants<RepeatButton>(root).Single(button => button.Name == name);

    // マウスの左ボタンで押して離したときと同じ道筋（窓と編集面が先に受ける PreviewMouseDown を含む）
    private static void PressByMouse(UIElement target)
    {
        ThreadKeys.ReleaseAll();
        foreach (var routed in new[] { Mouse.PreviewMouseDownEvent, Mouse.MouseDownEvent, Mouse.MouseUpEvent })
        {
            target.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = routed });
        }
    }

    // 上下のボタンのある欄と，その「上」のボタン．count は 1 台の箱の台数，population は 1240 人の集落の人口
    private static (TextBox Box, RepeatButton Up) SpinTarget(Fixture fixture, string kind)
    {
        fixture.ViewModel.Start(null);
        var window = fixture.Show();
        var state = fixture.ViewModel.State;
        if (kind == "count")
        {
            state.Apply(Plans.Machine(state.Plan, "SampleSmelter", "SampleSmeltOre", x: 100, y: 100).Plan);
            fixture.Flush();
            return (VisualTree.Descendants<TextBox>(fixture.Editor).Single(), Spin(fixture.Editor, "CountUp"));
        }

        state.Apply(PlanEdits.SetSettlement(state.Plan, SettlementInput.Empty with { Population = 1240 }));
        window.SettlementTab.IsChecked = true;
        fixture.Flush();
        var view = VisualTree.Descendants<SettlementView>(window).Single();
        return (view.PopulationBox, Spin(view, "PopulationUp"));
    }

    private static int Count(Fixture fixture) =>
        fixture.ViewModel.State.Plan.Nodes.OfType<MachineNode>().Single().Count;

    private static void AddBrokenDataset(Fixture fixture)
    {
        var folder = Path.Combine(fixture.Paths.DatasetsRoot, "0-bad");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, DatasetFields.FileName), "not json");
    }

    private static List<string> VisibleTexts(DependencyObject root) =>
        VisualTree.Descendants<TextBlock>(root).Where(text => text.IsVisible).Select(text => text.Text).ToList();
}
