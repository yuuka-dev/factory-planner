using System.Windows.Controls;

namespace YuukaDev.FactoryPlanner.App.Views;

/// <summary>使えるデータが無いときの案内．<c>DataContext</c> は <c>MainViewModel</c>．</summary>
public partial class EmptyStateView : UserControl
{
    /// <summary>画面を作る．</summary>
    public EmptyStateView() => InitializeComponent();
}
