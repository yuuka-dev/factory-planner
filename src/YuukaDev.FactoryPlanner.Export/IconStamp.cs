using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace YuukaDev.FactoryPlanner.Export;

/// <summary>
/// アイコンを書き直すかを決める印．アイコンを書いたときの条件（ゲームの版，有効な MOD と版，画像の長辺）を
/// 文字列にして，データセットのフォルダに置く．次の書き出しで同じ文字列になれば，書き直さなくてよい．
/// </summary>
public static class IconStamp
{
    /// <summary>印のファイルの名前．データセットのフォルダの直下に置く．</summary>
    public const string FileName = "icons.stamp";

    // 印の 1 行目．印の形を変えるときと，絵の描き方（IconRenderer）を変えたときは，数字を上げる
    // （前の印と一致しなくなり，アイコンが全部描き直される）．上げたら IconStampTests.Compose_Format の期待値も直す．
    private const string Header = "factory-planner-icons 1";

    /// <summary>印の中身を作る．MOD を渡す順は，結果に関係しない．</summary>
    /// <param name="gameVersion">ゲームの版．</param>
    /// <param name="modIdsAndVersions">有効な MOD の ID（Key）と版（Value）．</param>
    /// <param name="iconMaxSide">アイコンの画像の長辺（ピクセル）．</param>
    public static string Compose(string gameVersion, IEnumerable<KeyValuePair<string, string>> modIdsAndVersions, int iconMaxSide)
    {
        var lines = new List<string>
        {
            Header,
            "side " + iconMaxSide.ToString(CultureInfo.InvariantCulture),
            "game " + gameVersion,
        };
        lines.AddRange(modIdsAndVersions
            .OrderBy(mod => mod.Key, StringComparer.Ordinal)
            .ThenBy(mod => mod.Value, StringComparer.Ordinal)
            .Select(mod => "mod " + mod.Key + " " + mod.Value));
        return string.Join("\n", lines);
    }

    /// <summary>フォルダの印が <paramref name="stamp"/> と同じか．印が無い・読めないときは false（例外を出さない）．</summary>
    /// <param name="datasetFolder">データセットのフォルダ．</param>
    /// <param name="stamp"><see cref="Compose"/> で作った印．</param>
    public static bool Matches(string datasetFolder, string stamp)
    {
        try
        {
            return File.ReadAllText(Path.Combine(datasetFolder, FileName)) == stamp;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>印を書く．書けなければ例外を出す（<see cref="AtomicFile.WriteAllText(string, string)"/>）．</summary>
    /// <param name="datasetFolder">データセットのフォルダ．無ければ作る．</param>
    /// <param name="stamp"><see cref="Compose"/> で作った印．</param>
    public static void Write(string datasetFolder, string stamp) =>
        AtomicFile.WriteAllText(Path.Combine(datasetFolder, FileName), stamp);

    /// <summary>印を消す．無ければ何もしない．あるのに消せなければ例外を出す．</summary>
    /// <param name="datasetFolder">データセットのフォルダ．</param>
    public static void Clear(string datasetFolder)
    {
        var path = Path.Combine(datasetFolder, FileName);
        // File.Delete は，フォルダが無いと例外になるので，先に確かめる．
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }
}
