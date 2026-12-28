using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using YuukaDev.FactoryPlanner.App.Panels;

namespace YuukaDev.FactoryPlanner.App.Views;

/// <summary>中央の「ライン」のページ．<c>DataContext</c> は <c>ChainViewModel</c>．</summary>
public partial class ChainView : UserControl
{
    /// <summary>画面を作る．</summary>
    public ChainView()
    {
        InitializeComponent();
        WheelGuard.Attach(this, Page);
        SearchBox.PreviewKeyDown += OnSearchKeyDown;
        Picker.IsKeyboardFocusWithinChanged += OnPickerFocusChanged;
    }

    private ChainViewModel? ViewModel => DataContext as ChainViewModel;

    // Enter で選んで足す．Esc で閉じる．↓ で一覧へ移る
    private void OnSearchKeyDown(object sender, KeyEventArgs e)
    {
        if (ViewModel is not { } chain)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Enter:
                chain.SubmitCommand.Execute(null);
                break;
            case Key.Escape:
                chain.IsPickerOpen = false;
                break;
            case Key.Down:
                chain.IsPickerOpen = true;
                UpdateLayout();
                Matches.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void OnPickerFocusChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is false && ViewModel is { } chain)
        {
            chain.IsPickerOpen = false;
        }
    }

    // 選ぶと一覧が閉じて，押したボタンが消える．続けて Enter で足せるように，探す欄へ戻る
    private void OnMatchClick(object sender, RoutedEventArgs e) => SearchBox.Focus();
}
