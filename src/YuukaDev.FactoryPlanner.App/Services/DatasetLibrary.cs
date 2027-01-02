using System.Collections.Immutable;
using System.IO;
using System.Text;
using YuukaDev.FactoryPlanner.Core.Datasets;
using YuukaDev.FactoryPlanner.DatasetFormat;

namespace YuukaDev.FactoryPlanner.App.Services;

/// <summary>上の一覧の 1 件．</summary>
internal sealed record DatasetChoice(string FolderPath, string GameName, int ThirdPartyModCount,
    DateTimeOffset? ExportedAtUtc, DatasetEntryStatus Status, bool IsSample)
{
    /// <summary>読めて，使えるか．</summary>
    public bool IsUsable => Status == DatasetEntryStatus.Ok;
}

/// <summary>データセットの置き場所を見る．どのメソッドも例外を出さない（失敗はログに書く）．</summary>
internal sealed class DatasetLibrary
{
    /// <summary>見本を取り出すフォルダの名前．</summary>
    public const string SampleFolderName = "sample-factory";

    // EXE に入れた見本のリソースの名前の頭．残りが，フォルダの中での場所
    private const string SampleResourcePrefix = "sample/";

    private readonly AppPaths _paths;
    private readonly AppLog _log;

    // ログに書いた，読めなかったもの（フォルダと説明）．起動している間は，同じものを 2 度書かない
    private readonly HashSet<(string Folder, string Message)> _reported = [];

    /// <summary>置き場所と，ログの書き先を指定して作る．</summary>
    public DatasetLibrary(AppPaths paths, AppLog log)
    {
        _paths = paths;
        _log = log;
    }

    /// <summary>置き場所．</summary>
    public AppPaths Paths => _paths;

    /// <summary><see cref="AppPaths.DatasetsRoot"/> の下（名前の順）．取り出してあれば，最後に見本．</summary>
    public ImmutableArray<DatasetChoice> List() =>
        [.. ListRoot(_paths.DatasetsRoot, isSample: false), .. ListRoot(_paths.SampleRoot, isSample: true)];

    /// <summary>読む．読めなければ null．</summary>
    public Dataset? Load(string folderPath)
    {
        try
        {
            return DatasetReader.Read(folderPath);
        }
        catch (Exception e)
        {
            _log.Error($"データが読めません: {folderPath}", e);
            return null;
        }
    }

    /// <summary>見本を <c>&lt;SampleRoot&gt;\sample-factory\</c> に取り出して（あれば上書き），その 1 件を返す．失敗は null．</summary>
    public DatasetChoice? ExtractSample()
    {
        var folder = Path.Combine(_paths.SampleRoot, SampleFolderName);
        try
        {
            WriteSample(folder);
            var dataset = DatasetReader.Read(folder);
            return new DatasetChoice(folder, dataset.GameName, dataset.ThirdPartyModCount, dataset.ExportedAtUtc,
                DatasetEntryStatus.Ok, IsSample: true);
        }
        catch (Exception e)
        {
            _log.Error($"見本のデータが取り出せません: {folder}", e);
            return null;
        }
    }

    /// <summary>
    /// 置いてあるものが変わったかを，中身を読まずに見るための文字列．同じなら，変わっていない．
    /// データセットのフォルダごとに，名前と，直下のファイルの更新時刻のいちばん新しいものを並べる．
    /// 失敗したら空文字（窓が前に出るたびに呼ぶので，ログは書かない）．
    /// </summary>
    public string Signature()
    {
        try
        {
            var text = new StringBuilder();
            AppendSignature(text, "datasets", _paths.DatasetsRoot);
            AppendSignature(text, "sample", _paths.SampleRoot);
            return text.ToString();
        }
        catch (Exception)
        {
            return "";
        }
    }

    private IEnumerable<DatasetChoice> ListRoot(string root, bool isSample)
    {
        ImmutableArray<DatasetEntry> entries;
        try
        {
            entries = DatasetCatalog.List(root);
        }
        catch (Exception e)
        {
            _log.Error($"データの一覧が作れません: {root}", e);
            return [];
        }

        foreach (var entry in entries)
        {
            if (entry.Error is { } error && _reported.Add((entry.FolderPath, error.Message)))
            {
                _log.Error($"データが読めません: {entry.FolderPath}", error);
            }
        }

        return entries.Select(entry => new DatasetChoice(
            entry.FolderPath, entry.GameName, entry.ThirdPartyModCount, entry.ExportedAtUtc, entry.Status, isSample));
    }

    // 見本のリソースをフォルダに書く．dataset.json は最後に書く（途中で止まっても，読める見本に見えないように）
    private static void WriteSample(string folder)
    {
        var datasetFile = Path.Combine(folder, DatasetFields.FileName);
        Directory.CreateDirectory(folder);
        File.Delete(datasetFile);   // 前の回のものを残したまま途中で止まると，読める見本に見える

        var assembly = typeof(DatasetLibrary).Assembly;
        var resources = assembly.GetManifestResourceNames()
            .Where(static name => name.StartsWith(SampleResourcePrefix, StringComparison.Ordinal))
            // 区切りは / と \ の両方がありうる（GetFullPath で \ にそろう）
            .Select(name => (Name: name, Target: Path.GetFullPath(Path.Combine(folder, name[SampleResourcePrefix.Length..]))))
            .OrderBy(resource => string.Equals(resource.Target, datasetFile, StringComparison.OrdinalIgnoreCase));
        foreach (var (name, target) in resources)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using var source = assembly.GetManifestResourceStream(name)!;
            using var destination = File.Create(target);
            source.CopyTo(destination);
        }
    }

    // 1 つのフォルダを 1 行にする（区切りの | と改行は，ファイルの名前に使えないので，紛れない）
    private static void AppendSignature(StringBuilder text, string area, string root)
    {
        if (!Directory.Exists(root))
        {
            return;
        }

        var folders = Directory.EnumerateDirectories(root)
            .Where(static folder => File.Exists(Path.Combine(folder, DatasetFields.FileName)))
            .OrderBy(static folder => Path.GetFileName(folder), StringComparer.OrdinalIgnoreCase);
        foreach (var folder in folders)
        {
            var newest = Directory.EnumerateFiles(folder).Max(static file => File.GetLastWriteTimeUtc(file));
            text.Append(area).Append('|').Append(Path.GetFileName(folder)).Append('|').Append(newest.Ticks).Append('\n');
        }
    }
}
