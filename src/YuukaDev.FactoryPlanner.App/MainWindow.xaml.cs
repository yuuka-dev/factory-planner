using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using YuukaDev.FactoryPlanner.App.Services;
using YuukaDev.FactoryPlanner.App.Shell;
using YuukaDev.FactoryPlanner.App.Views;

namespace YuukaDev.FactoryPlanner.App;

/// <summary>アプリの窓（上の帯，タブの帯，左の一覧，中央の編集面，右の収支，下の知らせ）．</summary>
public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;

    /// <summary>窓を作る．</summary>
    internal MainWindow(MainViewModel viewModel)
    {
        // 題やキーの結び付けは，XAML を読むときに裏側があれば，すぐに当たる
        _viewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();

        // タブを切り替える前に，打ちかけを前のタブへ確定する（タブの名前の欄も，同じ道で確定する）
        viewModel.PlanTabs.Switching += CommitTypedCount;
    }

    /// <summary>覚えた位置と大きさを当てる（出す前に呼ぶ）．画面の外なら，画面の中央の既定のまま．</summary>
    /// <param name="saved">覚えたもの．無ければ null．</param>
    /// <param name="screen">全部のモニターを合わせた四角．</param>
    internal void ApplyPlacement(WindowPlacement? saved, Rect screen)
    {
        if (saved?.FitTo(screen) is not { } placement)
        {
            return;
        }

        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = placement.Left;
        Top = placement.Top;
        Width = placement.Width;
        Height = placement.Height;
        if (placement.IsMaximized)
        {
            WindowState = WindowState.Maximized;
        }
    }

    /// <summary>いまの位置と大きさ（最大化・最小化していれば，元に戻したときのもの）．</summary>
    internal WindowPlacement CurrentPlacement()
    {
        // ふつうの状態では，Left・Top がそのまま画面の座標．RestoreBounds は作業領域の座標からの換算が要り，
        // 窓がどのモニターにも無いと換算されない（タスクバーが左か上にあると，その幅だけずれる）ので，使わない
        var bounds = WindowState == WindowState.Normal ? Rect.Empty : RestoreBounds;
        var (left, top, width, height) = bounds.IsEmpty
            ? (Left, Top, Width, Height)
            : (bounds.Left, bounds.Top, bounds.Width, bounds.Height);
        return new WindowPlacement(left, top, width, height, WindowState == WindowState.Maximized);
    }

    /// <summary>打ちかけの台数を確定してから，計画に未保存の変更があるかを返す（Windows の終了の前に聞く）．</summary>
    internal bool HasUnsavedChanges()
    {
        CommitTypedCount();
        return _viewModel.State.History.IsDirty;
    }

    /// <inheritdoc />
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        // ゲームからの取り込みは，窓を出している間だけ見張る
        _viewModel.WatchImports();
    }

    /// <inheritdoc />
    protected override void OnClosed(EventArgs e)
    {
        _viewModel.StopWatchingImports();
        base.OnClosed(e);
    }

    /// <inheritdoc />
    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        _viewModel.OnActivated();
    }

    /// <inheritdoc />
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        // 打ちかけの台数は，ファイルの操作の前に確定する（そのままだと，古い台数のまま保存・破棄される）
        if (e.KeyboardDevice.Modifiers.HasFlag(ModifierKeys.Control) && e.Key is Key.S or Key.O or Key.N)
        {
            TextBoxCommit.CommitPending(e.OriginalSource as TextBox);
        }

        // Ctrl+Tab と Ctrl+Shift+Tab は，編集面（Nodify）が箱の中の移動に使って処理済みにするので，
        // 箱や台数の欄にいると窓の割り当てまで届かない．先にここで受ける（どのキーで何をするかは，XAML の割り当てのまま）
        if (e.Key == Key.Tab && InputBindings.OfType<KeyBinding>().FirstOrDefault(binding =>
                binding.Key == Key.Tab && binding.Modifiers == e.KeyboardDevice.Modifiers) is { } tab)
        {
            tab.Command.Execute(null);
            e.Handled = true;
        }

        base.OnPreviewKeyDown(e);
    }

    /// <inheritdoc />
    protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseDown(e);

        // 収支の文字や下の知らせのようなフォーカスを取らない所を押しても，打ちかけの台数を確定する
        // （確定の命令の無い欄には，何もしない．その欄の上下のボタンは，外に数えない）
        if (Keyboard.FocusedElement is TextBox box && IsElsewhere(e.OriginalSource as DependencyObject, box)
            && !TextBoxCommit.IsInCompanion(e.OriginalSource as DependencyObject, box))
        {
            TextBoxCommit.CommitAndLeave(box);
        }
    }

    /// <inheritdoc />
    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel)
        {
            return;
        }

        // 打ちかけの台数を確定してから，未保存かを見る
        CommitTypedCount();
        if (!_viewModel.CanClose())
        {
            e.Cancel = true;
            return;
        }

        _viewModel.SaveSettings(CurrentPlacement());
    }

    // 打ちかけの欄を確定する（台数に限らず，確定の命令のある欄）．別のアプリへ移ったあとはキーボードのフォーカスが無いので，
    // 窓の中のフォーカス（移る前のもの）で見る
    private void CommitTypedCount() =>
        TextBoxCommit.CommitPending(FocusManager.GetFocusedElement(this) as TextBox);

    // 押した所が，この窓の見た目の木の中で，欄・編集面・メニューの外か（編集面の中は編集面が，メニューは欄の側が受け持つ．
    // ポップアップと欄の右クリックのメニューは，見た目の木が窓につながらない）
    private bool IsElsewhere(DependencyObject? node, TextBox box)
    {
        for (; node is not null; node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
        {
            if (ReferenceEquals(node, this))
            {
                return true;
            }

            // ContextMenu は，窓のプロパティと同じ名前なので，型は名前空間から書く
            if (ReferenceEquals(node, box) || node is EditorView or Menu or System.Windows.Controls.ContextMenu)
            {
                return false;
            }
        }

        return false;
    }

    // 裏側が受け付けなかった選択は，一覧に残るので，裏側の値に戻す（選択の処理の中では書き換えられないので，あとで）
    private void OnDatasetSelectionChanged(object sender, SelectionChangedEventArgs e) =>
        Dispatcher.BeginInvoke(() =>
        {
            if (!ReferenceEquals(DatasetList.SelectedItem, _viewModel.SelectedDataset))
            {
                DatasetList.SelectedItem = _viewModel.SelectedDataset;
            }
        });

    private void OnRecentFileClick(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: RecentFileItem item })
        {
            _viewModel.OpenRecentCommand.Execute(item);
        }
    }
}
