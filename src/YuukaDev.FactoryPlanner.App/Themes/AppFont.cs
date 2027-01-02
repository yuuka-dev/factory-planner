using System.Windows;
using System.Windows.Media;
using YuukaDev.FactoryPlanner.App.Localization;

namespace YuukaDev.FactoryPlanner.App.Themes;

/// <summary>
/// 画面の字（言語ごとのフォントの並び）の切り替え．作りは <see cref="AppTheme"/> と同じで，
/// 各画面が取り込む <c>Controls.xaml</c> の中の <see cref="LanguageFonts"/> が，いまの言語の字を持つ．
/// いまの字と，生きている一覧は，スレッドごとに持つ（理由も <see cref="AppTheme"/> と同じ）．
/// </summary>
internal static class AppFont
{
    /// <summary>字を引く鍵（<c>{DynamicResource AppFont}</c>）．</summary>
    public const string Key = "AppFont";

    [ThreadStatic]
    private static string? _current;

    [ThreadStatic]
    private static List<WeakReference<LanguageFonts>>? _live;

    /// <summary>このスレッドで，いま効いているフォントの並び．言語を当てる前は，日本語のもの．</summary>
    public static string Current => _current ?? UiLanguage.Japanese.FontFamily;

    /// <summary>
    /// 言語の字に替える．このスレッドで作った画面の字が，その場で替わる．あとで作る画面も，この字で出る．
    /// UI のスレッドで呼ぶ．
    /// </summary>
    /// <param name="language">言語．</param>
    public static void Apply(UiLanguage language)
    {
        ArgumentNullException.ThrowIfNull(language);

        // 同じ並びの言語どうし（ドイツ語と英語など）では，画面を組み直させない
        if (language.FontFamily == Current)
        {
            return;
        }

        _current = language.FontFamily;
        if (_live is null)
        {
            return;
        }

        for (var i = _live.Count - 1; i >= 0; i--)
        {
            if (_live[i].TryGetTarget(out var fonts))
            {
                fonts.Show(_current);
            }
            else
            {
                _live.RemoveAt(i);
            }
        }
    }

    // 画面と一緒に捨てられるように，弱い参照で覚える．捨てられたものは，足すときに一覧から外す
    internal static void Register(LanguageFonts fonts)
    {
        _live ??= [];
        _live.RemoveAll(static entry => !entry.TryGetTarget(out _));
        _live.Add(new WeakReference<LanguageFonts>(fonts));
    }
}

/// <summary>
/// いまの言語の字を持つ一覧．<c>Controls.xaml</c> が取り込む．作ったときの <see cref="AppFont.Current"/> の字を持ち，
/// <see cref="AppFont.Apply"/> で中身が入れ替わる．字を引く側は，<c>{DynamicResource AppFont}</c> で引く．
/// XAML から作るので，公開の型にしてある．
/// </summary>
public sealed class LanguageFonts : ResourceDictionary
{
    /// <summary>いまの言語の字を持つ一覧を作る．</summary>
    public LanguageFonts()
    {
        Show(AppFont.Current);
        AppFont.Register(this);
    }

    internal void Show(string family) => this[AppFont.Key] = new FontFamily(family);
}
