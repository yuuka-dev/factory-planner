using System;
using System.Collections.Generic;
using System.IO;
using YuukaDev.FactoryPlanner.DatasetFormat;

namespace YuukaDev.FactoryPlanner.Export;

/// <summary>書き出し先の場所と，フォルダやファイルの名前の決まり．</summary>
public static class ExportNames
{
    /// <summary>ゲームの名前から，フォルダの名前に使える字が残らないときの名前．</summary>
    public const string UnknownGameFolder = "unknown";

    /// <summary>名前を切る長さ（UTF-16 の数）．予約名に付ける「_」は，切ったあとに足すので，数えない．</summary>
    public const int MaxNameLength = 100;

    // 制御文字のほかに，置き換える字．実行環境で中身が違うので，Path.GetInvalidFileNameChars は使わない
    private const string ForbiddenCharacters = "\"<>|:*?\\/";

    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
        // 上付きの 1・2・3（U+00B9，U+00B2，U+00B3）も，Windows は数字と同じに扱う
        "COM\u00b9", "COM\u00b2", "COM\u00b3",
        "LPT\u00b9", "LPT\u00b2", "LPT\u00b3",
    };

    /// <summary>データセットを置くフォルダ（<c>%LOCALAPPDATA%\FactoryPlanner\datasets</c>）．作りはしない．</summary>
    /// <exception cref="InvalidOperationException"><c>%LOCALAPPDATA%</c> の場所が分からない．</exception>
    public static string DefaultDatasetsRoot()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrEmpty(localAppData))
        {
            localAppData = Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? "";
        }

        if (localAppData.Length == 0)
        {
            // 相対パスのまま進むと，ゲームのフォルダなどに書いてしまう
            throw new InvalidOperationException("%LOCALAPPDATA% の場所が分かりません．");
        }

        return Path.Combine(localAppData, DatasetFields.AppFolder, DatasetFields.DatasetsFolder);
    }

    /// <summary>
    /// ファイルやフォルダの名前に使える形にする．使えない字は「_」にし，前後の空白と末尾のドットを落とし，
    /// 長すぎれば切り，Windows の予約名には先頭に「_」を付ける．何も残らなければ空を返す．
    /// </summary>
    public static string SafeFileName(string name)
    {
        var characters = name.ToCharArray();
        for (var i = 0; i < characters.Length; i++)
        {
            if (characters[i] < ' ' || characters[i] == '\u007f' || ForbiddenCharacters.IndexOf(characters[i]) >= 0)
            {
                characters[i] = '_';
            }
        }

        var safe = TrimTrailingDotsAndSpaces(new string(characters).TrimStart());
        if (safe.Length > MaxNameLength)
        {
            // サロゲートの組の途中では切らない（組ごと落とす）
            var length = char.IsSurrogatePair(safe[MaxNameLength - 1], safe[MaxNameLength]) ? MaxNameLength - 1 : MaxNameLength;
            safe = TrimTrailingDotsAndSpaces(safe.Substring(0, length));
        }

        return IsReservedName(safe) ? "_" + safe : safe;
    }

    /// <summary>ゲームの名前に対応するフォルダの名前．使える字が残らなければ <see cref="UnknownGameFolder"/>．</summary>
    public static string FolderNameFor(string gameName)
    {
        var safe = SafeFileName(gameName);
        return safe.Length > 0 ? safe : UnknownGameFolder;
    }

    /// <summary>ゲームのデータセットを書くフォルダ．データの書き出しと取り込みの書き出しで，同じものを使う．作りはしない．</summary>
    /// <param name="datasetsRoot">データセットを置くフォルダ．</param>
    /// <param name="gameName">ゲームの名前．</param>
    public static string DatasetFolderFor(string datasetsRoot, string gameName) =>
        Path.Combine(datasetsRoot, FolderNameFor(gameName));

    // 末尾の空白とドットを，無くなるまで落とす（「..」のような名前も，ここで空になる）
    private static string TrimTrailingDotsAndSpaces(string name)
    {
        var length = name.Length;
        while (length > 0 && (name[length - 1] == '.' || char.IsWhiteSpace(name[length - 1])))
        {
            length--;
        }

        return name.Substring(0, length);
    }

    // 最初の「.」より前の部分（末尾の空白を除く）が予約名なら，拡張子があっても使えない
    private static bool IsReservedName(string name)
    {
        var dot = name.IndexOf('.');
        var stem = dot < 0 ? name : name.Substring(0, dot);
        return ReservedNames.Contains(stem.TrimEnd());
    }
}

/// <summary>アイコンのファイル名を，重ならないように決める．書き出し 1 回につき 1 つ作る．</summary>
public sealed class IconNameAllocator
{
    // Windows のファイル名は，大文字・小文字を区別しない
    private readonly HashSet<string> _used = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// <paramref name="id"/> のアイコンのファイル名（例 <c>Sample_Ore.png</c>）を返す．
    /// 前に返した名前と重なるときは，<c>.png</c> の前に <c>~2</c>，<c>~3</c>，… を付ける．
    /// </summary>
    public string Allocate(string id)
    {
        var safe = ExportNames.SafeFileName(id);
        var stem = safe.Length > 0 ? safe : "_";
        var fileName = $"{stem}.png";
        for (var number = 2; !_used.Add(fileName); number++)
        {
            fileName = $"{stem}~{number}.png";
        }

        return fileName;
    }
}
