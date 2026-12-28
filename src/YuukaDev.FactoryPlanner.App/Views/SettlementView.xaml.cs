using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace YuukaDev.FactoryPlanner.App.Views;

/// <summary>中央の「集落」のページ．<c>DataContext</c> は <c>SettlementViewModel</c>．</summary>
public partial class SettlementView : UserControl
{
    /// <summary>画面を作る．</summary>
    public SettlementView()
    {
        InitializeComponent();
        PreviewMouseWheel += OnPreviewMouseWheel;
    }

    // 閉じた選ぶ欄は，フォーカスがあると，車輪で選択が変わる．ページを送るつもりで計画を変えないように，車輪はページに回す
    private void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        for (var node = e.OriginalSource as DependencyObject; node is Visual; node = VisualTreeHelper.GetParent(node))
        {
            if (node is ComboBox { IsDropDownOpen: false })
            {
                e.Handled = true;
                Page.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent });
                return;
            }
        }
    }
}
