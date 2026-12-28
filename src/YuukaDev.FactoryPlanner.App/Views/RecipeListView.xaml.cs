using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace YuukaDev.FactoryPlanner.App.Views;

/// <summary>左の欄（レシピ・素材・建物の一覧）．<c>DataContext</c> は <c>RecipeListViewModel</c>．</summary>
public partial class RecipeListView : UserControl
{
    // ダブルクリックの 1 回目に押したボタン（ボタンの外なら null）
    private Button? _firstPress;

    /// <summary>画面を作る．</summary>
    public RecipeListView() => InitializeComponent();

    /// <summary>
    /// ダブルクリックの 2 回目が，1 回目とは別のボタンに当たるときは，押さない．
    /// 1 回目で一覧が入れ替わると（素材や建物の行を開く，絞り込みをやめる），同じ場所に別のボタンが来る．
    /// そのまま通すと，押すつもりの無いレシピの行が押されて，箱が足される．
    /// 同じボタンのダブルクリックと，ボタンでないもの（検索の欄，タブ，チェック，スクロールバー）は，そのまま通す．
    /// </summary>
    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonDown(e);

        var button = FindButton(e.OriginalSource as DependencyObject);
        if (e.ClickCount <= 1)
        {
            _firstPress = button;
        }
        else if (button is not null && !ReferenceEquals(button, _firstPress))
        {
            e.Handled = true;
        }
    }

    // 押した所を含む Button（タブの RadioButton やスクロールバーの RepeatButton は，Button ではないので入らない）．無ければ null
    private static Button? FindButton(DependencyObject? node)
    {
        for (; node is not null; node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
        {
            if (node is Button button)
            {
                return button;
            }
        }

        return null;
    }
}
