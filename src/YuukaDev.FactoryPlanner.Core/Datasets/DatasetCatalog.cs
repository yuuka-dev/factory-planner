using System.Collections.Immutable;
using YuukaDev.FactoryPlanner.DatasetFormat;

namespace YuukaDev.FactoryPlanner.Core.Datasets;

/// <summary>一覧の 1 件を読めたかどうか．</summary>
public enum DatasetEntryStatus { Ok, TooOld, TooNew, Broken }

/// <summary>
/// 一覧の 1 件（データセットのフォルダ 1 つ）．<c>ThirdPartyModCount</c> は，本体と DLC のほかの MOD の数．
/// 読めなかったものは，<c>GameName</c> がフォルダの名前，MOD の数が 0，時刻が null．
/// <c>Error</c> は，読めなかったものだけが持つ，読み手が投げた例外（説明と <c>InnerException</c> が残る．読めたものは null）．
/// </summary>
public sealed record DatasetEntry(string FolderPath, string FolderName, string GameName, int ThirdPartyModCount,
    DateTimeOffset? ExportedAtUtc, DatasetEntryStatus Status, DatasetException? Error = null);

/// <summary>置いてあるデータセットの一覧．</summary>
public static class DatasetCatalog
{
    /// <summary>
    /// データセットを置くフォルダ（<c>%LOCALAPPDATA%\FactoryPlanner\datasets</c>）．
    /// フォルダの名前は，書き出す側（MOD）と同じ定数から作る．
    /// </summary>
    public static string DefaultRoot =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            DatasetFields.AppFolder, DatasetFields.DatasetsFolder);

    /// <summary>
    /// <paramref name="root"/> の直下の，<c>dataset.json</c> のあるフォルダを，名前の順（大文字・小文字を区別しない）に返す．
    /// <paramref name="root"/> が無ければ空．
    /// </summary>
    public static ImmutableArray<DatasetEntry> List(string root)
    {
        if (!Directory.Exists(root))
        {
            return [];
        }

        return
        [
            .. Directory.EnumerateDirectories(Path.GetFullPath(root))
                .Where(static folder => File.Exists(Path.Combine(folder, DatasetFields.FileName)))
                .OrderBy(static folder => Path.GetFileName(folder), StringComparer.OrdinalIgnoreCase)
                .Select(ReadEntry),
        ];
    }

    private static DatasetEntry ReadEntry(string folderPath)
    {
        var folderName = Path.GetFileName(folderPath);
        try
        {
            var dataset = DatasetReader.Read(folderPath);
            return new DatasetEntry(
                folderPath, folderName, dataset.GameName, dataset.ThirdPartyModCount, dataset.ExportedAtUtc, DatasetEntryStatus.Ok);
        }
        catch (DatasetException e)
        {
            var status = e.Error switch
            {
                DatasetError.TooOld => DatasetEntryStatus.TooOld,
                DatasetError.TooNew => DatasetEntryStatus.TooNew,
                _ => DatasetEntryStatus.Broken,
            };
            return new DatasetEntry(folderPath, folderName, folderName, 0, null, status, e);
        }
    }
}
