using System;
using System.Collections.Generic;

namespace YuukaDev.FactoryPlanner.DatasetFormat;

/// <summary>
/// 言語コードの候補の中から，欲しい言語に合うものを選ぶ．
/// アプリも書き出し MOD も，この決まりだけを使う．
/// </summary>
public static class LanguageMatch
{
    /// <summary>
    /// <paramref name="candidates"/> のうち，<paramref name="wanted"/> にいちばん合うものを返す（候補の文字列そのもの）．
    /// 合うものが無ければ <c>null</c>．
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>_</c> は <c>-</c> と同じで，大文字と小文字は区別しない．言語の部分が英字 2〜3 文字でないものは無視する．
    /// <c>no</c>・<c>nn</c> は，欲しい言語でも候補でも，<c>nb</c> として比べる（返すのは，候補の書き方のまま）．
    /// </para>
    /// <para>
    /// 中国語の文字の種類は，書いてあればそれ，無ければ地域が <c>TW</c>・<c>HK</c>・<c>MO</c> なら <c>Hant</c>，ほかは <c>Hans</c>．
    /// 文字の種類が違う中国語どうしは，合わない．
    /// </para>
    /// <para>
    /// 選ぶ順: (1) そのまま一致．(2) 中国語は，文字の種類が同じ候補．(3) 欲しい言語の部分を右から落として一致．
    /// (4) 言語の部分が同じ候補．どの段も，複数あれば候補の順で最初のもの．
    /// </para>
    /// </remarks>
    public static string? Pick(string? wanted, IEnumerable<string> candidates)
    {
        if (wanted is null || !TryParse(wanted, out var want))
        {
            return null;
        }

        want = want.ResolveAlias();

        string? shortened = null;
        var shortenedLength = 0;
        string? sameLanguage = null;
        foreach (var candidate in candidates)
        {
            if (!TryParse(candidate, out var tag))
            {
                continue;
            }

            tag = tag.ResolveAlias();
            if (!SameText(tag.Language, want.Language) || !SameText(tag.ChineseScript, want.ChineseScript))
            {
                continue;
            }

            if (SameText(tag.Text, want.Text))
            {
                return candidate;
            }

            sameLanguage ??= candidate;

            // 中国語は (2) が (3) より先なので，右から落とす一致は見ない．
            // 地域も種類も無い候補（en など）は (3) の最後で当たるので，(4) で分けて扱わなくてよい
            if (want.ChineseScript is null && tag.Text.Length > shortenedLength && IsShortened(tag.Text, want.Text))
            {
                shortened = candidate;
                shortenedLength = tag.Text.Length;
            }
        }

        return shortened ?? sameLanguage;
    }

    /// <summary><paramref name="text"/> が，<paramref name="full"/> の部分を右からいくつか落としたものか．</summary>
    private static bool IsShortened(string text, string full) =>
        full.Length > text.Length
        && full[text.Length] == '-'
        && full.StartsWith(text, StringComparison.OrdinalIgnoreCase);

    private static bool SameText(string? left, string? right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    /// <summary>言語コードを，部分に分けて読む．言語の部分が読めなければ <c>false</c>．</summary>
    private static bool TryParse(string code, out Tag tag)
    {
        var text = code.Replace('_', '-');
        var parts = text.Split('-');
        var language = parts[0];
        if (language.Length is < 2 or > 3 || !IsLetters(language))
        {
            tag = default;
            return false;
        }

        tag = new Tag(text, language, SameText(language, "zh") ? ChineseScriptOf(parts) : null);
        return true;
    }

    /// <summary>中国語の文字の種類．書いていなければ，地域から決める．</summary>
    private static string ChineseScriptOf(string[] parts)
    {
        string? region = null;
        for (var i = 1; i < parts.Length; i++)
        {
            var part = parts[i];
            if (part.Length == 4 && IsLetters(part))
            {
                return part;
            }

            // 地域は，英字 2 文字か数字 3 桁（繁体字になる地域は，どれも英字なので，数字は覚えなくてよい）
            if (region is null && part.Length == 2 && IsLetters(part))
            {
                region = part;
            }
        }

        return SameText(region, "TW") || SameText(region, "HK") || SameText(region, "MO") ? "Hant" : "Hans";
    }

    private static bool IsLetters(string text)
    {
        foreach (var c in text)
        {
            if (c is not ((>= 'a' and <= 'z') or (>= 'A' and <= 'Z')))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>読んだ言語コード．</summary>
    private readonly struct Tag
    {
        public Tag(string text, string language, string? chineseScript)
        {
            Text = text;
            Language = language;
            ChineseScript = chineseScript;
        }

        /// <summary><c>_</c> を <c>-</c> にした全体．</summary>
        public string Text { get; }

        /// <summary>言語の部分．</summary>
        public string Language { get; }

        /// <summary>中国語の文字の種類．中国語でなければ <c>null</c>．</summary>
        public string? ChineseScript { get; }

        /// <summary>ノルウェー語の別名（<c>no</c>・<c>nn</c>）を <c>nb</c> にする．比べるためだけに使う．</summary>
        public Tag ResolveAlias() =>
            SameText(Language, "no") || SameText(Language, "nn")
                ? new Tag("nb" + Text.Substring(Language.Length), "nb", ChineseScript)
                : this;
    }
}
