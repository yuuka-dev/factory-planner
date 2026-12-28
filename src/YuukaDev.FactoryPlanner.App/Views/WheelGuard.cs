using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace YuukaDev.FactoryPlanner.App.Views;

/// <summary>
/// 閉じた選ぶ欄は，フォーカスがあると，車輪で選択が変わる．ページを送るつもりで計画を変えないように，車輪はページに回す．
/// </summary>
internal static class WheelGuard
{
    /// <summary><paramref name="root"/> の中の閉じた選ぶ欄の上の車輪を，<paramref name="page"/> に回す．</summary>
    public static void Attach(UIElement root, UIElement page) => root.PreviewMouseWheel += (_, e) =>
    {
        for (var node = e.OriginalSource as DependencyObject; node is Visual; node = VisualTreeHelper.GetParent(node))
        {
            if (node is ComboBox { IsDropDownOpen: false })
            {
                e.Handled = true;
                page.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
                {
                    RoutedEvent = UIElement.MouseWheelEvent,
                });
                return;
            }
        }
    };
}
