using System.IO;
using System.Text;
using System.Text.RegularExpressions;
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

    /// <summary>もう無い（ほかが取った，消された）．</summary>
    Gone,

    /// <summary>ほかが開いている（共有の違反）．ファイルはそのまま残るので，少し置けば取れることがある．</summary>
    Locked,

    /// <summary>ファイルはあるのに，<c>done</c> へ移せない（権限が無いなど）．ファイルはそのまま残る．</summary>
    Stuck,
}

/// <summary>取り込みのファイル 1 つを取った結果．</summary>
/// <param name="Status">結果の種類．</param>
/// <param name="Import">読んだ中身．<see cref="ImportTakeStatus.Taken"/> のときだけ．</param>
internal sealed record ImportTakeResult(ImportTakeStatus Status, FactoryImport? Import);

/// <summary>
/// データセットの <c>imports</c> に届いた取り込みのファイルを受け取る．どのメソッドも例外を出さない（失敗はログに書く）．
/// フォルダは，取るファイルがあるときのほかは作らない．
/// </summary>
internal sealed partial class ImportInbox
{
    /// <summary><c>done</c> に残すファイルの数．</summary>
    public const int MaxDone = 20;

    /// <summary><c>imports</c> に残す，よけた（<c>.bad</c> の）ファイルの数．</summary>
    public const int MaxBad = 20;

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
        var locked = new ImportTakeResult(ImportTakeStatus.Locked, null);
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

            KeepNewest(Files(done), MaxDone);
            return new ImportTakeResult(ImportTakeStatus.Taken, import);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return gone;
        }
        catch (IOException e) when (IsSharingViolation(e))
        {
            // MOD が置いた直後は，ウイルス対策や同期のソフトが開いていることがある
            _log.Info($"取り込みのファイルは，ほかのプログラムが使用中です: {filePath}");
            return locked;
        }
        catch (Exception e) when (IsFileFailure(e))
        {
            _log.Error($"取り込みのファイルを取れません: {filePath}", e);
            return File.Exists(filePath) ? new ImportTakeResult(ImportTakeStatus.Stuck, null) : gone;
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
    private IReadOnlyList<string> Files(string folder) => Files(folder,
        static file => file.EndsWith(FactoryImportFields.FileExtension, StringComparison.OrdinalIgnoreCase));

    // フォルダの直下の，当てはまるファイル（名前の順）
    private IReadOnlyList<string> Files(string folder, Func<string, bool> matches)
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
                    .Where(matches)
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

        // 消すのは，ここで付ける形の名前だけ
        KeepNewest(Files(imports, static file => BadName().IsMatch(file)), MaxBad);
    }

    // 名前の順に並んだファイルを，新しい順に count 個だけ残す
    private void KeepNewest(IReadOnlyList<string> files, int count)
    {
        foreach (var file in files.Reverse().Skip(count))
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception e) when (IsFileFailure(e))
            {
                _log.Error($"取り込みの古いファイルを消せません: {file}", e);
            }
        }
    }

    private static bool IsFileFailure(Exception e) =>
        e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;

    // ほかが開いているための失敗（ERROR_SHARING_VIOLATION と ERROR_LOCK_VIOLATION）
    private static bool IsSharingViolation(IOException e) => (e.HResult & 0xFFFF) is 32 or 33;

    // よけたファイルの名前（a.json.bad と，重なったときの a.json-2.bad）
    [GeneratedRegex(@"\.json(-\d+)?\.bad$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BadName();
}
