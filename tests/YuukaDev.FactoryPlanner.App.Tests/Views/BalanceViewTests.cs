using System.Windows.Controls;
using System.Windows.Media;
using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.App.Panels;
using YuukaDev.FactoryPlanner.App.State;
using YuukaDev.FactoryPlanner.App.Views;

namespace YuukaDev.FactoryPlanner.App.Tests;

/// <summary>右の収支の画面のテスト．幅は窓の中と同じ 266．</summary>
public sealed class BalanceViewTests
{
    private static void OnScreen(Plan plan, Action<BalanceView, BindingErrorWatch> body) => Sta.Run(() =>
    {
        Loc.Instance.Language = UiLanguage.Japanese;
        try
        {
            using var watch = new BindingErrorWatch();
            var state = new PlannerState(Loc.Instance);
            state.SetDataset(SampleData.Load());
            state.Apply(plan);
            var view = new BalanceView { DataContext = new BalanceViewModel(state) };
            using var host = new ViewHost(view, 266, 640);
            body(view, watch);
        }
        finally
        {
            Loc.Instance.Language = UiLanguage.Japanese;
        }
    });

    // 量の桁が増えて 1 行に入らないときは，内訳を下の行へ折り返す（名前を「…」にしない）．
    [Fact]
    public void LongNote_WrapsBelowTheName()
    {
        var plan = ViewPlans.P();
        var big = PlanEdits.SetCount(plan.Plan, plan.Smelter, 123456);
        OnScreen(big, (view, watch) =>
        {
            Assert.Empty(watch.Messages);
            WindowShot.Save(view, "right-long-note");
            // 内訳（作る・使う）のいちばん長い行
            var note = Texts(view).Where(text => text.Text.Contains("作る", StringComparison.Ordinal))
                .MaxBy(text => text.Text.Length)!;
            var name = Texts((DependencyObject)note.Parent).Single(text => !ReferenceEquals(text, note));
            var nameTop = name.TranslatePoint(default, view).Y;
            var noteTop = note.TranslatePoint(default, view).Y;
            Assert.True(noteTop > nameTop + 8, $"{noteTop} > {nameTop}");
            Assert.True(name.ActualWidth >= VisualTree.FullWidth(name) - 0.5, $"{name.ActualWidth} < {VisualTree.FullWidth(name)}");
        });
    }

    // 計画 P の収支が出る．
    [Fact]
    public void PlanP_Renders()
    {
        OnScreen(ViewPlans.P().Plan, (view, watch) =>
        {
            Assert.Empty(watch.Messages);
            var texts = Texts(view).Select(text => text.Text).ToList();
            foreach (var expected in new[]
                     {
                         "収支", "月あたり・全台フル稼働の前提", "不足", "−18", "作る 30・使う 48", "外から要る", "手入力の箱から",
                         "余る・できる", "+48", "捨てる", "余力 21", "7 台", "20 人", "160 kW",
                     })
            {
                Assert.Contains(expected, texts);
            }
        });
    }

    // 量の色は，欄の種類ごと．数字は右にそろう．
    [Fact]
    public void Values_AreColouredAndRightAligned()
    {
        OnScreen(ViewPlans.P().Plan, (view, _) =>
        {
            Color Brush(string key) => ((SolidColorBrush)view.FindResource(key)).Color;
            var texts = Texts(view);

            foreach (var (value, key) in new[] { ("−18", "WarnBrush"), ("30", "AccentBrush"), ("+48", "OkBrush"), ("24", "DumpBrush") })
            {
                var text = texts.First(found => found.Text == value);
                Assert.Equal(Brush(key), ((SolidColorBrush)text.Foreground).Color);
            }

            var rights = new[] { "−18", "+48", "24", "7 台", "160 kW" }
                .Select(value => texts.First(found => found.Text == value))
                .Select(text => text.TranslatePoint(new Point(text.ActualWidth, 0), view).X)
                .ToList();
            Assert.All(rights, right => Assert.Equal(rights[0], right, 1.0));
        });
    }

    // 箱が無ければ，案内の文と，0 の合計を出す．
    [Fact]
    public void Empty_ShowsHint_AndTotals()
    {
        OnScreen(Plan.Empty, (view, watch) =>
        {
            var texts = Texts(view).Select(text => text.Text).ToList();

            Assert.Contains("箱を足すと，ここに収支が出ます．", texts);
            Assert.Contains("0 台", texts);
            Assert.Empty(watch.Messages);
        });
    }

    // 建設コストの欄は，出すものがあるときだけ見える．
    [Fact]
    public void BuildCost_Renders_OnlyWhenPresent()
    {
        OnScreen(ViewPlans.P().Plan, (view, watch) =>
        {
            Assert.True(view.BuildCostSection.IsVisible);
            Assert.Contains("建設コスト", Texts(view).Select(text => text.Text));

            // 行の名前と個数が出て，不明の注記は出ない
            var balance = (BalanceViewModel)view.DataContext;
            var shown = Texts(view.BuildCostSection).Select(text => text.Text).ToList();
            Assert.NotEmpty(balance.BuildCostRows);
            Assert.All(balance.BuildCostRows, row =>
            {
                Assert.Contains(row.Name, shown);
                Assert.Contains(row.QuantityText, shown);
            });
            Assert.DoesNotContain(shown, text => text.Contains("不明"));
            Assert.Empty(watch.Messages);
            WindowShot.Save(view, "right-buildcost");
        });
        var (mixer, _) = Plans.Machine(ViewPlans.P().Plan, "SampleMixer", "SampleMixGel", count: 3);
        OnScreen(mixer, (view, watch) =>
        {
            // コストの分からない機械が 3 台あれば，注記が出る
            var shown = Texts(view.BuildCostSection).Select(text => text.Text).ToList();
            Assert.Contains(shown, text => text.StartsWith("3 台はコストが不明", StringComparison.Ordinal));
            Assert.Empty(watch.Messages);
            WindowShot.Save(view, "right-buildcost-unknown");
        });
        OnScreen(Plan.Empty, (view, _) => Assert.False(view.BuildCostSection.IsVisible));
    }

    private static List<TextBlock> Texts(DependencyObject root) =>
        VisualTree.Descendants<TextBlock>(root).Where(text => text.IsVisible).ToList();
}
