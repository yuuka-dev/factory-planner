using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Nodify;
using YuukaDev.FactoryPlanner.App.Editor;
using YuukaDev.FactoryPlanner.App.Mvvm;

namespace YuukaDev.FactoryPlanner.App.Views;

/// <summary>中央の編集面．<c>DataContext</c> は <c>EditorViewModel</c>．</summary>
public partial class EditorView : UserControl
{
    // 候補の欄の高さの上限（XAML の MaxHeight と同じ）
    private const double CandidatesMaxHeight = 340;

    // 押して，まだ離していない Enter・Esc のうち，離したときの知らせを箱へ流さないもの
    // （欄の中で押したものと，候補を閉じた Esc）
    private readonly HashSet<Key> _keysToSwallow = [];

    /// <summary>画面を作る．</summary>
    public EditorView()
    {
        InitializeComponent();

        // Esc は，候補が開いていれば閉じる（WPF の KeyBinding は，実行できないときも，キーを処理済みにする）
        InputBindings.Add(new KeyBinding(
            new RelayCommand(() => ViewModel?.Candidates.Close(), () => ViewModel?.Candidates.IsOpen == true),
            Key.Escape, ModifierKeys.None));

        DataContextChanged += OnDataContextChanged;
        PreviewMouseDown += OnPreviewMouseDown;
        PreviewKeyDown += OnPreviewKeyDown;
        PreviewKeyUp += OnPreviewKeyUp;
        Editor.ViewportUpdated += (_, _) => MirrorViewportSize();
        Editor.Loaded += (_, _) => MirrorViewportSize();

        // 大きさが変わったことの知らせは，Nodify が見える範囲の大きさを直す前に来ることがあるので，あとで写す
        Editor.SizeChanged += (_, _) => Dispatcher.BeginInvoke(MirrorViewportSize);
        Overlay.SizeChanged += (_, _) => PlaceCandidates();
        CandidatesPanel.SizeChanged += (_, _) => PlaceCandidates();
    }

    private EditorViewModel? ViewModel => DataContext as EditorViewModel;

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is EditorViewModel old)
        {
            old.Candidates.PropertyChanged -= OnCandidatesChanged;
        }

        if (e.NewValue is EditorViewModel editor)
        {
            editor.Candidates.PropertyChanged += OnCandidatesChanged;
        }

        ShowCandidates();
        MirrorViewportSize();
    }

    private void MirrorViewportSize()
    {
        if (ViewModel is { } editor)
        {
            editor.ViewportSize = Editor.ViewportSize;
        }
    }

    // ----- 候補 -----

    private void OnCandidatesChanged(object? sender, PropertyChangedEventArgs e)
    {
        // 開いたまま別の丸に切り替えることもあるので，丸と位置の変化でも置き直す
        if (e.PropertyName is nameof(CandidatesViewModel.IsOpen) or nameof(CandidatesViewModel.Port)
            or nameof(CandidatesViewModel.Anchor))
        {
            ShowCandidates();
        }
    }

    private void ShowCandidates()
    {
        var open = ViewModel?.Candidates.IsOpen == true;

        // 行にフォーカスがあるまま欄を隠すと，フォーカスが窓へ移り，Delete が効かなくなる
        if (!open && CandidatesPanel.IsKeyboardFocusWithin)
        {
            Editor.Focus();
        }

        CandidatesPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        if (open)
        {
            PlaceCandidates();
        }
    }

    // 丸の少し下に出す．入口は右へ，出口は左へ広がる．欄の全体が画面の中に収まるように寄せる
    private void PlaceCandidates()
    {
        if (ViewModel is not { Candidates: { IsOpen: true } candidates } editor)
        {
            return;
        }

        CandidatesPanel.MaxHeight = Overlay.ActualHeight > 0
            ? Math.Min(CandidatesMaxHeight, Overlay.ActualHeight)
            : CandidatesMaxHeight;
        CandidatesPanel.UpdateLayout();

        var x = (candidates.Anchor.X - editor.ViewportLocation.X) * editor.ViewportZoom;
        var y = (candidates.Anchor.Y - editor.ViewportLocation.Y) * editor.ViewportZoom;
        var width = CandidatesPanel.ActualWidth;
        var left = candidates.Port is { IsInput: false } ? x - width + 16 : x - 16;
        var top = y + 14;
        Canvas.SetLeft(CandidatesPanel, Math.Max(0, Math.Min(left, Overlay.ActualWidth - width)));
        Canvas.SetTop(CandidatesPanel, Math.Max(0, Math.Min(top, Overlay.ActualHeight - CandidatesPanel.ActualHeight)));
    }

    // ----- キー -----

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        // 押しっぱなしの繰り返しは，フォーカスが移った先から来るので数えない
        if (e.Key is Key.Enter or Key.Escape && !e.IsRepeat)
        {
            // 候補を閉じる Esc も，欄で押したキーと同じに扱う（離しを流すと，Nodify が箱の選択まで外す）
            if (e.OriginalSource is TextBox || (e.Key == Key.Escape && ViewModel?.Candidates.IsOpen == true))
            {
                _keysToSwallow.Add(e.Key);
            }
            else
            {
                // 離しが届かずに残った印は，ここで消す
                _keysToSwallow.Remove(e.Key);
            }
        }
    }

    // 欄で押した Enter・Esc の KeyUp（確定でフォーカスが移った箱へ届く）と，欄にいる間の KeyUp，候補を閉じた Esc の KeyUp は，箱へ流さない．
    // Nodify は，Enter の KeyUp で箱の選択を反転し，Esc の KeyUp で全部の選択を外す
    private void OnPreviewKeyUp(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Escape && (_keysToSwallow.Remove(e.Key) || e.OriginalSource is TextBox))
        {
            e.Handled = true;
        }
    }

    // ----- マウス -----

    private void OnPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        var source = e.OriginalSource as DependencyObject;

        // 候補の欄の外を押したら閉じる（押した操作は，そのまま通す）
        if (ViewModel?.Candidates is { IsOpen: true } candidates && !IsWithin(source, CandidatesPanel))
        {
            candidates.Close();
        }

        // 入力欄の外を押したら，打ちかけの欄と，編集面の外（左の検索欄など）に残ったフォーカスを編集面へ移す．
        // 欄は，フォーカスが外れると確定する．そのままだと，Delete が箱ではなく欄の文字を消してしまう．
        // 打っている欄の上下のボタンは，欄の続きとして扱う（移すと，打ちかけを先に確定して，履歴が 2 つになる）
        if (!IsInTextBox(source) && (!IsKeyboardFocusWithin || Keyboard.FocusedElement is TextBox)
            && !(Keyboard.FocusedElement is TextBox typing && TextBoxCommit.IsInCompanion(source, typing)))
        {
            Editor.Focus();
        }
    }

    private static bool IsInTextBox(DependencyObject? node)
    {
        for (; node is not null; node = ParentOf(node))
        {
            if (node is TextBox)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsWithin(DependencyObject? node, DependencyObject ancestor)
    {
        for (; node is not null; node = ParentOf(node))
        {
            if (ReferenceEquals(node, ancestor))
            {
                return true;
            }
        }

        return false;
    }

    // 文字の中の部品（Run など）は見た目の木に無いので，論理の木でたどる
    private static DependencyObject? ParentOf(DependencyObject node) =>
        node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);
}

/// <summary>
/// 線の上の文字の地に，縁も描く <see cref="Connection"/>（Nodify の線には，文字の地の縁の指定が無いため）．
/// </summary>
public sealed class LabeledConnection : Connection
{
    /// <summary>文字の地の縁の色．</summary>
    public static readonly DependencyProperty TextBorderBrushProperty = DependencyProperty.Register(
        nameof(TextBorderBrush), typeof(Brush), typeof(LabeledConnection),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>文字の地の縁の色．無ければ縁を描かない．</summary>
    public Brush? TextBorderBrush
    {
        get => (Brush?)GetValue(TextBorderBrushProperty);
        set => SetValue(TextBorderBrushProperty, value);
    }

    // 縁を描くペン．線は端が動くたびに描き直すので，縁の色が変わるまで同じものを使う
    private Pen? _edgePen;

    /// <inheritdoc />
    protected override void DrawTextBackground(DrawingContext drawingContext, Rect bounds)
    {
        // Nodify は文字の大きさだけを渡してくる（TextPadding を地の大きさに入れない）ので，ここで広げる
        var padding = TextPadding;
        var area = new Rect(bounds.X - padding.Left, bounds.Y - padding.Top,
            bounds.Width + padding.Left + padding.Right, bounds.Height + padding.Top + padding.Bottom);
        drawingContext.DrawRoundedRectangle(TextBackground, EdgePen(), area, TextCornerRadius, TextCornerRadius);
    }

    private Pen? EdgePen()
    {
        if (TextBorderBrush is not { } brush)
        {
            return null;
        }

        if (!ReferenceEquals(_edgePen?.Brush, brush))
        {
            _edgePen = new Pen(brush, 1);
            if (_edgePen.CanFreeze)
            {
                _edgePen.Freeze();
            }
        }

        return _edgePen;
    }
}
