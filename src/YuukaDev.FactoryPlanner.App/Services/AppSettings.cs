using System.Collections.Immutable;
using System.IO;
using System.Windows;

namespace YuukaDev.FactoryPlanner.App.Services;

/// <summary>覚えておく窓の位置と大きさ．</summary>
internal sealed record WindowPlacement(double Left, double Top, double Width, double Height, bool IsMaximized)
{
    /// <summary>覚える窓の，幅と高さの下限．</summary>
    public const double MinSize = 200;

    // 幅も高さも，これだけ画面に見えていれば使う
    private const double MinVisible = 100;

    /// <summary>左・上・幅・高さが，全部有限か．</summary>
    public bool IsFinite =>
        double.IsFinite(Left) && double.IsFinite(Top) && double.IsFinite(Width) && double.IsFinite(Height);

    /// <summary>
    /// 画面（全部のモニターを合わせた四角）に収まるように直す．見えている部分が 100 × 100 に満たなければ null（既定の位置で開く）．
    /// 画面より大きければ，画面の大きさまで縮める．上にはみ出していれば，上端を画面の上端に合わせる．
    /// </summary>
    /// <param name="screen">画面．</param>
    public WindowPlacement? FitTo(Rect screen)
    {
        // 見えている部分は，縮めたあとの大きさで見る（縮めた結果，画面の外に出るものを返さないように）
        var fitted = this with { Width = Math.Min(Width, screen.Width), Height = Math.Min(Height, screen.Height) };
        var visibleWidth = Math.Min(fitted.Left + fitted.Width, screen.Right) - Math.Max(fitted.Left, screen.Left);
        var visibleHeight = Math.Min(fitted.Top + fitted.Height, screen.Bottom) - Math.Max(fitted.Top, screen.Top);
        if (visibleWidth < MinVisible || visibleHeight < MinVisible)
        {
            return null;
        }

        // 上にはみ出したままだと，タイトルバーが画面の外に出て，マウスで動かせない
        return fitted.Top < screen.Top ? fitted with { Top = screen.Top } : fitted;
    }
}

/// <summary>次の起動のために覚えておくもの．</summary>
/// <param name="Language">言語のコード（<see cref="Localization.UiLanguage.Code"/>．<c>ja</c>，<c>en</c>，<c>zh-Hans</c> など）．決めていなければ null．</param>
/// <param name="LastDatasetFolder">最後に使ったデータセットのフォルダ．</param>
/// <param name="RecentFiles">最近開いたファイル（新しい順）．</param>
/// <param name="Window">窓の位置と大きさ．</param>
internal sealed record AppSettings(string? Language, string? LastDatasetFolder, ImmutableList<string> RecentFiles, WindowPlacement? Window)
{
    /// <summary>覚える，最近開いたファイルの数．</summary>
    public const int MaxRecentFiles = 10;

    /// <summary>テーマの ID（<c>AppTheme</c> の一覧にあるもの）．決めていなければ null（ダーク）．</summary>
    public string? Theme { get; init; }

    /// <summary>何も決めていないときの値．</summary>
    public static AppSettings Default { get; } = new(null, null, [], null);

    /// <summary>
    /// 先頭に足す．同じファイル（フルパスに直し，大文字・小文字を区別せずに比べる）が前にあれば消す．
    /// <see cref="MaxRecentFiles"/> 件を超えた分は落とす．
    /// </summary>
    public AppSettings WithRecentFile(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var files = Without(fullPath).Insert(0, fullPath);
        if (files.Count > MaxRecentFiles)
        {
            files = files.RemoveRange(MaxRecentFiles, files.Count - MaxRecentFiles);
        }

        return this with { RecentFiles = files };
    }

    /// <summary>
    /// 一覧から消す．覚えている文字と，そのまま比べる（大文字・小文字は区別しない）．
    /// フルパスには直さない（パスとして読めない文字があるものも外せるように）．
    /// </summary>
    public AppSettings WithoutRecentFile(string path) => this with { RecentFiles = Without(path) };

    private ImmutableList<string> Without(string path) =>
        RecentFiles.RemoveAll(file => string.Equals(file, path, StringComparison.OrdinalIgnoreCase));
}
