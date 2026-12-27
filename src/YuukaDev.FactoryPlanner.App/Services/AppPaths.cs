using System.IO;
using YuukaDev.FactoryPlanner.Core.Datasets;
using YuukaDev.FactoryPlanner.DatasetFormat;

namespace YuukaDev.FactoryPlanner.App.Services;

/// <summary>アプリが使うフォルダとファイルの場所．テストは，根を一時フォルダにして作る．</summary>
internal sealed class AppPaths
{
    /// <summary>根のフォルダを指定して作る．</summary>
    /// <param name="root">根のフォルダ．絶対パスに直して持つ．</param>
    public AppPaths(string root) => Root = Path.GetFullPath(root);

    /// <summary>
    /// 本物の場所（<c>%LOCALAPPDATA%\FactoryPlanner</c>）．<see cref="DatasetsRoot"/> は <see cref="DatasetCatalog.DefaultRoot"/> と同じになる．
    /// テストからは使わない．
    /// </summary>
    public static AppPaths Default { get; } = new(Path.GetDirectoryName(DatasetCatalog.DefaultRoot)!);

    /// <summary>根のフォルダ．</summary>
    public string Root { get; }

    /// <summary>MOD が書き出すデータセットの置き場所．</summary>
    public string DatasetsRoot => Path.Combine(Root, DatasetFields.DatasetsFolder);

    /// <summary>EXE に入れた見本を取り出す場所．</summary>
    public string SampleRoot => Path.Combine(Root, "sample");

    /// <summary>設定のファイル．</summary>
    public string SettingsFile => Path.Combine(Root, "settings.json");

    /// <summary>ログのフォルダ．</summary>
    public string LogsFolder => Path.Combine(Root, "logs");
}
