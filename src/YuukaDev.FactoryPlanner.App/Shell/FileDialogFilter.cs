using YuukaDev.FactoryPlanner.App.Localization;

namespace YuukaDev.FactoryPlanner.App.Shell;

/// <summary>
/// ファイルの窓の絞り込み（文言の鍵 <c>file.filter</c>）．形は「説明|パターン|説明|パターン」．
/// 窓の <c>Filter</c> は，区切りの数が合わないと <see cref="ArgumentException"/> を出し，アプリが止まる．
/// この文言は <see cref="Loc.Format"/> を通らないので，訳の形が英語と違うときは，ここで英語にする．
/// </summary>
internal static class FileDialogFilter
{
    private const string Key = "file.filter";

    /// <summary>画面の言語の絞り込み．形が違えば，英語のもの．</summary>
    /// <param name="loc">言語．</param>
    public static string For(Loc loc) => Choose(loc[Key], Texts.Get(UiLanguage.English, Key));

    /// <summary>
    /// <paramref name="translated"/> の区切りの数と，パターン（2・4 番目…）が <paramref name="english"/> と同じなら，
    /// <paramref name="translated"/> を返す．違えば <paramref name="english"/>．
    /// </summary>
    /// <param name="translated">訳の文言．</param>
    /// <param name="english">英語の文言．</param>
    internal static string Choose(string translated, string english)
    {
        var expected = english.Split('|');
        var actual = translated.Split('|');
        if (actual.Length != expected.Length)
        {
            return english;
        }

        for (var i = 1; i < expected.Length; i += 2)
        {
            if (!string.Equals(actual[i], expected[i], StringComparison.Ordinal))
            {
                return english;
            }
        }

        return translated;
    }
}
