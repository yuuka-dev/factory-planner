using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;

namespace YuukaDev.FactoryPlanner.App.Views;

/// <summary>ラインの結果の部品．<c>DataContext</c> は <c>ChainResultViewModel</c>．</summary>
public partial class ChainResultView : UserControl
{
    /// <summary>画面を作る．</summary>
    public ChainResultView() => InitializeComponent();

    // 工程を選ぶ欄で選んだものを，計画へ渡す．渡すと，行は作り直される（この欄も無くなる）．
    // 結び付けに任せると，欄が選択を書き換えている途中で渡るので，その間に同じ欄の選択がもう一度変わり，
    // WPF が例外を投げる（マウスで項目を押したとき）．そこで，欄が選び終えたあと（SelectionChanged）に渡す．
    private void OnChoiceSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, sender) && sender is ComboBox combo
            && combo.GetBindingExpression(Selector.SelectedItemProperty) is { Status: BindingStatus.Active } binding)
        {
            binding.UpdateSource();
        }
    }
}
