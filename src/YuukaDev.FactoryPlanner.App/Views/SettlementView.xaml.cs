using System.Windows.Controls;

namespace YuukaDev.FactoryPlanner.App.Views;

/// <summary>中央の「集落」のページ．<c>DataContext</c> は <c>SettlementViewModel</c>．</summary>
public partial class SettlementView : UserControl
{
    /// <summary>画面を作る．</summary>
    public SettlementView()
    {
        InitializeComponent();
        WheelGuard.Attach(this, Page);
    }
}
