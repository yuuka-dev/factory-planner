using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using YuukaDev.FactoryPlanner.DatasetFormat;

namespace YuukaDev.FactoryPlanner.Export;

/// <summary>
/// 書き出しの報告（<c>export-report.txt</c>）の文を組み立てる．読み取りや組み立てで分かったことと，
/// アイコンの結果を，あとから人が読んで調べられるようにする．
/// </summary>
public static class ExportReport
{
    /// <summary>報告のファイルの名前．データセットのフォルダの直下に置く．</summary>
    public const string FileName = "export-report.txt";

    // 改行は \r\n．中の改行は空白にする（1 つの中身を 1 行にするため）
    internal static string Compose(ExportSummary summary, IconTally icons)
    {
        var dataset = summary.Dataset;
        var text = new StringBuilder();
        AppendLine(text, "Factory Planner Export の報告");
        AppendLine(text, $"時刻（UTC）: {dataset.ExportedAtUtc}");
        AppendLine(text, $"ゲーム: {dataset.GameName}（{dataset.GameVersion}）");
        AppendLine(text, $"言語: {string.Join(", ", dataset.Languages)}");
        AppendLine(text, $"MOD: {dataset.Mods.Count} 個");
        AppendLine(text, $"建物: {dataset.Buildings.Count} 個");
        AppendLine(text, $"レシピ: {summary.RecipeCount} 件");
        AppendLine(text, $"製品: {dataset.Products.Count} 個");
        AppendLine(text, $"読み取り: {summary.ReadMilliseconds} ms");
        AppendLine(text, $"組み立てと書き込み: {summary.WriteMilliseconds} ms");
        AppendLine(text, "アイコン: " + DescribeIcons(icons));
        AppendSection(text, "読み取りで分かったこと", summary.ReadNotes);
        AppendSection(text, "組み立てで分かったこと", summary.AssembleNotes);
        AppendSection(text, "アイコンで分かったこと", icons.Notes);
        return text.ToString();
    }

    private static string DescribeIcons(IconTally icons)
    {
        if (!icons.IsFinished)
        {
            return "まだ書いていません";
        }

        return icons.IsAborted ? icons.Counts + "（途中でやめました）" : icons.Counts;
    }

    // 空行，見出し，中身（無ければ「（なし）」）
    private static void AppendSection(StringBuilder text, string title, IReadOnlyList<string> lines)
    {
        AppendLine(text, "");
        AppendLine(text, $"[{title}]");
        if (lines.Count == 0)
        {
            AppendLine(text, "（なし）");
            return;
        }

        foreach (var line in lines)
        {
            AppendLine(text, line);
        }
    }

    private static void AppendLine(StringBuilder text, string line) =>
        text.Append(line.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ')).Append("\r\n");
}

/// <summary>ログと報告に書く，書き出し 1 回ぶんの中身．作ったあとは変えない．</summary>
internal sealed class ExportSummary
{
    public ExportSummary(AssembledDataset assembled, IReadOnlyList<string> readNotes, long readMilliseconds, long writeMilliseconds)
    {
        Dataset = assembled.Dataset;
        AssembleNotes = assembled.Notes;
        ReadNotes = readNotes;
        ReadMilliseconds = readMilliseconds;
        WriteMilliseconds = writeMilliseconds;
        RecipeCount = Dataset.Buildings.Sum(static building => building.Recipes.Count);
    }

    public DatasetDto Dataset { get; }

    public IReadOnlyList<string> ReadNotes { get; }

    public IReadOnlyList<string> AssembleNotes { get; }

    public long ReadMilliseconds { get; }

    /// <summary>組み立てと，<c>dataset.json</c> の書き込みにかかった時間．</summary>
    public long WriteMilliseconds { get; }

    public int RecipeCount { get; }
}

/// <summary>アイコンの数と，失敗の中身．裏の仕事の中だけで変える（ほかへは <see cref="Copy"/> した写しを渡す）．</summary>
internal sealed class IconTally
{
    // 中身を残すのは，失敗の行と，そのほかの行で，それぞれこの行数まで（数は全部数える）．
    // 分けるのは，失敗が多くても，そのほかの行（古い絵を消せなかったことなど）が残るように
    private const int MaxLines = 20;

    private readonly List<string> _notes = new();
    private int _failureLines;
    private int _otherLines;

    public int Written { get; set; }

    public int Existing { get; set; }

    public int Missing { get; set; }

    public int Failed { get; private set; }

    /// <summary>アイコンの回が終わった（途中でやめた場合を含む）．</summary>
    public bool IsFinished { get; set; }

    public bool IsAborted { get; set; }

    /// <summary>描き直せなかった絵の古いファイルが残っている（残っていれば印を書かず，次の回に全部を描き直す）．</summary>
    public bool HasStaleIcons { get; private set; }

    public IReadOnlyList<string> Notes => _notes;

    /// <summary>ログと報告に書く，数の並び．</summary>
    public string Counts => $"書いた {Written}，すでにあった {Existing}，絵が無い {Missing}，失敗 {Failed}";

    /// <summary>失敗を 1 つ数えて，中身を残す．</summary>
    public void AddFailure(string fileName, Exception exception)
    {
        Failed++;
        if (_failureLines < MaxLines)
        {
            _failureLines++;
            _notes.Add(Describe(fileName, exception));
        }
    }

    /// <summary>描けなかった絵の古いファイルを消せなかったことを残す（失敗の数には入れない）．</summary>
    public void AddStaleIcon(string fileName, Exception exception)
    {
        HasStaleIcons = true;
        AddNote($"{fileName}: 古い絵を消せませんでした", exception);
    }

    /// <summary>失敗の数に入れずに，中身だけを残す．</summary>
    public void AddNote(string subject, Exception exception)
    {
        if (_otherLines < MaxLines)
        {
            _otherLines++;
            _notes.Add(Describe(subject, exception));
        }
    }

    public IconTally Copy()
    {
        var copy = new IconTally
        {
            Written = Written,
            Existing = Existing,
            Missing = Missing,
            Failed = Failed,
            IsFinished = IsFinished,
            IsAborted = IsAborted,
            HasStaleIcons = HasStaleIcons,
            _failureLines = _failureLines,
            _otherLines = _otherLines,
        };
        copy._notes.AddRange(_notes);
        return copy;
    }

    private static string Describe(string subject, Exception exception) =>
        $"{subject}: {exception.GetType().FullName}: {exception.Message}";
}
