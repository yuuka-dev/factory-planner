using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace YuukaDev.FactoryPlanner.App.Views;

/// <summary>
/// TextBox を「Enter で確定，Esc で取り消し」にする．
/// Enter は，結び付けを確定してから CommitCommand を実行し，フォーカスを上の部品へ移す．
/// Esc は RevertCommand を実行して，同じく移す．
/// フォーカスが外れたときも確定する（Enter で確定した直後と，Esc で取り消した直後を除く）．
/// </summary>
public static class TextBoxCommit
{
    /// <summary>Enter と，フォーカスが外れたときに実行する命令．</summary>
    public static readonly DependencyProperty CommitCommandProperty = DependencyProperty.RegisterAttached(
        "CommitCommand", typeof(ICommand), typeof(TextBoxCommit), new PropertyMetadata(null, OnCommandChanged));

    /// <summary>Esc で実行する命令．</summary>
    public static readonly DependencyProperty RevertCommandProperty = DependencyProperty.RegisterAttached(
        "RevertCommand", typeof(ICommand), typeof(TextBoxCommit), new PropertyMetadata(null, OnCommandChanged));

    /// <summary>フォーカスが入ったら全部を選ぶか．</summary>
    public static readonly DependencyProperty SelectAllOnFocusProperty = DependencyProperty.RegisterAttached(
        "SelectAllOnFocus", typeof(bool), typeof(TextBoxCommit), new PropertyMetadata(false, OnSelectAllChanged));

    /// <summary>
    /// 指定の欄の値を自分で使う部品（上下のボタン）に付ける．その欄に打ちかけたまま押しても，欄の外を押した扱いにしない
    /// （先に確定すると，1 回の操作で履歴が 2 つになる）．
    /// 欄にフォーカスがあるまま，中のボタンを押したら，新しい値の全部を選び直す（続けて打つと，置き換わる）．
    /// </summary>
    public static readonly DependencyProperty CompanionOfProperty = DependencyProperty.RegisterAttached(
        "CompanionOf", typeof(TextBox), typeof(TextBoxCommit), new PropertyMetadata(null, OnCompanionOfChanged));

    // 次にフォーカスが外れたときは確定しない（Enter で確定した直後と，Esc で取り消した直後）
    private static readonly DependencyProperty SkipNextCommitProperty = DependencyProperty.RegisterAttached(
        "SkipNextCommit", typeof(bool), typeof(TextBoxCommit), new PropertyMetadata(false));

    /// <summary><see cref="CommitCommandProperty"/> を読む．</summary>
    public static ICommand? GetCommitCommand(TextBox box) => (ICommand?)box.GetValue(CommitCommandProperty);

    /// <summary><see cref="CommitCommandProperty"/> を書く．</summary>
    public static void SetCommitCommand(TextBox box, ICommand? value) => box.SetValue(CommitCommandProperty, value);

    /// <summary><see cref="RevertCommandProperty"/> を読む．</summary>
    public static ICommand? GetRevertCommand(TextBox box) => (ICommand?)box.GetValue(RevertCommandProperty);

    /// <summary><see cref="RevertCommandProperty"/> を書く．</summary>
    public static void SetRevertCommand(TextBox box, ICommand? value) => box.SetValue(RevertCommandProperty, value);

    /// <summary><see cref="SelectAllOnFocusProperty"/> を読む．</summary>
    public static bool GetSelectAllOnFocus(TextBox box) => (bool)box.GetValue(SelectAllOnFocusProperty);

    /// <summary><see cref="SelectAllOnFocusProperty"/> を書く．</summary>
    public static void SetSelectAllOnFocus(TextBox box, bool value) => box.SetValue(SelectAllOnFocusProperty, value);

    /// <summary><see cref="CompanionOfProperty"/> を読む．</summary>
    public static TextBox? GetCompanionOf(DependencyObject part) => (TextBox?)part.GetValue(CompanionOfProperty);

    /// <summary><see cref="CompanionOfProperty"/> を書く．</summary>
    public static void SetCompanionOf(DependencyObject part, TextBox? value) => part.SetValue(CompanionOfProperty, value);

    /// <summary>押した所（<paramref name="source"/>）が，<paramref name="box"/> の値を使う部品の中か．</summary>
    public static bool IsInCompanion(DependencyObject? source, TextBox box)
    {
        for (var node = source; node is not null; node = VisualParent(node) ?? LogicalTreeHelper.GetParent(node))
        {
            if (ReferenceEquals(GetCompanionOf(node), box))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 欄に打ちかけがあれば，確定する（フォーカスはそのまま．ファイルの操作や，窓を閉じる前に呼ぶ）．
    /// null と，確定の命令の無い欄では，何もしない．
    /// </summary>
    public static void CommitPending(TextBox? box)
    {
        if (box is not null)
        {
            Commit(box);
        }
    }

    /// <summary>
    /// 欄を確定して，Enter のときと同じく上の部品へフォーカスを移す（欄の外を押したときに呼ぶ）．
    /// 確定の命令の無い欄では，何もしない．
    /// </summary>
    public static void CommitAndLeave(TextBox box)
    {
        if (GetCommitCommand(box) is not null)
        {
            Commit(box);
            Leave(box);
        }
    }

    private static void OnCompanionOfChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement part)
        {
            return;
        }

        // 同じ部品に 2 度付けない
        part.RemoveHandler(ButtonBase.ClickEvent, (RoutedEventHandler)OnCompanionClick);
        if (e.NewValue is not null)
        {
            part.AddHandler(ButtonBase.ClickEvent, (RoutedEventHandler)OnCompanionClick);
        }
    }

    // ボタンの Click は，命令を実行する前に起きる．欄の文字が替わると選択が外れるので，替わったあとで選び直す．
    // 欄にフォーカスが無ければ，何もしない
    private static void OnCompanionClick(object sender, RoutedEventArgs e)
    {
        if (GetCompanionOf((DependencyObject)sender) is { } box)
        {
            box.Dispatcher.BeginInvoke(() =>
            {
                if (box.IsKeyboardFocused)
                {
                    box.SelectAll();
                }
            });
        }
    }

    private static void OnCommandChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBox box)
        {
            return;
        }

        // 同じ欄に 2 度付けない
        box.KeyDown -= OnKeyDown;
        box.KeyDown += OnKeyDown;
        box.LostFocus -= OnLostFocus;
        box.LostFocus += OnLostFocus;
        box.LostKeyboardFocus -= OnLostKeyboardFocus;
        box.LostKeyboardFocus += OnLostKeyboardFocus;
        box.TextChanged -= OnTextChanged;
        box.TextChanged += OnTextChanged;
    }

    private static void OnKeyDown(object sender, KeyEventArgs e)
    {
        var box = (TextBox)sender;
        if (e.Key == Key.Enter && GetCommitCommand(box) is not null)
        {
            Commit(box);
        }
        else if (e.Key == Key.Escape && GetRevertCommand(box) is { } revert)
        {
            Execute(revert);
        }
        else
        {
            return;
        }

        Leave(box);
        e.Handled = true;
    }

    // 上の部品へフォーカスを移す．移ってフォーカスが外れても，もう一度は確定しない
    // （印は，命令が欄の文字を書き直したあとに立てる）
    private static void Leave(TextBox box)
    {
        box.SetValue(SkipNextCommitProperty, true);
        MoveFocusUp(box);
    }

    private static void OnLostFocus(object sender, RoutedEventArgs e)
    {
        var box = (TextBox)sender;
        if (!TakeSkip(box))
        {
            Commit(box);
        }
    }

    // メニューは別のフォーカスの範囲なので，そこへ移っても LostFocus が起きない．上のメニューを押したときも確定する
    // （欄の右クリックのメニュー（切り取り・貼り付け）は除く）．
    private static void OnLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        var box = (TextBox)sender;
        if (e.NewFocus is DependencyObject target && IsOtherMenu(target, box) && !TakeSkip(box))
        {
            Commit(box);
        }
    }

    // 打ち直したら，次にフォーカスが外れたときは確定する
    private static void OnTextChanged(object sender, TextChangedEventArgs e) =>
        ((TextBox)sender).SetValue(SkipNextCommitProperty, false);

    private static bool TakeSkip(TextBox box)
    {
        var skip = (bool)box.GetValue(SkipNextCommitProperty);
        box.SetValue(SkipNextCommitProperty, false);
        return skip;
    }

    private static void Commit(TextBox box)
    {
        if (GetCommitCommand(box) is { } command)
        {
            box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
            Execute(command);
        }
    }

    private static void Execute(ICommand command)
    {
        if (command.CanExecute(null))
        {
            command.Execute(null);
        }
    }

    // 上へたどって，最初に見つかったフォーカスできる部品へ移す
    private static void MoveFocusUp(DependencyObject from)
    {
        for (var parent = VisualTreeHelper.GetParent(from); parent is not null; parent = VisualTreeHelper.GetParent(parent))
        {
            if (parent is UIElement { Focusable: true, IsEnabled: true, IsVisible: true } element && element.Focus())
            {
                return;
            }
        }
    }

    private static bool IsOtherMenu(DependencyObject focused, TextBox box)
    {
        for (var node = focused; node is not null; node = LogicalTreeHelper.GetParent(node) ?? VisualParent(node))
        {
            switch (node)
            {
                case ContextMenu menu:
                    return !ReferenceEquals(menu.PlacementTarget, box);
                case Menu:
                    return true;
            }
        }

        return false;
    }

    private static DependencyObject? VisualParent(DependencyObject node) =>
        node is Visual ? VisualTreeHelper.GetParent(node) : null;

    private static void OnSelectAllChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBox box)
        {
            return;
        }

        box.GotKeyboardFocus -= SelectAll;
        box.PreviewMouseLeftButtonDown -= FocusOnPress;
        if ((bool)e.NewValue)
        {
            box.GotKeyboardFocus += SelectAll;
            box.PreviewMouseLeftButtonDown += FocusOnPress;
        }
    }

    private static void SelectAll(object sender, KeyboardFocusChangedEventArgs e) => ((TextBox)sender).SelectAll();

    // マウスで押して入ると，全部を選んだあとに，押した位置へ選び直される．フォーカスだけ先に入れて，押した操作は止める
    private static void FocusOnPress(object sender, MouseButtonEventArgs e)
    {
        var box = (TextBox)sender;
        if (!box.IsKeyboardFocusWithin && box.Focus())
        {
            e.Handled = true;
        }
    }
}
