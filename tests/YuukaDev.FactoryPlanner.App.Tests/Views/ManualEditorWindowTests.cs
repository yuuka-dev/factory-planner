using System.Windows.Controls;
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
