using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace YuukaDev.FactoryPlanner.App.Views;

/// <summary>
/// 一覧のスクロールを，行が差し替わったときに先頭へ戻す．
/// 戻さないと前の位置が残り，新しい行の先頭が隠れる（素材を開いたときの「作るレシピ」や，検索の結果の先頭）．
/// </summary>
public static class ListScroll
{
    /// <summary>この値が変わったら，一覧を先頭に戻す．一覧の行（<c>ItemsSource</c>）を結んでおく．</summary>
    public static readonly DependencyProperty ResetKeyProperty = DependencyProperty.RegisterAttached(
        "ResetKey", typeof(object), typeof(ListScroll), new PropertyMetadata(null, OnResetKeyChanged));

    /// <summary><see cref="ResetKeyProperty"/> を読む．</summary>
    public static object? GetResetKey(DependencyObject element) => element.GetValue(ResetKeyProperty);

    /// <summary><see cref="ResetKeyProperty"/> を入れる．</summary>
    public static void SetResetKey(DependencyObject element, object? value) => element.SetValue(ResetKeyProperty, value);

    private static void OnResetKeyChanged(DependencyObject element, DependencyPropertyChangedEventArgs e) =>
        FindScrollViewer(element)?.ScrollToTop();

    // 部品の中の最初の ScrollViewer．テンプレートがまだ作られていなければ null（そのときの位置は先頭なので，何もしなくてよい）
    private static ScrollViewer? FindScrollViewer(DependencyObject element)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(element); index++)
        {
            var child = VisualTreeHelper.GetChild(element, index);
            if ((child as ScrollViewer ?? FindScrollViewer(child)) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
