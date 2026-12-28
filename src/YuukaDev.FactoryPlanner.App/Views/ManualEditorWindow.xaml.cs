using System.Windows;
using System.Windows.Input;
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

        // 製品の検索の欄の Enter では「決定」にしない（日本語入力の確定のあと，もう一度 Enter を押して窓が閉じないように）
        ProductSearch.KeyDown += (_, e) => e.Handled |= e.Key == Key.Enter;
    }

    private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;
}
