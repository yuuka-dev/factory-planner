using System.Windows;
using YuukaDev.FactoryPlanner.App.Panels;

namespace YuukaDev.FactoryPlanner.App.Views;

/// <summary>手入力の箱の中身を変える窓．「決定」で <c>DialogResult</c> が true になる．</summary>
public partial class ManualEditorWindow : Window
{
    /// <summary>窓を作る．</summary>
    internal ManualEditorWindow(ManualEditorViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;
}
