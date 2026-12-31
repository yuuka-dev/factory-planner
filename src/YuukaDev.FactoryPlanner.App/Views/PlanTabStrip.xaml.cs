using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using YuukaDev.FactoryPlanner.App.Shell;

namespace YuukaDev.FactoryPlanner.App.Views;

/// <summary>計画のタブの帯．<c>DataContext</c> は <c>PlanTabsViewModel</c>．</summary>
public partial class PlanTabStrip : UserControl
{
    // 車輪の 1 刻みで送る幅
    private const double WheelStep = 48;

    /// <summary>画面を作る．</summary>
    public PlanTabStrip()
    {
        InitializeComponent();
        Scroller.PreviewMouseWheel += OnWheel;

        // タブの側の XAML で Checked を配線すると，作る途中の結び付けで付く印に間に合わないので，上で受ける
        TabList.AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler(OnTabChecked));
    }

    // 縦の車輪で，横に送る
    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        Scroller.ScrollToHorizontalOffset(Scroller.HorizontalOffset - (e.Delta * WheelStep / Mouse.MouseWheelDeltaForOneLine));
        e.Handled = true;
    }

    // 選んだタブは，見える所へ送る（Ctrl+Tab や，足したとき）．並べる前に呼ばれることがあるので，並べたあとで
    private void OnTabChecked(object sender, RoutedEventArgs e) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(((FrameworkElement)e.OriginalSource).BringIntoView));

    // タブのダブルクリックで打ち直し始める（× の上は除く）．入力欄はタブの外に置いてあるので，欄の中のダブルクリックはここに来ない．
    // MouseDoubleClick は，押した所（× かどうか）が分からないので使わない
    private void OnTabPress(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount != 2 || IsInButton(e.OriginalSource as DependencyObject, (DependencyObject)sender)
            || sender is not FrameworkElement { DataContext: PlanTabItem item })
        {
            return;
        }

        item.BeginRenameCommand.Execute(null);

        // 隠れたタブに，このあと押した扱い（フォーカスと捕捉）をさせない
        e.Handled = true;
    }

    // 押した所が，タブの中の別のボタン（×）の中か
    private static bool IsInButton(DependencyObject? node, DependencyObject tab)
    {
        for (; node is Visual && !ReferenceEquals(node, tab); node = VisualTreeHelper.GetParent(node))
        {
            if (node is ButtonBase)
            {
                return true;
            }
        }

        return false;
    }

    // 欄が出たら，フォーカスを入れる（全部を選ぶのは TextBoxCommit）．
    // 右クリックのメニューから始めたときは，メニューが閉じてフォーカスを戻したあとになるように，あとで
    private void OnNameBoxVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && sender is TextBox box)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                box.Focus();
                box.BringIntoView();
            });
        }
    }
}
