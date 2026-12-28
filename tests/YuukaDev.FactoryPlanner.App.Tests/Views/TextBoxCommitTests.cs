using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using YuukaDev.FactoryPlanner.App.Views;

namespace YuukaDev.FactoryPlanner.App.Tests;

/// <summary>「Enter で確定，Esc で取り消し」の添付プロパティのテスト．</summary>
public sealed class TextBoxCommitTests
{
    /// <summary>欄を結び付ける先．</summary>
    public sealed class Holder
    {
        public string Value { get; set; } = "1";
    }

    // 画面の外の窓に，フォーカスを受けられる部品（Outer）で包んだ欄と，もう 1 つの欄（Other）を載せる．
    private sealed class Screen
    {
        public Screen(bool commands = true)
        {
            Box.SetBinding(TextBox.TextProperty, new Binding(nameof(Holder.Value)) { Source = Source });
            if (commands)
            {
                TextBoxCommit.SetCommitCommand(Box, new RelayCommand(() =>
                {
                    Commits++;
                    ValueAtCommit = Source.Value;
                }));
                TextBoxCommit.SetRevertCommand(Box, new RelayCommand(() => Reverts++));
            }

            Outer = new ContentControl { Focusable = true, Content = Box };
            Panel.Children.Add(Outer);
            Panel.Children.Add(Other);
        }

        public Holder Source { get; } = new();

        public TextBox Box { get; } = new();

        public TextBox Other { get; } = new();

        public ContentControl Outer { get; }

        public StackPanel Panel { get; } = new();

        public int Commits { get; private set; }

        public int Reverts { get; private set; }

        public string? ValueAtCommit { get; private set; }
    }

    private static void OnScreen(Action<Screen> body, bool commands = true) => Sta.Run(() =>
    {
        var screen = new Screen(commands);
        using var host = new ViewHost(screen.Panel, 300, 100);
        body(screen);
    });

    // Enter は，結び付けを先に確定してから CommitCommand を 1 回実行する．
    [Fact]
    public void Enter_UpdatesSource_ThenRunsCommit()
    {
        OnScreen(screen =>
        {
            screen.Box.Text = "5";

            var args = PressKey(screen.Box, Key.Enter);

            Assert.Equal(1, screen.Commits);
            Assert.Equal("5", screen.ValueAtCommit);
            Assert.True(args.Handled);
        });
    }

    // Esc は取り消しだけで，確定しない．
    [Fact]
    public void Escape_RunsRevert_NotCommit()
    {
        OnScreen(screen =>
        {
            screen.Box.Text = "5";

            var args = PressKey(screen.Box, Key.Escape);

            Assert.Equal(1, screen.Reverts);
            Assert.Equal(0, screen.Commits);
            Assert.True(args.Handled);
        });
    }

    // フォーカスが外れたら確定する．
    [Fact]
    public void LostFocus_RunsCommit()
    {
        OnScreen(screen =>
        {
            screen.Box.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent));

            Assert.Equal(1, screen.Commits);
        });
    }

    // 添付プロパティが無ければ，何もしない．
    [Fact]
    public void NoCommands_DoesNothing()
    {
        OnScreen(screen =>
        {
            var args = PressKey(screen.Box, Key.Enter);

            Assert.False(args.Handled);
        }, commands: false);
    }

    // キーボードのフォーカスがある欄で Enter を押すと，確定は 1 回で，上のフォーカスできる部品へ移る．
    [Fact]
    public void Enter_WithKeyboardFocus_CommitsOnce_AndMovesFocusUp()
    {
        OnScreen(screen =>
        {
            Assert.True(screen.Box.Focus());
            screen.Box.Text = "5";

            PressKey(screen.Box, Key.Enter);

            Assert.Same(screen.Outer, Keyboard.FocusedElement);
            Assert.Equal(1, screen.Commits);
        });
    }

    // Esc のあとで欄からフォーカスが外れても，確定しない．
    [Fact]
    public void Escape_ThenLeaving_DoesNotCommit()
    {
        OnScreen(screen =>
        {
            Assert.True(screen.Box.Focus());
            screen.Box.Text = "5";

            PressKey(screen.Box, Key.Escape);

            Assert.Same(screen.Outer, Keyboard.FocusedElement);
            Assert.Equal(0, screen.Commits);
        });
    }

    // Enter のあとで打ち直して，別の欄へ移ったら，もう一度確定する．
    [Fact]
    public void TypingAgainAfterEnter_ThenLeaving_CommitsAgain()
    {
        OnScreen(screen =>
        {
            Assert.True(screen.Box.Focus());
            PressKey(screen.Box, Key.Enter);
            Assert.True(screen.Box.Focus());
            screen.Box.Text = "7";

            Assert.True(screen.Other.Focus());

            Assert.Equal(2, screen.Commits);
            Assert.Equal("7", screen.ValueAtCommit);
        });
    }

    // 上のメニューを押したとき（別のフォーカスの範囲で，LostFocus が起きない）も確定する．
    [Fact]
    public void KeyboardFocusToAMenu_Commits()
    {
        OnScreen(screen =>
        {
            var item = new MenuItem();
            var menu = new Menu();
            menu.Items.Add(item);

            screen.Box.RaiseEvent(LostKeyboardFocus(screen.Box, item));

            Assert.Equal(1, screen.Commits);
        });
    }

    // 欄の右クリックのメニュー（切り取り・貼り付け）を開いただけでは，確定しない．
    [Fact]
    public void KeyboardFocusToOwnContextMenu_DoesNotCommit()
    {
        OnScreen(screen =>
        {
            var item = new MenuItem();
            var menu = new ContextMenu { PlacementTarget = screen.Box };
            menu.Items.Add(item);

            screen.Box.RaiseEvent(LostKeyboardFocus(screen.Box, item));

            Assert.Equal(0, screen.Commits);
        });
    }

    // SelectAllOnFocus の欄は，フォーカスが入ったら全部を選ぶ．
    [Fact]
    public void SelectAllOnFocus_SelectsEverything()
    {
        OnScreen(screen =>
        {
            TextBoxCommit.SetSelectAllOnFocus(screen.Box, true);
            screen.Box.Text = "123";

            Assert.True(screen.Box.Focus());

            Assert.Equal("123", screen.Box.SelectedText);
        });
    }

    private static KeyEventArgs PressKey(UIElement target, Key key)
    {
        var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(target)!, 0, key)
        {
            RoutedEvent = Keyboard.KeyDownEvent,
        };
        ThreadKeys.ReleaseAll();
        target.RaiseEvent(args);
        return args;
    }

    private static KeyboardFocusChangedEventArgs LostKeyboardFocus(IInputElement from, IInputElement to) =>
        new(Keyboard.PrimaryDevice, 0, from, to) { RoutedEvent = Keyboard.LostKeyboardFocusEvent };
}
