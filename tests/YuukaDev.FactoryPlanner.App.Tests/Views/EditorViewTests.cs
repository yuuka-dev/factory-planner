using System.Reflection;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Nodify;
using YuukaDev.FactoryPlanner.App.Editor;
using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.App.State;
using YuukaDev.FactoryPlanner.App.Themes;
using YuukaDev.FactoryPlanner.App.Views;
using Path = System.IO.Path;

namespace YuukaDev.FactoryPlanner.App.Tests;

/// <summary>中央の編集面の画面のテスト．見本のデータと日本語で，画面の外の窓に出して確かめる．</summary>
public sealed class EditorViewTests
{
    private sealed record Screen(PlannerState State, EditorViewModel Editor, EditorView View, ViewHost Host,
        BindingErrorWatch Watch)
    {
        public void Flush() => Host.Flush();

        public NodeViewModel Node(string id) => Editor.Nodes.Single(node => node.Id == id);

        public ItemContainer Container(string id) =>
            VisualTree.Descendants<ItemContainer>(View).Single(container => ReferenceEquals(container.DataContext, Node(id)));

        public TextBox CountBox(string id) => VisualTree.Descendants<TextBox>(Container(id)).Single();

        public Connector Dot(PortViewModel port) =>
            VisualTree.Descendants<Connector>(View).Single(dot => ReferenceEquals(dot.DataContext, port));

        public LabeledConnection Wire(LinkViewModel link) =>
            VisualTree.Descendants<LabeledConnection>(View).Single(wire => ReferenceEquals(wire.DataContext, link));

        public Color ResourceColor(string key) => ((SolidColorBrush)View.FindResource(key)).Color;
    }

    private static void OnScreen(Plan plan, Action<Screen> body) => Sta.Run(() =>
    {
        Loc.Instance.Language = UiLanguage.Japanese;
        try
        {
            using var watch = new BindingErrorWatch();
            var state = new PlannerState(Loc.Instance);
            state.SetDataset(SampleData.Load());
            state.Apply(plan);
            var editor = new EditorViewModel(state);
            var view = new EditorView { DataContext = editor };
            using var host = new ViewHost(view);
            try
            {
                body(new Screen(state, editor, view, host, watch));
            }
            finally
            {
                // 開いたままだと，ほかのテストが言語を変えたときに，閉じ終えた画面が動こうとする
                editor.Candidates.Close();
            }
        }
        finally
        {
            Loc.Instance.Language = UiLanguage.Japanese;
        }
    });

    private static void OnScreen(Action<Screen> body) => OnScreen(ViewPlans.P().Plan, body);

    // ----- 出る中身と寸法 -----

    // 計画 P を出して，結び付けの失敗が無い．箱 4 つと線 3 本．
    [Fact]
    public void PlanP_Renders_WithoutBindingErrors()
    {
        OnScreen(screen =>
        {
            screen.Flush();

            Assert.Empty(screen.Watch.Messages);
            Assert.Equal(4, VisualTree.Descendants<ItemContainer>(screen.View).Count());
            Assert.Equal(3, VisualTree.Descendants<LabeledConnection>(screen.View).Count());
            var shot = WindowShot.Save(screen.View, "editor-plan-p");
            Assert.True(new FileInfo(shot).Length > 0);
        });
    }

    // 箱の大きさは，足す場所を決めるときの見積もりと合う．
    [Fact]
    public void NodeSize_MatchesTheEstimate()
    {
        var plan = ViewPlans.P();
        OnScreen(plan.Plan, screen =>
        {
            foreach (var node in screen.Editor.Nodes)
            {
                var container = screen.Container(node.Id);
                // 幅は，中身に合わせて NodeWidth から NodeMaxWidth まで
                Assert.InRange(container.ActualWidth, NodePlacement.NodeWidth - 2, NodePlacement.NodeMaxWidth + 2);
                Assert.InRange(container.ActualHeight, node.EstimatedSize.Height - 6, node.EstimatedSize.Height + 6);
            }
        });
    }

    // 量の桁が増えても，製品の名前を「…」にせず，箱の幅を広げる（上限まで）．広げても，右隣に置く箱には重ならない．
    [Fact]
    public void LongRows_WidenTheNode_InsteadOfTrimmingNames()
    {
        var plan = ViewPlans.P();
        OnScreen(plan.Plan, screen =>
        {
            var smelter = screen.Node(plan.Smelter);
            var narrow = screen.Container(plan.Smelter).ActualWidth;

            smelter.CountText = "123456";
            smelter.CommitCountCommand.Execute(null);
            screen.Flush();
            WindowShot.Save(screen.View, "editor-wide-node");

            smelter = screen.Node(plan.Smelter);
            var container = screen.Container(plan.Smelter);
            Assert.True(container.ActualWidth > narrow, $"{container.ActualWidth} > {narrow}");
            Assert.InRange(container.ActualWidth, NodePlacement.NodeWidth, NodePlacement.NodeMaxWidth + 2);
            // 広がった箱の左右に置く箱は，広がった幅でも間が空く（置き場所は，広がったときの幅で見積もる）
            var area = new Rect(smelter.Location, new Size(container.ActualWidth, container.ActualHeight));
            var anchor = new Rect(smelter.Location, smelter.EstimatedSize);
            var right = NodePlacement.RightOf(anchor, smelter.EstimatedSize, []);
            var left = NodePlacement.LeftOf(anchor, smelter.EstimatedSize, []);
            Assert.True(right.X - area.Right >= 2 * NodePlacement.Grid, $"右の間 {right.X - area.Right}");
            Assert.True(area.Left - (left.X + NodePlacement.NodeMaxWidth) >= 2 * NodePlacement.Grid, $"左の間 {area.Left - (left.X + NodePlacement.NodeMaxWidth)}");
            // 名前は，どの行でも欠けていない（幅が，その字を並べるのに要る幅ぶんある）
            foreach (var port in smelter.Inputs.Concat(smelter.Outputs))
            {
                var name = VisualTree.Descendants<TextBlock>(container)
                    .First(text => ReferenceEquals(text.DataContext, port) && text.Text == port.Name);
                Assert.True(name.ActualWidth >= VisualTree.FullWidth(name) - 0.5, $"{port.Name}: {name.ActualWidth} < {VisualTree.FullWidth(name)}");
            }
        });
    }

    // 箱の中の字は，テーマの字の色（Nodify の既定の白い字を継がない．明るいテーマで読めなくなる）．
    [Fact]
    public void NodeText_UsesTheThemeTextColor()
    {
        var plan = ViewPlans.P();
        OnScreen(plan.Plan, screen =>
        {
            var smelter = screen.Node(plan.Smelter);
            var texts = VisualTree.Descendants<TextBlock>(screen.Container(plan.Smelter)).ToList();
            var title = texts.First(text => text.Text == smelter.Title);
            var name = texts.First(text => text.Text == smelter.Outputs[0].Name);

            Assert.Equal(screen.ResourceColor("TextBrush"), ((SolidColorBrush)title.Foreground).Color);
            Assert.Equal(screen.ResourceColor("TextBrush"), ((SolidColorBrush)name.Foreground).Color);
        });
    }

    // つながっている丸のまん中（線の端）は，箱の左右の縁の上で，上の段より下にある．
    [Fact]
    public void Anchors_SitOnTheNodeEdges()
    {
        OnScreen(screen =>
        {
            var ports = screen.Editor.Nodes.SelectMany(node => node.Inputs.Concat(node.Outputs))
                .Where(port => port.IsConnected)
                .ToList();

            Assert.Equal(6, ports.Count);
            foreach (var port in ports)
            {
                var node = port.Node;
                var edge = port.IsInput ? node.Location.X : node.Location.X + 226;
                Assert.InRange(port.Anchor.X, edge - 4, edge + 4);
                Assert.InRange(port.Anchor.Y, node.Location.Y + 46,
                    node.Location.Y + screen.Container(node.Id).ActualHeight);
            }
        });
    }

    // 見えている範囲の大きさが，裏側へ写っている．
    [Fact]
    public void ViewportSize_IsMirrored()
    {
        OnScreen(screen =>
        {
            screen.Flush();

            Assert.True(screen.Editor.ViewportSize.Width > 0);
            Assert.True(screen.Editor.ViewportSize.Height > 0);
        });
    }

    // 表示の位置と倍率は，裏側と両方向に合う．
    [Fact]
    public void ViewportBinding_IsTwoWay()
    {
        OnScreen(screen =>
        {
            screen.Editor.SetView(new PlanView(100, 50, 0.5));
            screen.Flush();

            Assert.Equal(new Point(100, 50), screen.View.Editor.ViewportLocation);
            Assert.Equal(0.5, screen.View.Editor.ViewportZoom);

            screen.View.Editor.ViewportZoom = 1;

            Assert.Equal(1, screen.Editor.ViewportZoom);
        });
    }

    // 拡大縮小の範囲と，置く刻み．
    [Fact]
    public void ZoomLimits_AreSet()
    {
        OnScreen(screen =>
        {
            Assert.Equal(0.25, screen.View.Editor.MinViewportZoom);
            Assert.Equal(2, screen.View.Editor.MaxViewportZoom);
            Assert.Equal(20u, screen.View.Editor.GridCellSize);
        });
    }

    // 箱が無いときは案内の文を出し，箱を足したら消える．
    [Fact]
    public void EmptyPlan_ShowsHint_UntilANodeIsAdded()
    {
        const string hint = "左の一覧から選ぶと，ここに箱が足されます．";
        OnScreen(Plan.Empty, screen =>
        {
            Assert.Contains(hint, VisibleTexts(screen.View));

            screen.State.Apply(Plans.Machine(screen.State.Plan, "SampleSmelter", "SampleSmeltOre").Plan);
            screen.Flush();

            Assert.DoesNotContain(hint, VisibleTexts(screen.View));
        });
    }

    // データに無い箱は，その旨を出し，台数は打ち替えられない．
    [Fact]
    public void MissingNode_ShowsNotice_AndLocksCount()
    {
        var (plan, id) = Plans.Machine(Plan.Empty, "Nope", "NopeRecipe", count: 3, x: 100, y: 100);
        OnScreen(plan, screen =>
        {
            Assert.Contains("このデータに無い", VisibleTexts(screen.Container(id)));
            var box = screen.CountBox(id);
            Assert.False(box.IsEnabled);
            Assert.Equal("3", box.Text);
            Assert.Empty(screen.Watch.Messages);
        });
    }

    // 上下のボタンは，フォーカスを取らず，押し続けると続けて効く．データに無い箱では押せない．
    [Fact]
    public void SpinButtons_RepeatWithoutTakingFocus_AndAreLockedForMissingNodes()
    {
        var (plan, known) = Plans.Machine(Plan.Empty, "SampleCaster", "SampleCastPlate", count: 2, x: 100, y: 100);
        var (both, missing) = Plans.Machine(plan, "Nope", "NopeRecipe", count: 3, x: 500, y: 100);
        OnScreen(both, screen =>
        {
            foreach (var name in new[] { "CountUp", "CountDown" })
            {
                var button = Spin(screen.Container(known), name);
                Assert.True(button.IsEnabled);
                Assert.False(button.Focusable);
                Assert.Equal((400, 80), (button.Delay, button.Interval));
                Assert.NotNull(button.ToolTip);
                Assert.False(Spin(screen.Container(missing), name).IsEnabled);
            }

            Assert.Empty(screen.Watch.Messages);
        });
    }

    // 別の箱に打ちかけたまま，ある箱のボタンを押すと，打ちかけは確定して（欄の外を押したのと同じ），押した箱が 1 つ増える．
    [Fact]
    public void SpinClick_OnAnotherNode_CommitsTheTypedBox()
    {
        var (plan, typed) = Plans.Machine(Plan.Empty, "SampleCaster", "SampleCastPlate", count: 2, x: 100, y: 100);
        var (both, other) = Plans.Machine(plan, "SampleSmelter", "SampleSmeltOre", count: 5, x: 500, y: 100);
        OnScreen(both, screen =>
        {
            var box = screen.CountBox(typed);
            Assert.True(box.Focus());
            box.Text = "9";

            PressByMouse(Spin(screen.Container(other), "CountUp"));
            screen.Flush();

            Assert.Equal(9, Assert.IsType<MachineNode>(screen.State.Plan.FindNode(typed)).Count);
            Assert.Equal(6, Assert.IsType<MachineNode>(screen.State.Plan.FindNode(other)).Count);
        });
    }

    // テーマごとの，箱の台数の欄と上下のボタンの見た目（人が目で見るための写し）．ボタンは箱の中に収まり，名前の欄は残る．
    [Theory]
    [InlineData("dark")]
    [InlineData("white")]
    [InlineData("menhera-pink")]
    [InlineData("jirai")]
    public void SpinButtons_FitInTheNode_InEveryTheme(string id)
    {
        var (plan, narrow) = Plans.Machine(Plan.Empty, "SampleCaster", "SampleCastPlate", count: 2, x: 40, y: 40);
        var (wide, big) = Plans.Machine(plan, "SampleSmelter", "SampleSmeltOre", count: 999999, x: 440, y: 40);
        var (all, missing) = Plans.Machine(wide, "Nope", "NopeRecipe", count: 3, x: 40, y: 320);
        OnScreen(all, screen =>
        {
            try
            {
                AppTheme.Apply(AppTheme.Find(id));
                screen.Flush();

                foreach (var node in new[] { narrow, big, missing })
                {
                    var container = screen.Container(node);
                    Assert.InRange(container.ActualWidth, NodePlacement.NodeWidth - 2, NodePlacement.NodeMaxWidth + 2);
                    var box = screen.CountBox(node);
                    var boxRight = box.TranslatePoint(new Point(box.ActualWidth, 0), container).X;
                    foreach (var name in new[] { "CountUp", "CountDown" })
                    {
                        var button = Spin(container, name);
                        var area = button.TransformToAncestor(container)
                            .TransformBounds(new Rect(button.RenderSize));
                        Assert.True(area.Width >= 10 && area.Height >= 8, $"{name}: {area}");
                        Assert.True(area.Left >= boxRight, $"{name} が欄に重なる: {area.Left} < {boxRight}");
                        Assert.True(area.Right <= container.ActualWidth && area.Top >= 0
                            && area.Bottom <= NodePlacement.HeaderHeight + 2, $"{name}: {area}");
                    }

                    var title = VisualTree.Descendants<TextBlock>(container)
                        .First(text => text.Text == screen.Node(node).Title);
                    Assert.True(title.ActualWidth >= 60, $"名前の幅 {title.ActualWidth}");
                }

                Assert.Empty(screen.Watch.Messages);
                WindowShot.Save(screen.View, "spin-node-" + id);
            }
            finally
            {
                AppTheme.Apply(AppTheme.Default);
            }
        });
    }

    // 手入力の箱は，台数の代わりに鉛筆のボタンがある．
    [Fact]
    public void ManualNode_HasEditButton_NoCount()
    {
        var (plan, id) = Plans.Manual(Plan.Empty, "鉱山", outputs: "Sample_Ore:30", x: 100, y: 100);
        OnScreen(plan, screen =>
        {
            var container = screen.Container(id);

            var button = Assert.Single(VisualTree.Descendants<Button>(container), found => found.IsVisible);
            Assert.Same(screen.Node(id).EditCommand, button.Command);
            Assert.DoesNotContain(VisualTree.Descendants<TextBox>(container), box => box.IsVisible);
        });
    }

    // 過不足の札と「あと k 台」が見える．
    [Fact]
    public void Badges_AndHint_AreShown()
    {
        OnScreen(screen =>
        {
            var texts = VisibleTexts(screen.View);

            foreach (var expected in new[] { "不足 −18", "不足 −12", "外から", "余力 21", "余り +48", "見本の炉をあと 1 台で足りる" })
            {
                Assert.Contains(expected, texts);
            }
        });
    }

    // 量が決まっていない出口は，丸を押せず，量は「?」．
    [Fact]
    public void UnknownQuantityPort_IsDisabled()
    {
        var (plan, id) = Plans.Machine(Plan.Empty, "SampleMixer", "SampleMixGel", x: 100, y: 100);
        OnScreen(plan, screen =>
        {
            var lump = screen.Node(id).Outputs.Single(port => port.ProductId == "Sample_Lump");

            Assert.False(screen.Dot(lump).IsEnabled);
            Assert.Contains("?", VisibleTexts(screen.Container(id)));
        });
    }

    // 丸の見た目: 不足の入口は赤，つながっていない丸は中が地の色，つながっている丸は中も縁の色．
    [Fact]
    public void Dots_ShowShortageAndConnection()
    {
        var plan = ViewPlans.P();
        OnScreen(plan.Plan, screen =>
        {
            var smelter = screen.Node(plan.Smelter);
            var ore = smelter.Inputs.Single(port => port.ProductId == "Sample_Ore");
            var fuel = smelter.Inputs.Single(port => port.ProductId == "Sample_Fuel");
            var melt = smelter.Outputs.Single(port => port.ProductId == "Sample_Melt");

            Assert.Equal((screen.ResourceColor("WarnBrush"), screen.ResourceColor("WarnBrush")), Dot(screen, ore));
            Assert.Equal((screen.ResourceColor("DotBrush"), screen.ResourceColor("CanvasBrush")), Dot(screen, fuel));
            Assert.Equal((screen.ResourceColor("DotBrush"), screen.ResourceColor("DotBrush")), Dot(screen, melt));
        });

        static (Color Stroke, Color Fill) Dot(Screen screen, PortViewModel port)
        {
            var ellipse = VisualTree.Descendants<Ellipse>(screen.Dot(port)).Single();
            return (((SolidColorBrush)ellipse.Stroke).Color, ((SolidColorBrush)ellipse.Fill).Color);
        }
    }

    // 線の見た目: 捨てる線は点線で黄色，選んだ線は青．
    [Fact]
    public void Wires_ShowDisposalAndSelection()
    {
        var plan = ViewPlans.P();
        OnScreen(plan.Plan, screen =>
        {
            var disposal = screen.Editor.Links.Single(link => link.Target.Node.Id == plan.Vent);
            var normal = screen.Editor.Links.Single(link => link.Target.Node.Id == plan.Caster);

            Assert.Equal([5d, 4d], screen.Wire(disposal).StrokeDashArray);
            Assert.Equal(screen.ResourceColor("DumpBrush"), ((SolidColorBrush)screen.Wire(disposal).Stroke).Color);
            Assert.Empty(screen.Wire(normal).StrokeDashArray);
            Assert.Equal(screen.ResourceColor("WireBrush"), ((SolidColorBrush)screen.Wire(normal).Stroke).Color);
            Assert.Equal("36", screen.Wire(normal).Text);

            screen.Editor.SelectedLinks.Add(normal);
            screen.Flush();

            Assert.Equal(screen.ResourceColor("AccentBrush"), ((SolidColorBrush)screen.Wire(normal).Stroke).Color);
        });
    }

    // データに無い箱の線は，消さずに幻の丸へつなぎ，薄く出す．
    [Fact]
    public void MissingNode_KeepsWires_AtTheNodeEdges()
    {
        var (plan, missing) = Plans.Machine(Plan.Empty, "Nope", "NopeRecipe", x: 40, y: 40);
        var (withCaster, caster) = Plans.Machine(plan, "SampleCaster", "SampleCastPlate", x: 400, y: 80);
        var linked = Plans.Link(withCaster, missing, caster, "Sample_Melt");
        OnScreen(linked, screen =>
        {
            var link = Assert.Single(screen.Editor.Links);
            Assert.InRange(link.Source.Anchor.X, 40 + 226 - 4, 40 + 226 + 4);
            Assert.InRange(link.Target.Anchor.X, 400 - 4, 400 + 4);
            Assert.Equal(0.45, screen.Wire(link).Opacity);
            Assert.False(screen.Dot(link.Source).IsEnabled);
            Assert.Empty(screen.Watch.Messages);
        });
    }

    // 選んだ箱の枠が出ても，中身の位置はずれない．
    [Fact]
    public void SelectingNode_DoesNotShiftPorts()
    {
        var plan = ViewPlans.P();
        OnScreen(plan.Plan, screen =>
        {
            var ore = screen.Node(plan.Smelter).Inputs.Single(port => port.ProductId == "Sample_Ore");
            var before = ore.Anchor;

            screen.Editor.SelectOnly(plan.Smelter);
            screen.Flush();

            Assert.True(screen.Container(plan.Smelter).IsSelected);
            Assert.Equal(before, ore.Anchor);
        });
    }

    // ----- 候補 -----

    // 候補を開くと欄が出て，閉じると消える．
    [Fact]
    public void Candidates_ShowWhenOpen_ListItems_AndHideWhenClosed()
    {
        var (plan, id) = Plans.Machine(Plan.Empty, "SampleCaster", "SampleCastPlate", count: 2, x: 400, y: 200);
        OnScreen(plan, screen =>
        {
            Assert.False(screen.View.CandidatesPanel.IsVisible);

            // つながっていない丸の位置は，押したときに入る（撮る絵を，押して開いたときと同じにする）
            screen.Dot(Melt(screen, id)).UpdateAnchor();
            screen.Editor.Candidates.Open(Melt(screen, id));
            screen.Flush();

            Assert.True(screen.View.CandidatesPanel.IsVisible);
            var texts = VisibleTexts(screen.View.CandidatesPanel);
            foreach (var expected in new[] { "見本の溶湯 を作るレシピ", "見本の炉", "× 2", "手入力の箱で入れる" })
            {
                Assert.Contains(expected, texts);
            }

            Assert.Empty(screen.Watch.Messages);
            WindowShot.Save(screen.View, "editor-candidates");

            screen.Editor.Candidates.Close();
            screen.Flush();

            Assert.False(screen.View.CandidatesPanel.IsVisible);
        });
    }

    // 候補の欄の文字には，影の効果を掛けない（掛けると，文字がにじむ）．影は後ろの板だけに付ける．
    [Fact]
    public void Candidates_TextIsNotUnderAnEffect()
    {
        var (plan, id) = Plans.Machine(Plan.Empty, "SampleCaster", "SampleCastPlate", count: 2, x: 400, y: 200);
        OnScreen(plan, screen =>
        {
            screen.Editor.Candidates.Open(Melt(screen, id));
            screen.Flush();

            var text = VisualTree.Descendants<TextBlock>(screen.View.CandidatesPanel).First(found => found.IsVisible);
            for (DependencyObject? node = text; node is not null && !ReferenceEquals(node, screen.View);
                 node = VisualTreeHelper.GetParent(node))
            {
                Assert.Null((node as UIElement)?.Effect);
            }

            Assert.Contains(VisualTree.Descendants<Border>(screen.View.CandidatesPanel), border => border.Effect is not null);
        });
    }

    // 表示の位置と倍率を変えていても，丸が見えている所の近くに出る．
    [Fact]
    public void Candidates_FollowViewportAndZoom()
    {
        var (plan, id) = Plans.Machine(Plan.Empty, "SampleCaster", "SampleCastPlate", count: 2, x: 400, y: 200);
        OnScreen(plan, screen =>
        {
            screen.Editor.SetView(new PlanView(100, 50, 0.5));
            screen.Flush();
            var melt = Melt(screen, id);
            melt.Anchor = new Point(500, 300);

            screen.Editor.Candidates.Open(melt);
            screen.Flush();

            Assert.Equal(((500 - 100) * 0.5) - 16, Canvas.GetLeft(screen.View.CandidatesPanel));
            Assert.Equal(((300 - 50) * 0.5) + 14, Canvas.GetTop(screen.View.CandidatesPanel));
        });
    }

    // 入口の候補は，丸の少し左下に出る．
    [Fact]
    public void Candidates_ArePlacedNearThePort()
    {
        var (plan, id) = Plans.Machine(Plan.Empty, "SampleCaster", "SampleCastPlate", count: 2, x: 400, y: 200);
        OnScreen(plan, screen =>
        {
            var melt = Melt(screen, id);
            melt.Anchor = new Point(500, 300);

            screen.Editor.Candidates.Open(melt);
            screen.Flush();

            var panel = screen.View.CandidatesPanel;
            Assert.Equal(238, panel.ActualWidth);
            Assert.Equal(484, Canvas.GetLeft(panel));
            Assert.Equal(314, Canvas.GetTop(panel));
        });
    }

    // 出口の候補は，欄の右端が丸の少し右に来るように出る．
    [Fact]
    public void Candidates_OfOutputPort_ExtendToTheLeft()
    {
        var (plan, id) = Plans.Machine(Plan.Empty, "SampleCaster", "SampleCastPlate", count: 2, x: 400, y: 200);
        OnScreen(plan, screen =>
        {
            var plate = screen.Node(id).Outputs.Single();
            plate.Anchor = new Point(600, 100);

            screen.Editor.Candidates.Open(plate);
            screen.Flush();

            Assert.Equal(600 - 238 + 16, Canvas.GetLeft(screen.View.CandidatesPanel));
            Assert.Equal(114, Canvas.GetTop(screen.View.CandidatesPanel));
        });
    }

    // 画面の端の丸でも，欄は画面の中に収まる．
    [Fact]
    public void Candidates_StayInsideTheView()
    {
        var (plan, id) = Plans.Machine(Plan.Empty, "SampleCaster", "SampleCastPlate", count: 2, x: 400, y: 200);
        OnScreen(plan, screen =>
        {
            var melt = Melt(screen, id);
            melt.Anchor = new Point(1090, 630);

            screen.Editor.Candidates.Open(melt);
            screen.Flush();

            var panel = screen.View.CandidatesPanel;
            var left = Canvas.GetLeft(panel);
            var top = Canvas.GetTop(panel);
            Assert.InRange(left, 0, 1100 - panel.ActualWidth);
            Assert.InRange(top, 0, 640 - panel.ActualHeight);
        });
    }

    // つながっていない丸を押して離すと，その丸の近くに候補が出る（丸の位置は，つながっていないと入っていないため）．
    [Fact]
    public void ClickOnUnconnectedDot_OpensCandidatesNearIt()
    {
        var (plan, id) = Plans.Machine(Plan.Empty, "SampleCaster", "SampleCastPlate", count: 2, x: 400, y: 200);
        OnScreen(plan, screen =>
        {
            var dot = screen.Dot(Melt(screen, id));

            // 押して，同じ丸の上で離す（Nodify のマウスの操作と同じ呼び出し）
            dot.BeginConnecting();
            dot.EndConnecting(dot);
            screen.Flush();

            var center = dot.TranslatePoint(new Point(dot.ActualWidth / 2, dot.ActualHeight / 2), screen.View);
            Assert.True(screen.Editor.Candidates.IsOpen);
            Assert.Equal(center.X - 16, Canvas.GetLeft(screen.View.CandidatesPanel), 1.0);
            Assert.Equal(center.Y + 14, Canvas.GetTop(screen.View.CandidatesPanel), 1.0);
        });
    }

    // 開いたまま別の丸に切り替えたら，そちらの場所へ移る．
    [Fact]
    public void Candidates_MoveWhenOpenedForAnotherPort()
    {
        var (plan, id) = Plans.Machine(Plan.Empty, "SampleCaster", "SampleCastPlate", count: 2, x: 400, y: 200);
        OnScreen(plan, screen =>
        {
            var melt = Melt(screen, id);
            var plate = screen.Node(id).Outputs.Single();
            melt.Anchor = new Point(500, 300);
            plate.Anchor = new Point(600, 100);
            screen.Editor.Candidates.Open(melt);
            screen.Flush();

            screen.Editor.Candidates.Open(plate);
            screen.Flush();

            Assert.Equal(600 - 238 + 16, Canvas.GetLeft(screen.View.CandidatesPanel));
            Assert.Equal(114, Canvas.GetTop(screen.View.CandidatesPanel));
        });
    }

    // 候補の欄の外を押すと閉じ，中を押しても閉じない．
    [Fact]
    public void Candidates_CloseOnPressOutside_NotInside()
    {
        var (plan, id) = Plans.Machine(Plan.Empty, "SampleCaster", "SampleCastPlate", count: 2, x: 400, y: 200);
        OnScreen(plan, screen =>
        {
            screen.Editor.Candidates.Open(Melt(screen, id));
            screen.Flush();

            PressMouse(VisualTree.Descendants<TextBlock>(screen.View.CandidatesPanel).First());
            Assert.True(screen.Editor.Candidates.IsOpen);

            PressMouse(screen.View.Editor);
            Assert.False(screen.Editor.Candidates.IsOpen);
        });
    }

    // Esc で候補を閉じる．
    [Fact]
    public void EscapeKey_ClosesCandidates()
    {
        var (plan, id) = Plans.Machine(Plan.Empty, "SampleCaster", "SampleCastPlate", count: 2, x: 400, y: 200);
        OnScreen(plan, screen =>
        {
            screen.Editor.Candidates.Open(Melt(screen, id));
            screen.Flush();
            Assert.True(screen.View.Editor.Focus());

            PressKey(screen.View.Editor, Key.Escape);

            Assert.False(screen.Editor.Candidates.IsOpen);
        });
    }

    // ----- キーとマウス -----

    // Delete と Esc が登録してある．
    [Fact]
    public void KeyBindings_AreRegistered()
    {
        OnScreen(screen =>
        {
            var bindings = screen.View.InputBindings.OfType<KeyBinding>().ToList();

            var delete = Assert.Single(bindings, binding => binding.Key == Key.Delete);
            Assert.Same(screen.Editor.DeleteSelectionCommand, delete.Command);
            var escape = Assert.Single(bindings, binding => binding.Key == Key.Escape);
            Assert.NotNull(escape.Command);
        });
    }

    // 編集面にフォーカスがあれば，Delete で選んだ箱が消える．
    [Fact]
    public void DeleteKey_RemovesSelectedNode()
    {
        var (plan, id) = Plans.Machine(Plan.Empty, "SampleSmelter", "SampleSmeltOre", x: 100, y: 100);
        OnScreen(plan, screen =>
        {
            screen.Editor.SelectOnly(id);
            Assert.True(screen.View.Editor.Focus());

            PressKey(screen.View.Editor, Key.Delete);

            Assert.Empty(screen.State.Plan.Nodes);
        });
    }

    // 作者が同じ PC でキーを押している最中でも，結果が変わらない．
    // キーの割り当ては，上げた知らせではなく，このスレッドの押下の表で Shift・Ctrl・Alt を見るので，補助が，上げる前に表を空にする．
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DeleteKey_Works_WhileTheAuthorHoldsModifierKeys(bool withPreview)
    {
        var (plan, id) = Plans.Machine(Plan.Empty, "SampleSmelter", "SampleSmeltOre", x: 100, y: 100);
        OnScreen(plan, screen =>
        {
            screen.Editor.SelectOnly(id);
            Assert.True(screen.View.Editor.Focus());
            ThreadKeys.HoldModifiers();
            Assert.NotEqual(ModifierKeys.None, Keyboard.Modifiers);

            if (withPreview)
            {
                KeyDown(screen.View.Editor, Key.Delete);
            }
            else
            {
                PressKey(screen.View.Editor, Key.Delete);
            }

            Assert.Empty(screen.State.Plan.Nodes);
        });
    }

    // 同じく，Esc で候補が閉じる．
    [Fact]
    public void EscapeKey_Works_WhileTheAuthorHoldsModifierKeys()
    {
        var (plan, id) = Plans.Machine(Plan.Empty, "SampleCaster", "SampleCastPlate", count: 2, x: 400, y: 200);
        OnScreen(plan, screen =>
        {
            screen.Editor.Candidates.Open(Melt(screen, id));
            screen.Flush();
            Assert.True(screen.View.Editor.Focus());
            ThreadKeys.HoldModifiers();

            PressKey(screen.View.Editor, Key.Escape);

            Assert.False(screen.Editor.Candidates.IsOpen);
        });
    }

    // 台数の欄で Delete を押しても，箱は消えない．
    [Fact]
    public void DeleteKey_InsideCountBox_KeepsNodes()
    {
        var (plan, id) = Plans.Machine(Plan.Empty, "SampleSmelter", "SampleSmeltOre", count: 2, x: 100, y: 100);
        OnScreen(plan, screen =>
        {
            screen.Editor.SelectOnly(id);
            var box = screen.CountBox(id);
            Assert.True(box.Focus());
            box.Select(box.Text.Length, 0);

            PressKey(box, Key.Delete);

            Assert.Single(screen.State.Plan.Nodes);
        });
    }

    // 台数の欄で Enter を押すと計画に入り，フォーカスは欄から出て編集面の中に残る．
    [Fact]
    public void CountBox_Enter_AppliesTheCount()
    {
        var (plan, id) = Plans.Machine(Plan.Empty, "SampleSmelter", "SampleSmeltOre", x: 100, y: 100);
        OnScreen(plan, screen =>
        {
            var box = screen.CountBox(id);
            Assert.True(box.Focus());
            box.Text = "5";

            PressKey(box, Key.Enter);
            screen.Flush();

            Assert.Equal(5, Assert.IsType<MachineNode>(screen.State.Plan.FindNode(id)).Count);
            Assert.NotSame(box, Keyboard.FocusedElement);
            Assert.True(screen.View.IsKeyboardFocusWithin);
        });
    }

    // 台数を打ったまま欄の外（空いた所）を押すと，確定する．
    [Fact]
    public void ClickOutsideCountBox_CommitsTheCount()
    {
        var (plan, id) = Plans.Machine(Plan.Empty, "SampleSmelter", "SampleSmeltOre", x: 100, y: 100);
        OnScreen(plan, screen =>
        {
            var box = screen.CountBox(id);
            Assert.True(box.Focus());
            box.Text = "3";

            PressMouse(screen.View.Editor);
            screen.Flush();

            Assert.Equal(3, Assert.IsType<MachineNode>(screen.State.Plan.FindNode(id)).Count);
            Assert.NotSame(box, Keyboard.FocusedElement);
        });
    }

    // 欄の中を押しただけでは，確定しない（打っている途中なので）．
    [Fact]
    public void PressInsideCountBox_KeepsTyping()
    {
        var (plan, id) = Plans.Machine(Plan.Empty, "SampleSmelter", "SampleSmeltOre", x: 100, y: 100);
        OnScreen(plan, screen =>
        {
            var box = screen.CountBox(id);
            Assert.True(box.Focus());
            box.Text = "3";

            PressMouse(VisualTree.Descendants<ScrollViewer>(box).First());

            Assert.Same(box, Keyboard.FocusedElement);
            Assert.Equal(1, Assert.IsType<MachineNode>(screen.State.Plan.FindNode(id)).Count);
        });
    }

    // フォーカスが編集面の外にあるとき（左の検索欄など），編集面を押すとフォーカスが移る．
    [Fact]
    public void PressInView_MovesFocusFromOutside()
    {
        Sta.Run(() =>
        {
            Loc.Instance.Language = UiLanguage.Japanese;
            var state = new PlannerState(Loc.Instance);
            state.SetDataset(SampleData.Load());
            var view = new EditorView { DataContext = new EditorViewModel(state), Height = 300 };
            var outside = new TextBox();
            var panel = new StackPanel();
            panel.Children.Add(outside);
            panel.Children.Add(view);
            using var host = new ViewHost(panel, 600, 340);
            Assert.True(outside.Focus());

            PressMouse(view.Editor);

            Assert.Same(view.Editor, Keyboard.FocusedElement);
        });
    }

    // ----- 欄で押したキー，欄が消えるときのフォーカス -----

    // 台数の欄で Enter・Esc を押して離しても，箱の選択は変わらない
    // （欄が確定するとフォーカスが箱へ移り，続く KeyUp が箱に届くと，Nodify が選択を変える）．
    [Theory]
    [InlineData(Key.Enter, null)]
    [InlineData(Key.Enter, "edited")]
    [InlineData(Key.Enter, "other")]
    [InlineData(Key.Escape, "edited")]
    [InlineData(Key.Escape, "other")]
    public void KeyUpAfterCountBox_KeepsSelection(Key key, string? selected)
    {
        OnTwoMachines((screen, edited, other) =>
        {
            Select(screen, selected switch { "edited" => edited, "other" => other, _ => null });
            var box = screen.CountBox(edited);
            Assert.True(box.Focus());
            var before = screen.Editor.SelectedNodes.ToList();

            KeyDown(box, key);
            KeyUp(Keyboard.FocusedElement, key);
            screen.Flush();

            Assert.Equal(before, screen.Editor.SelectedNodes);
        });
    }

    // キーを押しっぱなしにして，繰り返しが箱へ届いてから離しても，選択は変わらない．
    [Theory]
    [InlineData(Key.Enter)]
    [InlineData(Key.Escape)]
    public void HeldKeyFromCountBox_KeepsSelection(Key key)
    {
        OnTwoMachines((screen, edited, other) =>
        {
            Select(screen, other);
            var box = screen.CountBox(edited);
            Assert.True(box.Focus());
            var before = screen.Editor.SelectedNodes.ToList();

            KeyDown(box, key);
            KeyDown(Keyboard.FocusedElement, key, repeat: true);
            KeyDown(Keyboard.FocusedElement, key, repeat: true);
            KeyUp(Keyboard.FocusedElement, key);
            screen.Flush();

            Assert.Equal(before, screen.Editor.SelectedNodes);
        });
    }

    // 欄にフォーカスがあるまま KeyUp が来ても（日本語入力の確定や空白），箱の選択は変わらない．
    [Theory]
    [InlineData(Key.Enter)]
    [InlineData(Key.Escape)]
    [InlineData(Key.Space)]
    public void KeyUpInsideCountBox_KeepsSelection(Key key)
    {
        OnTwoMachines((screen, edited, other) =>
        {
            Select(screen, other);
            var box = screen.CountBox(edited);
            Assert.True(box.Focus());
            var before = screen.Editor.SelectedNodes.ToList();

            KeyUp(box, key);
            screen.Flush();

            Assert.Equal(before, screen.Editor.SelectedNodes);
        });
    }

    // 止めるのは欄で押した分だけ: 欄の Enter の KeyUp は止め，そのあと箱で押した Enter の KeyUp はそのまま通す
    // （箱の Enter は，Nodify が選択を切り替える）．
    [Fact]
    public void KeyUp_IsSwallowedOnlyForKeysPressedInAField()
    {
        OnTwoMachines((screen, edited, other) =>
        {
            var box = screen.CountBox(edited);
            Assert.True(box.Focus());
            KeyDown(box, Key.Enter);
            Assert.True(PreviewKeyUp(Keyboard.FocusedElement, Key.Enter).Handled);

            var container = screen.Container(other);
            KeyDown(container, Key.Enter);

            Assert.False(PreviewKeyUp(container, Key.Enter).Handled);
        });
    }

    // 候補の行を押して箱を足すと欄が消えるが，フォーカスは編集面に残り，Delete で足した箱を消せる．
    [Fact]
    public void ChoosingACandidate_KeepsFocusInView_SoDeleteWorks()
    {
        var (plan, id) = Plans.Machine(Plan.Empty, "SampleCaster", "SampleCastPlate", count: 2, x: 400, y: 200);
        OnScreen(plan, screen =>
        {
            screen.Editor.Candidates.Open(Melt(screen, id));
            screen.Flush();
            var row = VisualTree.Descendants<Button>(screen.View.CandidatesPanel).First(button => button.DataContext is CandidateItem);
            Assert.True(row.Focus());

            row.Command.Execute(row.CommandParameter);
            screen.Flush();

            Assert.True(screen.View.IsKeyboardFocusWithin);
            var added = Assert.IsType<NodeViewModel>(Assert.Single(screen.Editor.SelectedNodes));
            // 行を Enter で押したときは，離したキーが移った先へ届く
            KeyUp(Keyboard.FocusedElement, Key.Enter);
            Assert.Same(added, Assert.Single(screen.Editor.SelectedNodes));

            KeyDown(Keyboard.FocusedElement, Key.Delete);

            Assert.DoesNotContain(screen.State.Plan.Nodes, node => node.Id == added.Id);
        });
    }

    // 候補を Esc で閉じても，箱の選択は残る（Nodify は，離した Esc で全部の選択を外す）．
    // focus: Esc を押したときにフォーカスがある所（editor: 編集面，row: 候補の行）．
    [Theory]
    [InlineData("editor")]
    [InlineData("row")]
    public void EscapeClosingCandidates_KeepsSelection(string focus)
    {
        var (plan, id) = Plans.Machine(Plan.Empty, "SampleCaster", "SampleCastPlate", count: 2, x: 400, y: 200);
        OnScreen(plan, screen =>
        {
            screen.Editor.SelectOnly(id);
            screen.Editor.Candidates.Open(Melt(screen, id));
            screen.Flush();
            UIElement target = focus == "row"
                ? VisualTree.Descendants<Button>(screen.View.CandidatesPanel).First(button => button.DataContext is CandidateItem)
                : screen.View.Editor;
            Assert.True(target.Focus());

            KeyDown(target, Key.Escape);
            screen.Flush();
            Assert.True(screen.View.IsKeyboardFocusWithin);
            KeyUp(Keyboard.FocusedElement, Key.Escape);

            Assert.False(screen.Editor.Candidates.IsOpen);
            Assert.Same(screen.Node(id), Assert.Single(screen.Editor.SelectedNodes));
        });
    }

    // 止めるのは，候補を閉じた Esc の KeyUp だけ: 候補が閉じているときに押した Esc の KeyUp は，そのまま通す
    // （Nodify が選択を外す）．
    [Fact]
    public void EscapeKeyUp_IsSwallowedOnlyWhenItClosedCandidates()
    {
        var (plan, id) = Plans.Machine(Plan.Empty, "SampleCaster", "SampleCastPlate", count: 2, x: 400, y: 200);
        OnScreen(plan, screen =>
        {
            screen.Editor.Candidates.Open(Melt(screen, id));
            screen.Flush();
            Assert.True(screen.View.Editor.Focus());
            KeyDown(screen.View.Editor, Key.Escape);
            screen.Flush();
            Assert.True(PreviewKeyUp(screen.View.Editor, Key.Escape).Handled);

            KeyDown(screen.View.Editor, Key.Escape);

            Assert.False(PreviewKeyUp(screen.View.Editor, Key.Escape).Handled);
        });
    }

    // 欄で押したキーの「離し」が届かなかった（押したまま別のアプリへ移った，など）あとでも，
    // 次に箱で押したキーの「離し」は止めない（残った印は，次に押したときに消す）．
    [Fact]
    public void KeyUp_IsNotSwallowed_AfterAPressInAFieldWasNeverReleased()
    {
        OnTwoMachines((screen, edited, other) =>
        {
            var box = screen.CountBox(edited);
            Assert.True(box.Focus());
            KeyDown(box, Key.Enter);
            var container = screen.Container(other);

            KeyDown(container, Key.Enter);

            Assert.False(PreviewKeyUp(container, Key.Enter).Handled);
        });
    }

    // 台数の欄を持つ箱が 2 つ（edited: 打つほう，other: 別のほう）
    private static void OnTwoMachines(Action<Screen, string, string> body)
    {
        var (plan, edited) = Plans.Machine(Plan.Empty, "SampleSmelter", "SampleSmeltOre", x: 40, y: 40);
        var (both, other) = Plans.Machine(plan, "SampleCaster", "SampleCastPlate", x: 400, y: 40);
        OnScreen(both, screen => body(screen, edited, other));
    }

    private static void Select(Screen screen, string? nodeId)
    {
        if (nodeId is not null)
        {
            screen.Editor.SelectOnly(nodeId);
        }

        screen.Flush();
    }

    private static readonly MethodInfo SetRepeat =
        typeof(KeyEventArgs).GetMethod("SetRepeat", BindingFlags.NonPublic | BindingFlags.Instance)!;

    // 実際の入力と同じに，Preview（上から下へ）のあと本体（下から上へ）を上げる（処理済みの印は引き継がれる）
    private static void KeyDown(IInputElement target, Key key, bool repeat = false) =>
        RaiseKey((UIElement)target, key, Keyboard.PreviewKeyDownEvent, Keyboard.KeyDownEvent, repeat);

    private static void KeyUp(IInputElement target, Key key) =>
        RaiseKey((UIElement)target, key, Keyboard.PreviewKeyUpEvent, Keyboard.KeyUpEvent, repeat: false);

    // 離したキーの，上から下への知らせだけ（編集面が止めたかを見る）
    private static KeyEventArgs PreviewKeyUp(IInputElement target, Key key)
    {
        var element = (UIElement)target;
        var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(element)!, 0, key)
        {
            RoutedEvent = Keyboard.PreviewKeyUpEvent,
        };
        ThreadKeys.ReleaseAll();
        element.RaiseEvent(args);
        return args;
    }

    private static void RaiseKey(UIElement target, Key key, RoutedEvent preview, RoutedEvent main, bool repeat)
    {
        var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(target)!, 0, key)
        {
            RoutedEvent = preview,
        };
        if (repeat)
        {
            SetRepeat.Invoke(args, [true]);
        }

        // 割り当ては，このスレッドの押下の表で Shift・Ctrl・Alt を見る．作者が押しているキーに左右されないように，空にしてから上げる
        ThreadKeys.ReleaseAll();
        target.RaiseEvent(args);
        args.RoutedEvent = main;
        target.RaiseEvent(args);
    }

    // ----- 言語 -----

    // 英語に切り替えると，名前と札が英語になる．
    [Fact]
    public void English_ShowsEnglishTexts()
    {
        OnScreen(screen =>
        {
            Loc.Instance.Language = UiLanguage.English;
            screen.Flush();

            var texts = VisibleTexts(screen.View);
            Assert.Contains("Sample smelter", texts);
            Assert.Contains("external", texts);
            Assert.DoesNotContain("見本の炉", texts);
            Assert.Empty(screen.Watch.Messages);
            WindowShot.Save(screen.View, "editor-plan-p-en");
        });
    }

    // ----- 補助 -----

    private static PortViewModel Melt(Screen screen, string nodeId) =>
        screen.Node(nodeId).Inputs.Single(port => port.ProductId == "Sample_Melt");

    private static List<string> VisibleTexts(DependencyObject root) =>
        VisualTree.Descendants<TextBlock>(root).Where(text => text.IsVisible).Select(text => text.Text).ToList();

    private static void PressMouse(UIElement target)
    {
        ThreadKeys.ReleaseAll();
        target.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
        {
            RoutedEvent = UIElement.PreviewMouseDownEvent,
        });
    }

    private static RepeatButton Spin(DependencyObject root, string name) =>
        VisualTree.Descendants<RepeatButton>(root).Single(button => button.Name == name);

    // マウスの左ボタンで押して離したときと同じ道筋（編集面が先に受ける PreviewMouseDown を含む）
    private static void PressByMouse(UIElement target)
    {
        ThreadKeys.ReleaseAll();
        foreach (var routed in new[] { Mouse.PreviewMouseDownEvent, Mouse.MouseDownEvent, Mouse.MouseUpEvent })
        {
            target.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = routed });
        }
    }

    private static void PressKey(UIElement target, Key key)
    {
        ThreadKeys.ReleaseAll();
        target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(target)!, 0, key)
        {
            RoutedEvent = Keyboard.KeyDownEvent,
        });
    }
}
