using System.Windows;

namespace YuukaDev.FactoryPlanner.App.Themes;

/// <summary>選べるテーマ 1 つ．</summary>
/// <param name="Id">設定に保存する名前．</param>
/// <param name="ResourceName">色の一覧のファイルの名前（<c>Themes/{ResourceName}.xaml</c>）．</param>
/// <param name="NameKey">画面に出す名前の，文言の鍵．</param>
internal sealed record ThemeInfo(string Id, string ResourceName, string NameKey);

/// <summary>
/// テーマ（色の一覧）の一覧と，切り替え．色の名前と値は <c>Themes/{名前}.xaml</c> に 1 つにまとめてあり，画面は名前で引く．
/// 各画面は <c>Controls.xaml</c> を自分で取り込み，その中の <see cref="ThemeColors"/> が，いまのテーマの色を持つ．
/// <see cref="Apply"/> は，生きている <see cref="ThemeColors"/> の中身を入れ替える（画面は作り直さない）．
/// いまのテーマと，生きている一覧は，スレッドごとに持つ．WPF の部品は，作ったスレッドからしか触れないため
/// （製品では UI のスレッドは 1 つ．テストは，STA のスレッドを毎回作るので，互いに影響しない）．
/// </summary>
internal static class AppTheme
{
    /// <summary>既定のテーマの ID．</summary>
    public const string DefaultId = "dark";

    [ThreadStatic]
    private static ThemeInfo? _current;

    [ThreadStatic]
    private static List<WeakReference<ThemeColors>>? _live;

    /// <summary>選べるテーマ．画面に出す順．</summary>
    public static IReadOnlyList<ThemeInfo> All { get; } =
    [
        new(DefaultId, "Dark", "theme.dark"),
        new("white", "White", "theme.white"),
        new("menhera-pink", "MenheraPink", "theme.menheraPink"),
        new("jirai", "Jirai", "theme.jirai"),
    ];

    /// <summary>既定のテーマ（ダーク）．</summary>
    public static ThemeInfo Default => All[0];

    /// <summary>このスレッドで，いま効いているテーマ．</summary>
    public static ThemeInfo Current => _current ?? Default;

    /// <summary>ID が，選べるテーマのものか．大文字・小文字は区別しない．</summary>
    /// <param name="id">設定に保存した名前．</param>
    public static bool IsKnown(string? id) =>
        All.Any(theme => string.Equals(theme.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>ID からテーマを探す．知らない ID と null は，既定（ダーク）．大文字・小文字は区別しない．</summary>
    /// <param name="id">設定に保存した名前．</param>
    public static ThemeInfo Find(string? id) =>
        All.FirstOrDefault(theme => string.Equals(theme.Id, id, StringComparison.OrdinalIgnoreCase)) ?? Default;

    /// <summary>
    /// テーマを替える．このスレッドで作った画面の色が，その場で替わる．あとで作る画面も，このテーマで出る．
    /// UI のスレッドで呼ぶ．
    /// </summary>
    /// <param name="theme">効かせるテーマ．</param>
    public static void Apply(ThemeInfo theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        _current = theme;
        if (_live is null)
        {
            return;
        }

        for (var i = _live.Count - 1; i >= 0; i--)
        {
            if (_live[i].TryGetTarget(out var colors))
            {
                colors.Show(theme);
            }
            else
            {
                _live.RemoveAt(i);
            }
        }
    }

    /// <summary>
    /// 色の一覧（名前と値）を読み込む．呼ぶたびに新しい一覧を作る．<c>Application</c> が無くても読める（テストで使う）．
    /// </summary>
    /// <param name="theme">読むテーマ．</param>
    public static ResourceDictionary Load(ThemeInfo theme) =>
        (ResourceDictionary)Application.LoadComponent(
            new Uri($"/FactoryPlanner;component/Themes/{theme.ResourceName}.xaml", UriKind.Relative));

    // 画面と一緒に捨てられるように，弱い参照で覚える．捨てられたものは，足すときに一覧から外す
    internal static void Register(ThemeColors colors)
    {
        _live ??= [];
        _live.RemoveAll(static entry => !entry.TryGetTarget(out _));
        _live.Add(new WeakReference<ThemeColors>(colors));
    }
}

/// <summary>
/// いまのテーマの色の一覧．<c>Controls.xaml</c> が取り込む．作ったときの <see cref="AppTheme.Current"/> の色を持ち，
/// <see cref="AppTheme.Apply"/> で中身が入れ替わる．色を引く側は，<c>{DynamicResource 名前}</c> で引く（入れ替えに付いてくる）．
/// XAML から作るので，公開の型にしてある．
/// </summary>
public sealed class ThemeColors : ResourceDictionary
{
    /// <summary>いまのテーマの色を持つ一覧を作る．</summary>
    public ThemeColors()
    {
        MergedDictionaries.Add(AppTheme.Load(AppTheme.Current));
        AppTheme.Register(this);
    }

    // 新しい色を足してから，前の色を外す（色が 1 つも無い瞬間を作らない．同じ鍵は，後から足したほうが勝つ）
    internal void Show(ThemeInfo theme)
    {
        MergedDictionaries.Add(AppTheme.Load(theme));
        MergedDictionaries.RemoveAt(0);
    }
}
