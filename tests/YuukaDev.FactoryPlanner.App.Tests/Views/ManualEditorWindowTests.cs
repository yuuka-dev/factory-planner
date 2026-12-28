using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.App.Panels;
using YuukaDev.FactoryPlanner.App.State;
using YuukaDev.FactoryPlanner.App.Views;

namespace YuukaDev.FactoryPlanner.App.Tests;

/// <summary>手入力の箱の窓のテスト．<c>ShowDialog</c> は呼ばず，画面の外に出して確かめる．</summary>
public sealed class ManualEditorWindowTests
{
    private sealed record Screen(ManualEditorViewModel ViewModel, ManualEditorWindow Window, BindingErrorWatch Watch)
    {
        public void Flush() => ViewHost.Flush(Window);

        public List<string> Texts =>
            VisualTree.Descendants<TextBlock>(Window).Where(text => text.IsVisible).Select(text => text.Text).ToList();

        public List<string> FieldTexts => VisualTree.Descendants<TextBox>(Window).Select(box => box.Text).ToList();

        public Button Ok => VisualTree.Descendants<Button>(Window).Single(button => Equals(button.Content, "決定"));

        // 量の欄（行の製品ごと）
        public TextBox Amount(string productId) => VisualTree.Descendants<TextBox>(Window)
            .Single(box => box.DataContext is ManualRowViewModel row && row.ProductId == productId);
    }

    // 題「買う」，出口 [鉱石 60] の箱で出す
    private static void OnScreen(Action<Screen> body) => Sta.Run(() =>
    {
        Loc.Instance.Language = UiLanguage.Japanese;
        try
        {
            using var watch = new BindingErrorWatch();
            var state = new PlannerState(Loc.Instance);
            state.SetDataset(SampleData.Load());
            var (plan, id) = Plans.Manual(Plan.Empty, "買う", outputs: "Sample_Ore:60");
            var viewModel = new ManualEditorViewModel(state, (ManualNode)plan.FindNode(id)!);
            var window = new ManualEditorWindow(viewModel)
            {
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -32000,
                Top = -32000,
                ShowActivated = false,
                ShowInTaskbar = false,
            };
            window.Show();
            try
            {
                ViewHost.Flush(window);
                body(new Screen(viewModel, window, watch));
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            Loc.Instance.Language = UiLanguage.Japanese;
        }
    });

    // 題・行・見出しが出る．
    [Fact]
    public void Renders_WithoutBindingErrors()
    {
        OnScreen(screen =>
        {
            Assert.Empty(screen.Watch.Messages);
            Assert.Equal("手入力の箱", screen.Window.Title);
            var texts = screen.Texts;
            Assert.Contains("見本の鉱石", texts);
            Assert.Contains("入口（使う量）", texts);
            Assert.Contains("（行なし）", texts);
            Assert.Contains("買う", screen.FieldTexts);
            Assert.Contains("60", screen.FieldTexts);
            Assert.DoesNotContain("量は，0 以上の数で入れてください．", texts);
            Assert.True(screen.Ok.IsEnabled);
            WindowShot.Save((FrameworkElement)screen.Window.Content, "manual-editor");
        });
    }

    // 量が読めないと，「決定」は押せず，理由を出す．
    [Fact]
    public void InvalidAmount_DisablesOk_AndShowsMessage()
    {
        OnScreen(screen =>
        {
            var amount = screen.Amount("Sample_Ore");
            var normal = ((SolidColorBrush)amount.BorderBrush).Color;

            amount.Text = "abc";
            screen.Flush();

            Assert.False(screen.Ok.IsEnabled);
            Assert.Contains("量は，0 以上の数で入れてください．", screen.Texts);
            var warn = ((SolidColorBrush)screen.Window.FindResource("WarnBrush")).Color;
            Assert.Equal(warn, ((SolidColorBrush)amount.BorderBrush).Color);
            Assert.NotEqual(warn, normal);
        });
    }

    // 検索の欄で，製品を絞る．
    [Fact]
    public void Search_FiltersProducts()
    {
        OnScreen(screen =>
        {
            screen.Window.ProductSearch.Text = "鉱石";
            screen.Flush();

            var products = VisualTree.Descendants<Button>(screen.Window)
                .Where(button => button.DataContext is ProductChoice)
                .Select(button => ((ProductChoice)button.DataContext).ProductId)
                .Distinct()
                .ToList();
            Assert.Equal(["Sample_Ore"], products);
        });
    }

    // 量の欄にフォーカスが入ると全部を選ぶ（「0」の後ろに打って，10 倍の量にならないように）．
    [Fact]
    public void AmountField_SelectsAllOnFocus()
    {
        OnScreen(screen =>
        {
            var amount = screen.Amount("Sample_Ore");

            Assert.True(amount.Focus());

            Assert.Equal("60", amount.SelectedText);
        });
    }

    // 製品の検索の欄の Enter は処理済みにする（日本語入力の確定のあとの Enter で，窓が閉じないように）．
    [Fact]
    public void EnterInTheSearchBox_IsHandled()
    {
        OnScreen(screen =>
        {
            var search = screen.Window.ProductSearch;
            var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(search)!, 0, Key.Enter)
            {
                RoutedEvent = Keyboard.KeyDownEvent,
            };

            ThreadKeys.ReleaseAll();
            search.RaiseEvent(args);

            Assert.True(args.Handled);
        });
    }

    // Enter は，検索の欄では「決定」を押さず，量の欄ではこれまでどおり押す．
    [Theory]
    [InlineData("search", false)]
    [InlineData("amount", true)]
    public void EnterKey_PressesOk_OnlyOutsideTheSearchBox(string place, bool expected)
    {
        OnScreen(screen =>
        {
            var target = place == "search" ? screen.Window.ProductSearch : screen.Amount("Sample_Ore");
            Assert.True(target.Focus());
            var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(target)!, 0, Key.Enter)
            {
                RoutedEvent = Keyboard.KeyDownEvent,
            };
            var pressed = false;

            // 入力の仕組みを通す（IsDefault のボタンは，ここで押される）．このプロセスの中だけで，実際の入力には触らない
            ThreadKeys.ReleaseAll();
            try
            {
                InputManager.Current.ProcessInput(args);
            }
            catch (InvalidOperationException)
            {
                // 「決定」が押されると，ShowDialog で出していない窓では DialogResult を入れられず，例外になる
                pressed = true;
            }

            Assert.Equal(expected, pressed);
        });
    }

    // 行が多くても，窓をいちばん小さくしても，行の一覧と，製品の一覧（90 以上）と，「決定」が見える．
    [Fact]
    public void AtMinimumSize_ListsAndOkStayVisible()
    {
        OnScreen(screen =>
        {
            foreach (var product in screen.ViewModel.Products.Take(5))
            {
                screen.ViewModel.AddInputCommand.Execute(product);
                screen.ViewModel.AddOutputCommand.Execute(product);
            }

            screen.Window.Width = screen.Window.MinWidth;
            screen.Window.Height = screen.Window.MinHeight;
            screen.Flush();

            var root = (FrameworkElement)screen.Window.Content;
            double Top(FrameworkElement element) => element.TranslatePoint(new Point(0, 0), root).Y;
            var rows = VisualTree.Descendants<ScrollViewer>(screen.Window)
                .First(viewer => VisualTree.Descendants<TextBox>(viewer).Any(box => box.DataContext is ManualRowViewModel));
            var products = VisualTree.Descendants<ItemsControl>(screen.Window)
                .Single(list => list.ItemsSource is ImmutableArray<ProductChoice>);
            var ok = screen.Ok;

            WindowShot.Save(root, "manual-editor-min");
            Assert.True(rows.ActualHeight >= 60, $"行の一覧の高さ {rows.ActualHeight}");
            Assert.True(products.ActualHeight >= 90, $"製品の一覧の高さ {products.ActualHeight}");
            Assert.True(Top(products) + products.ActualHeight <= Top(ok),
                $"製品の一覧の下端 {Top(products) + products.ActualHeight}，「決定」の上端 {Top(ok)}");
            Assert.True(Top(ok) + ok.ActualHeight <= root.ActualHeight,
                $"「決定」の下端 {Top(ok) + ok.ActualHeight}，窓の中身の高さ {root.ActualHeight}");
        });
    }

    // 行が少ないときは，行の下に空きを作らずに検索の欄が続く．行を足して消しても，空きが残らない．
    [Fact]
    public void FewRows_LeaveNoGapAboveTheSearch()
    {
        OnScreen(screen =>
        {
            var root = (FrameworkElement)screen.Window.Content;
            double Gap()
            {
                // 行の一覧の中で，いちばん下に見えている文字の下端から，検索の欄の上端まで
                var bottom = VisualTree.Descendants<TextBlock>(screen.Window.RowsContent).Where(text => text.IsVisible)
                    .Max(text => text.TranslatePoint(new Point(0, text.ActualHeight), root).Y);
                return screen.Window.ProductSearch.TranslatePoint(new Point(0, 0), root).Y - bottom;
            }

            Assert.InRange(Gap(), 0, 40);

            foreach (var product in screen.ViewModel.Products.Take(5))
            {
                screen.ViewModel.AddInputCommand.Execute(product);
            }

            screen.Flush();
            foreach (var row in screen.ViewModel.Inputs.ToList())
            {
                screen.ViewModel.RemoveCommand.Execute(row);
            }

            screen.Flush();

            Assert.InRange(Gap(), 0, 40);
        });
    }

    // 「入口に足す」で行が増え，「消す」で消える．
    [Fact]
    public void AddAndRemoveRows()
    {
        OnScreen(screen =>
        {
            screen.Window.ProductSearch.Text = "燃料";
            screen.Flush();
            var add = VisualTree.Descendants<Button>(screen.Window).Single(button => Equals(button.Content, "入口に足す"));

            add.Command.Execute(add.CommandParameter);
            screen.Flush();

            Assert.Equal("Sample_Fuel", Assert.Single(screen.ViewModel.Inputs).ProductId);
            Assert.Equal("0", screen.Amount("Sample_Fuel").Text);
            var remove = VisualTree.Descendants<Button>(screen.Window)
                .Single(button => button.DataContext is ManualRowViewModel { ProductId: "Sample_Fuel" });

            remove.Command.Execute(remove.CommandParameter);

            Assert.Empty(screen.ViewModel.Inputs);
        });
    }
}
