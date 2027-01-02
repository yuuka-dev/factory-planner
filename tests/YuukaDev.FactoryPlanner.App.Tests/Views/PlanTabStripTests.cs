using System.Reflection;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.App.Shell;
using YuukaDev.FactoryPlanner.App.State;
using YuukaDev.FactoryPlanner.App.Themes;
using YuukaDev.FactoryPlanner.App.Views;

namespace YuukaDev.FactoryPlanner.App.Tests;

/// <summary>タブの帯の画面のテスト．帯は，自然な高さで並ぶように，縦並びの入れ物に載せる．</summary>
public sealed class PlanTabStripTests
{
    private sealed record Screen(PlanTabStrip Strip, PlanTabsViewModel Tabs, PlannerState State, BindingErrorWatch Watch,
        ViewHost Host)
    {
        public List<RadioButton> Buttons => [.. VisualTree.Descendants<RadioButton>(Strip)];

        public List<TextBox> Boxes => [.. VisualTree.Descendants<TextBox>(Strip)];

        public void Add(int count = 1)
        {
            for (var i = 0; i < count; i++)
            {
                Tabs.AddCommand.Execute(null);
            }

            Host.Flush();
        }
    }

    private static void OnScreen(Action<Screen> body, double width = 800) => Sta.Run(() =>
    {
        Loc.Instance.Language = UiLanguage.Japanese;
        try
        {
            using var watch = new BindingErrorWatch();
            var state = new PlannerState(Loc.Instance);
            var tabs = new PlanTabsViewModel(state);
            var strip = new PlanTabStrip { DataContext = tabs };
            var root = new StackPanel();
            root.Children.Add(strip);
            using var host = new ViewHost(root, width, 100);
            body(new Screen(strip, tabs, state, watch, host));
        }
        finally
        {
            Loc.Instance.Language = UiLanguage.Japanese;
        }
    });

    // ----- 並び -----

    // タブが 1 つなら × は出ない．2 つにすると両方に出る．選んでいるタブには印（下の線と字の色）が付く．
    [Fact]
    public void Tabs_ShowCloseOnlyWhenTwoOrMore_AndMarkTheSelected()
    {
        OnScreen(screen =>
        {
            var only = Assert.Single(screen.Buttons);
            Assert.Equal("計画 1", Name(only).Text);
            Assert.False(Close(only).IsVisible);
            Assert.True(only.IsChecked);

            screen.Add();

            Assert.Equal(["計画 1", "計画 2"], screen.Buttons.Select(tab => Name(tab).Text).ToArray());
            Assert.All(screen.Buttons, tab => Assert.True(Close(tab).IsVisible));
            Assert.Equal([false, true], screen.Buttons.Select(tab => tab.IsChecked == true).ToArray());
            Assert.Equal(Brush("AccentBrush"), Underline(screen.Buttons[1]));
            Assert.Equal(Colors.Transparent, Underline(screen.Buttons[0]));
            Assert.Equal(Brush("TextBrush"), Color(Name(screen.Buttons[1]).Foreground));
            Assert.Equal(Brush("MutedBrush"), Color(Name(screen.Buttons[0]).Foreground));
            Assert.All(screen.Boxes, box => Assert.False(box.IsVisible));
            Assert.Empty(screen.Watch.Messages);
            WindowShot.Save(screen.Strip, "plan-tab-strip");
        });
    }

    // + は右の端のタブのすぐ右．重ねると出る文と，× の文．
    [Fact]
    public void AddButton_SitsRightOfTheLastTab_AndAdds()
    {
        OnScreen(screen =>
        {
            screen.Add();
            var add = screen.Strip.AddButton;
            var gap = Left(add, screen.Strip) - (Left(screen.Buttons[^1], screen.Strip) + screen.Buttons[^1].ActualWidth);
            Assert.InRange(gap, 0, 8);
            Assert.Equal("計画を足す", add.ToolTip);
            Assert.Equal("消す", Close(screen.Buttons[0]).ToolTip);

            Click(add);
            screen.Host.Flush();

            Assert.Equal(3, screen.State.Book.Tabs.Count);
            Assert.Equal(3, screen.Buttons.Count);
        });
    }

    // 押すと選ぶ．× はそのタブを消す（選ばない）．
    [Fact]
    public void Click_SelectsAndCloses()
    {
        OnScreen(screen =>
        {
            screen.Add(2);
            var ids = screen.State.Book.Tabs.Select(tab => tab.Id).ToArray();

            Click(screen.Buttons[0]);
            screen.Host.Flush();
            Assert.Equal(ids[0], screen.State.ActiveTabId);
            Assert.Equal([true, false, false], screen.Buttons.Select(tab => tab.IsChecked == true).ToArray());

            Click(Close(screen.Buttons[1]));
            screen.Host.Flush();

            Assert.Equal([ids[0], ids[2]], screen.State.Book.Tabs.Select(tab => tab.Id).ToArray());
            Assert.Equal(ids[0], screen.State.ActiveTabId);
            Assert.Equal([true, false], screen.Buttons.Select(tab => tab.IsChecked == true).ToArray());
            Assert.Empty(screen.Watch.Messages);
        });
    }

    // ----- 名前を変える -----

    // 始めると欄が出てフォーカスが入り，全部を選ぶ．Enter で確定して欄が消える．
    [Fact]
    public void Rename_EnterCommits()
    {
        OnScreen(screen =>
        {
            var box = BeginRename(screen, 0);
            Assert.False(screen.Buttons[0].IsVisible);
            Assert.Same(box, Keyboard.FocusedElement);
            Assert.Equal("計画 1", box.SelectedText);

            box.Text = " 鉄 ";
            Press(box, Key.Enter);
            screen.Host.Flush();

            Assert.Equal("鉄", screen.State.Book.Tabs[0].Name);
            Assert.False(box.IsVisible);
            Assert.True(screen.Buttons[0].IsVisible);
            Assert.Equal("鉄", Name(screen.Buttons[0]).Text);
            Assert.NotSame(box, Keyboard.FocusedElement);
            Assert.Empty(screen.Watch.Messages);
        });
    }

    // Esc は取り消し．
    [Fact]
    public void Rename_EscapeCancels()
    {
        OnScreen(screen =>
        {
            var box = BeginRename(screen, 0);
            box.Text = "鉄";

            Press(box, Key.Escape);
            screen.Host.Flush();

            Assert.Equal("", screen.State.Book.Tabs[0].Name);
            Assert.False(box.IsVisible);
            Assert.Equal("計画 1", Name(screen.Buttons[0]).Text);
        });
    }

    // フォーカスが外れたら確定する．もう一度始めると，またフォーカスが入る．
    [Fact]
    public void Rename_LostFocusCommits_AndCanBeginAgain()
    {
        OnScreen(screen =>
        {
            var box = BeginRename(screen, 0);
            box.Text = "鉄";

            Assert.True(screen.Strip.AddButton.Focus());
            screen.Host.Flush();

            Assert.Equal("鉄", screen.State.Book.Tabs[0].Name);
            Assert.False(box.IsVisible);

            box = BeginRename(screen, 0);
            Assert.Same(box, Keyboard.FocusedElement);
            Assert.Equal("鉄", box.SelectedText);
        });
    }

    // タブのダブルクリックで打ち直し始める．欄の中のダブルクリックでは，打ちかけを戻さない．
    [Fact]
    public void DoubleClick_BeginsRename_ButNotInsideTheBox()
    {
        OnScreen(screen =>
        {
            screen.Add();

            DoubleClick(Name(screen.Buttons[0]));
            screen.Host.Flush();

            var box = screen.Boxes[0];
            Assert.True(box.IsVisible);
            Assert.Same(box, Keyboard.FocusedElement);
            box.Text = "打ちかけ";

            DoubleClick(box);
            screen.Host.Flush();

            Assert.Equal("打ちかけ", box.Text);
            Assert.True(box.IsVisible);
            Assert.False(screen.Boxes[1].IsVisible);
        });
    }

    // × の上のダブルクリックでは，打ち直しを始めない．
    [Fact]
    public void DoubleClick_OnClose_DoesNotBeginRename()
    {
        OnScreen(screen =>
        {
            screen.Add();

            DoubleClick(Close(screen.Buttons[0]));
            screen.Host.Flush();

            Assert.All(screen.Boxes, box => Assert.False(box.IsVisible));
        });
    }

    // 右クリックのメニュー: 「名前を変える」と「消す」．タブが 1 つなら「消す」は出ない．
    [Fact]
    public void ContextMenu_RenamesAndCloses()
    {
        OnScreen(screen =>
        {
            var menu = Menu(screen, 0);
            var items = menu.Items.OfType<MenuItem>().ToList();
            Assert.Equal(["名前を変える", "消す"], items.Select(item => (string)item.Header).ToArray());
            Assert.Same(screen.Tabs.Tabs[0].BeginRenameCommand, items[0].Command);
            Assert.Equal(Visibility.Collapsed, items[1].Visibility);

            screen.Add();
            var id = screen.State.Book.Tabs[1].Id;
            items = [.. Menu(screen, 0).Items.OfType<MenuItem>()];
            Assert.Equal(Visibility.Visible, items[1].Visibility);
            Assert.Same(screen.Tabs.Tabs[0].CloseCommand, items[1].Command);

            items[0].Command.Execute(null);
            screen.Host.Flush();
            Assert.Same(screen.Boxes[0], Keyboard.FocusedElement);

            items[1].Command.Execute(null);
            screen.Host.Flush();
            Assert.Equal(id, Assert.Single(screen.State.Book.Tabs).Id);
            Assert.Empty(screen.Watch.Messages);
        });
    }

    // 右クリックのメニュー（見た目の鍵で字を指定している）も，言語のフォントに付いてくる．
    [Fact]
    public void ContextMenu_FollowsTheLanguageFont()
    {
        OnScreen(screen =>
        {
            var menu = Menu(screen, 0);
            Assert.StartsWith("Noto Sans JP", menu.FontFamily.Source, StringComparison.Ordinal);

            AppFont.Apply(UiLanguage.FromCode("ko")!);
            screen.Host.Flush();

            Assert.StartsWith("Malgun Gothic", menu.FontFamily.Source, StringComparison.Ordinal);
            Assert.Empty(screen.Watch.Messages);
        });
    }

    // ----- 長い名前と，多いタブ -----

    // 200 文字の名前（改行が混ざっていても）で，帯の高さは変わらず，名前は上限の幅で「…」になる．重ねると全部が出る．
    [Fact]
    public void LongName_KeepsTheHeight_AndShowsAllInTheToolTip()
    {
        OnScreen(screen =>
        {
            screen.Add();
            var height = screen.Strip.ActualHeight;
            var name = new string('長', 100) + "\n" + new string('名', 99);

            screen.State.RenameTab(screen.State.ActiveTabId, name);
            screen.Host.Flush();

            var tab = screen.Buttons[1];
            var text = Name(tab);
            Assert.Equal(height, screen.Strip.ActualHeight);
            Assert.InRange(text.ActualWidth, 1, text.MaxWidth);
            Assert.InRange(text.MaxWidth, 40, 240);
            Assert.True(VisualTree.FullWidth(text) > text.ActualWidth);
            Assert.Equal(TextTrimming.CharacterEllipsis, text.TextTrimming);
            Assert.Equal(name, tab.ToolTip);

            // 打ち直している間も，高さと幅は同じ範囲
            var box = BeginRename(screen, 1);
            Assert.Equal(height, screen.Strip.ActualHeight);
            Assert.InRange(box.ActualWidth, 1, 240);
            Assert.True(box.ActualHeight <= height);
        });
    }

    // 50 個のタブでも，+ に届く．選んだタブは見える所へ送られ，車輪でも横に送れる．
    [Fact]
    public void FiftyTabs_ScrollAndKeepTheAddButtonReachable()
    {
        OnScreen(screen =>
        {
            var height = screen.Strip.ActualHeight;

            screen.Add(49);

            Assert.Equal(50, screen.Buttons.Count);
            Assert.Equal(height, screen.Strip.ActualHeight);
            var add = screen.Strip.AddButton;
            Assert.True(add.IsVisible);
            Assert.InRange(Left(add, screen.Strip), 0, screen.Strip.ActualWidth - add.ActualWidth);
            Assert.True(screen.Strip.Scroller.ScrollableWidth > 0);
            AssertInView(screen, screen.Buttons[49]);

            screen.State.SelectTab(screen.State.Book.Tabs[0].Id);
            screen.Host.Flush();
            AssertInView(screen, screen.Buttons[0]);
            Assert.Equal(0, screen.Strip.Scroller.HorizontalOffset, 1.0);

            Wheel(screen.Buttons[0], -120);
            screen.Host.Flush();
            var offset = screen.Strip.Scroller.HorizontalOffset;
            Assert.True(offset > 0);

            Wheel(screen.Buttons[1], 120);
            screen.Host.Flush();
            Assert.True(screen.Strip.Scroller.HorizontalOffset < offset);

            Click(add);
            screen.Host.Flush();
            Assert.Equal(51, screen.Buttons.Count);
            AssertInView(screen, screen.Buttons[50]);
            Assert.Empty(screen.Watch.Messages);
        });
    }

    // ----- テーマ -----

    // どのテーマでも，帯・欄・メニューのブラシが引ける．
    [Theory]
    [InlineData("dark")]
    [InlineData("white")]
    [InlineData("menhera-pink")]
    [InlineData("jirai")]
    public void Themes_PaintTheStrip(string id)
    {
        OnScreen(screen =>
        {
            var theme = AppTheme.All.Single(candidate => candidate.Id == id);
            try
            {
                AppTheme.Apply(theme);
                screen.Add();

                var frame = Assert.IsType<Border>(screen.Strip.Content);
                Assert.Equal(Brush("BarBrush", theme), Color(frame.Background));
                Assert.Equal(Brush("LineBrush", theme), Color(frame.BorderBrush));
                Assert.Equal(Brush("AccentBrush", theme), Underline(screen.Buttons[1]));
                Assert.Equal(Brush("TextBrush", theme), Color(Name(screen.Buttons[1]).Foreground));
                Assert.Equal(Brush("MutedBrush", theme), Color(Name(screen.Buttons[0]).Foreground));
                Assert.Equal(Brush("MutedBrush", theme), Color(Close(screen.Buttons[0]).Foreground));
                Assert.Equal(Brush("TextBrush", theme), Color(screen.Strip.AddButton.Foreground));
                var menu = Menu(screen, 0);
                Assert.Equal(Brush("PopupBrush", theme), Color(menu.Background));
                Assert.Equal(Brush("TextBrush", theme), Color(menu.Foreground));
                Assert.All(menu.Items.OfType<MenuItem>(), item => Assert.Equal(Brush("TextBrush", theme), Color(item.Foreground)));
                var box = BeginRename(screen, 0);
                Assert.Equal(Brush("FieldBrush", theme), Color(box.Background));
                Assert.Empty(screen.Watch.Messages);
                WindowShot.Save(screen.Strip, $"plan-tab-strip-{id}");
            }
            finally
            {
                AppTheme.Apply(AppTheme.Default);
            }
        });
    }

    // ----- 補助 -----

    private static TextBlock Name(RadioButton tab) =>
        VisualTree.Descendants<TextBlock>(tab).First(text => text.Name == "Label");

    private static Button Close(RadioButton tab) => VisualTree.Descendants<Button>(tab).Single();

    private static Color Underline(RadioButton tab) => Color(VisualTree.Descendants<Border>(tab).First().BorderBrush);

    private static Color Color(Brush brush) => ((SolidColorBrush)brush).Color;

    private static Color Brush(string key, ThemeInfo? theme = null) =>
        ((SolidColorBrush)AppTheme.Load(theme ?? AppTheme.Default)[key]).Color;

    private static double Left(FrameworkElement element, FrameworkElement ancestor) =>
        element.TransformToAncestor(ancestor).Transform(new Point()).X;

    private static void AssertInView(Screen screen, RadioButton tab)
    {
        var scroller = screen.Strip.Scroller;
        var left = Left(tab, scroller);
        Assert.True(left >= -0.5 && left + tab.ActualWidth <= scroller.ViewportWidth + 0.5,
            $"タブが見える範囲の外です: {left} + {tab.ActualWidth} / {scroller.ViewportWidth}");
    }

    private static TextBox BeginRename(Screen screen, int index)
    {
        screen.Tabs.Tabs[index].BeginRenameCommand.Execute(null);
        screen.Host.Flush();
        var box = screen.Boxes[index];
        Assert.True(box.IsVisible);
        return box;
    }

    // メニューは開かない（ポップアップは画面の中に出てしまう）．開くときと同じく，PlacementTarget を入れて中身を見る
    private static ContextMenu Menu(Screen screen, int index)
    {
        var tab = screen.Buttons[index];
        var menu = tab.ContextMenu!;
        menu.PlacementTarget = tab;
        screen.Host.Flush();
        return menu;
    }

    // 利用者が押したのと同じ道（押した印を付けてから，命令を実行する）
    private static void Click(ButtonBase button)
    {
        typeof(ButtonBase).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(button, null);
    }

    private static void DoubleClick(UIElement target)
    {
        ThreadKeys.ReleaseAll();
        foreach (var routed in new[] { Mouse.PreviewMouseDownEvent, Mouse.MouseDownEvent })
        {
            var args = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = routed };

            // 本物の入力欄は，押した知らせを自分で処理する（画面の外の偽の押下では処理しないので，上の部品が
            // フォーカスを取ってしまう）．処理済みでも，ダブルクリックの知らせは出る
            args.Handled = routed == Mouse.MouseDownEvent && target is TextBox;
            typeof(MouseButtonEventArgs).GetProperty(nameof(MouseButtonEventArgs.ClickCount))!.SetValue(args, 2);
            target.RaiseEvent(args);
        }

        Mouse.Capture(null);
    }

    private static void Wheel(UIElement target, int delta) =>
        target.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, delta) { RoutedEvent = UIElement.PreviewMouseWheelEvent });

    private static void Press(TextBox box, Key key)
    {
        ThreadKeys.ReleaseAll();
        box.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(box)!, 0, key)
        {
            RoutedEvent = Keyboard.KeyDownEvent,
        });
    }
}
