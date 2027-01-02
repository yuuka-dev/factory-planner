using System;
using System.Collections.Generic;
using System.Linq;
using YuukaDev.FactoryPlanner.DatasetFormat;

namespace YuukaDev.FactoryPlanner.Export;

/// <summary>
/// 書き出し MOD がゲームの画面に出す文言の表．言語の選び方は <see cref="LanguageMatch"/>．
/// 英語が元で，ほかの言語に無い鍵は，英語で出す．ゲームのログに書く文は，ここに入れない．
/// </summary>
public static class ModTexts
{
    /// <summary>道具の並びのボタンの名前．</summary>
    public const string Button = "button";

    /// <summary>書き出せたときの知らせ（<c>{0}</c> = 機械の数，<c>{1}</c> = 線の数）．</summary>
    public const string Exported = "exported";

    /// <summary>読めない建物があった．</summary>
    public const string PartlyUnread = "partlyUnread";

    /// <summary>上限で打ち切った．</summary>
    public const string Truncated = "truncated";

    /// <summary>知らせの，文と文の間に置くもの（前後の空白も含めて使う）．</summary>
    public const string Separator = "separator";

    /// <summary>範囲に，書き出すものが無かった．</summary>
    public const string NoMachines = "noMachines";

    /// <summary>書き出しに失敗した．</summary>
    public const string Failed = "failed";

    private const string English = "en";

    private static readonly string[] KeyList =
    {
        Button, Exported, PartlyUnread, Truncated, Separator, NoMachines, Failed,
    };

    // 言語ごとの表．並びは Languages の順（LanguageMatch は，合い方が同じなら，先のものを選ぶ）
    private static readonly (string Language, Dictionary<string, string> Table)[] Entries =
    {
        ("en", new()
        {
            [Button] = "Export to Factory Planner",
            [Exported] = "Exported to Factory Planner (machines: {0}, links: {1})",
            [PartlyUnread] = "Some buildings could not be read",
            [Truncated] = "Reading stopped at the limit",
            [Separator] = ". ",
            [NoMachines] = "No machine with a recipe in the selected area",
            [Failed] = "Export to Factory Planner failed. See the game log.",
        }),
        ("ja", new()
        {
            [Button] = "Factory Planner へ書き出す",
            [Exported] = "機械 {0} 台・線 {1} 本を書き出しました",
            [PartlyUnread] = "一部の建物を読めませんでした",
            [Truncated] = "上限で打ち切りました",
            [Separator] = "．",
            [NoMachines] = "箱にできる機械がありません",
            [Failed] = "Factory Planner への書き出しに失敗しました．ゲームのログを見てください．",
        }),
    };

    /// <summary>表にある言語のコード．</summary>
    public static IReadOnlyList<string> Languages { get; } = Entries.Select(entry => entry.Language).ToArray();

    /// <summary>鍵の全部．</summary>
    public static IReadOnlyList<string> Keys => KeyList;

    /// <summary>言語の表にある分だけの文言．表に無い言語は，空．</summary>
    /// <param name="language"><see cref="Languages"/> のコード．</param>
    public static IReadOnlyDictionary<string, string> Table(string language)
    {
        foreach (var entry in Entries)
        {
            if (entry.Language == language)
            {
                return entry.Table;
            }
        }

        return new Dictionary<string, string>();
    }

    /// <summary>
    /// ゲームの言語の文言を返す．その言語に無ければ英語，英語にも無ければ鍵そのもの．
    /// </summary>
    /// <param name="cultureId">ゲームの言語（<c>ja-JP</c> など）．分からなければ <c>null</c>（英語になる）．</param>
    /// <param name="key">鍵．</param>
    public static string Get(string? cultureId, string key)
    {
        string? language = LanguageMatch.Pick(cultureId, Languages);
        if (language != null && Table(language).TryGetValue(key, out var text))
        {
            return text;
        }

        return Table(English).TryGetValue(key, out var fallback) ? fallback : key;
    }

    /// <summary>
    /// <see cref="Get"/> の文言に，引数を差し込む．差し込みで例外が出たら英語の文言に差し込み，それも駄目なら鍵を返す．
    /// </summary>
    /// <param name="cultureId">ゲームの言語．</param>
    /// <param name="key">鍵．</param>
    /// <param name="args">差し込む値．</param>
    public static string Format(string? cultureId, string key, params object[] args) =>
        TryFormat(Get(cultureId, key), args) ?? TryFormat(Get(null, key), args) ?? key;

    /// <summary>
    /// 書き出せたときの知らせを組み立てる．欠けがあるときは，成功の文のあとに足す．
    /// </summary>
    /// <param name="cultureId">ゲームの言語．</param>
    /// <param name="machines">機械の数．</param>
    /// <param name="links">線の数．</param>
    /// <param name="partlyUnread">読めない建物があった．</param>
    /// <param name="truncated">上限で打ち切った．</param>
    public static string ExportedNotice(string? cultureId, int machines, int links, bool partlyUnread, bool truncated)
    {
        string text = Format(cultureId, Exported, machines, links);
        if (partlyUnread)
        {
            text += Get(cultureId, Separator) + Get(cultureId, PartlyUnread);
        }

        if (truncated)
        {
            text += Get(cultureId, Separator) + Get(cultureId, Truncated);
        }

        return text;
    }

    private static string? TryFormat(string format, object[] args)
    {
        try
        {
            return string.Format(format, args);
        }
        catch (Exception)
        {
            // ゲームの中で呼ぶので，どの例外も外に出さない
            return null;
        }
    }
}
