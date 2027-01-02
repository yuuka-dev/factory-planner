using System.IO;
using System.Text;
using YuukaDev.FactoryPlanner.Core.Imports;
using YuukaDev.FactoryPlanner.DatasetFormat;

namespace YuukaDev.FactoryPlanner.App.Services;

/// <summary><see cref="ImportInbox.Take"/> の結果の種類．</summary>
internal enum ImportTakeStatus
{
    /// <summary>取って，読めた．</summary>
    Taken,

    /// <summary>読めないファイルだったので，名前を変えてよけた．</summary>
    Bad,

    /// <summary>もう無いか，ほかが開いているので取れなかった（開いているだけなら，ファイルはそのまま残る）．</summary>
    Gone,
}

/// <summary>取り込みのファイル 1 つを取った結果．</summary>
/// <param name="Status">結果の種類．</param>
/// <param name="Import">読んだ中身．<see cref="ImportTakeStatus.Taken"/> のときだけ．</param>
internal sealed record ImportTakeResult(ImportTakeStatus Status, FactoryImport? Import);

/// <summary>
/// データセットの <c>imports</c> に届いた取り込みのファイルを受け取る．どのメソッドも例外を出さない（失敗はログに書く）．
/// フォルダは，取るファイルがあるときのほかは作らない．
/// </summary>
internal sealed class ImportInbox
{
    /// <summary><c>done</c> に残すファイルの数．</summary>
    public const int MaxDone = 20;

    // 読めないファイルの名前の後ろに付ける
    private const string BadSuffix = ".bad";

    private readonly AppPaths _paths;
    private readonly AppLog _log;

    /// <summary>置き場所と，ログの書き先を指定して作る．</summary>
    public ImportInbox(AppPaths paths, AppLog log)
    {
        _paths = paths;
        _log = log;
    }

    /// <summary>データセットの <c>imports</c> の直下の <c>*.json</c>（名前の順）．無ければ空．</summary>
    public IReadOnlyList<string> Pending(string datasetFolder) =>
        Files(Path.Combine(datasetFolder, FactoryImportFields.ImportsFolder));

    /// <summary>
    /// ファイルを <c>done</c> へ移して確保し，読む．読めなければ，<c>imports</c> に <c>.bad</c> を付けた名前でよける．
    /// 同じファイルを同時に取りに来ても（アプリを 2 つ起動したときなど），取れるのは 1 つだけ．
    /// </summary>
    /// <param name="filePath"><see cref="Pending"/> が返したファイル．</param>
    public ImportTakeResult Take(string filePath)
    {
        var gone = new ImportTakeResult(ImportTakeStatus.Gone, null);
        try
        {
            var imports = Path.GetDirectoryName(Path.GetFullPath(filePath))!;
            var done = Path.Combine(imports, FactoryImportFields.DoneFolder);

            // 移すだけでは，2 つが同時に移すと両方とも成功することがあるので，先に独り占めで開く
            // （読むのは自分だけで，名前の変更と消すことは許す）．ほかが開いていれば，ここで失敗する
            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Delete);
            Directory.CreateDirectory(done);
            var claimed = MoveToUnused(filePath, done, Path.GetFileName(filePath), "");

            FactoryImport import;
            try
            {
                using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                import = FactoryImportReader.Read(reader.ReadToEnd());
            }
            catch (Exception e)
            {
                _log.Error($"取り込みのファイルが読めません: {filePath}", e);
                SetAside(claimed, imports, Path.GetFileName(filePath));
                return new ImportTakeResult(ImportTakeStatus.Bad, null);
            }

            TrimDone(done);
            return new ImportTakeResult(ImportTakeStatus.Taken, import);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return gone;
        }
        catch (Exception e) when (IsFileFailure(e))
        {
            _log.Error($"取り込みのファイルを取れません: {filePath}", e);
            return gone;
        }
    }

    /// <summary>開いているもの以外で，取り込みが届いているデータセットのフォルダ（名前の順）．</summary>
    /// <param name="openDatasetFolder">開いているデータセットのフォルダ．無ければ null．</param>
    public IReadOnlyList<string> OtherGamesWithPending(string? openDatasetFolder)
    {
        try
        {
            if (!Directory.Exists(_paths.DatasetsRoot))
            {
                return [];
            }

            var open = openDatasetFolder is null
                ? null
                : Path.TrimEndingDirectorySeparator(Path.GetFullPath(openDatasetFolder));
            return
            [
                .. Directory.EnumerateDirectories(_paths.DatasetsRoot)
                    .Where(folder => !string.Equals(folder, open, StringComparison.OrdinalIgnoreCase)
                        && File.Exists(Path.Combine(folder, DatasetFields.FileName))
                        && Pending(folder).Count > 0)
                    .Order(StringComparer.OrdinalIgnoreCase),
            ];
        }
        catch (Exception e) when (IsFileFailure(e))
        {
            _log.Error($"取り込みを探せません: {_paths.DatasetsRoot}", e);
            return [];
        }
    }

    // フォルダの直下の *.json（名前の順）
    private IReadOnlyList<string> Files(string folder)
    {
        try
        {
            if (!Directory.Exists(folder))
            {
                return [];
            }

            return
            [
                .. Directory.EnumerateFiles(folder)
                    .Where(static file => file.EndsWith(FactoryImportFields.FileExtension, StringComparison.OrdinalIgnoreCase))
                    .Order(StringComparer.OrdinalIgnoreCase),
            ];
        }
        catch (Exception e) when (IsFileFailure(e))
        {
            _log.Error($"取り込みのフォルダが見られません: {folder}", e);
            return [];
        }
    }

    // source を folder へ移す．同じ名前があれば，-2，-3 … を付ける（上書きしない）．移した先を返す
    private static string MoveToUnused(string source, string folder, string name, string suffix)
    {
        var target = Path.Combine(folder, name + suffix);
        for (var number = 2; File.Exists(target) || Directory.Exists(target); number++)
        {
            target = Path.Combine(folder, suffix.Length == 0
                ? $"{Path.GetFileNameWithoutExtension(name)}-{number}{Path.GetExtension(name)}"
                : $"{name}-{number}{suffix}");
        }

        File.Move(source, target);
        return target;
    }

    // 読めないファイルを，次に読まない名前にして imports に戻す．できなければ done に残る（どちらでも，もう読まない）
    private void SetAside(string claimed, string imports, string name)
    {
        try
        {
            MoveToUnused(claimed, imports, name, BadSuffix);
        }
        catch (Exception e) when (IsFileFailure(e))
        {
            _log.Error($"読めない取り込みのファイルをよけられません: {claimed}", e);
        }
    }

    // 名前の新しい順に MaxDone 個だけ残す
    private void TrimDone(string done)
    {
        foreach (var file in Files(done).Reverse().Skip(MaxDone))
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception e) when (IsFileFailure(e))
            {
                _log.Error($"取り込み終えたファイルを消せません: {file}", e);
            }
        }
    }

    private static bool IsFileFailure(Exception e) =>
        e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;
}
