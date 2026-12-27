namespace YuukaDev.FactoryPlanner.App.Tests;

/// <summary>
/// 見本のデータ（<c>tests/data/sample</c>．架空の小さなデータセット）を使う，テスト用の補助．
/// </summary>
public static class SampleData
{
    /// <summary>見本のデータのフォルダ（テストの出力の <c>sample</c>）．このフォルダの中身は変えないこと（ほかのテストも読む）．</summary>
    public static string Folder { get; } = Path.Combine(AppContext.BaseDirectory, "sample");

    /// <summary>見本のデータを読む．</summary>
    /// <returns>読んだデータセット（<c>FolderPath</c> は <see cref="Folder"/>）．</returns>
    public static Dataset Load() => DatasetReader.Read(Folder);

    /// <summary>
    /// 見本のデータを，<c>&lt;datasetsRoot&gt;\&lt;folderName&gt;\</c> へ写す（<c>dataset.json</c> と <c>icons</c>）．
    /// 書き換えて使うテストは，こちらの写しを書き換える．
    /// </summary>
    /// <param name="datasetsRoot">データセットの置き場所（無ければ作る）．</param>
    /// <param name="folderName">写し先のフォルダの名前．</param>
    /// <returns>写したフォルダの場所．</returns>
    public static string CopyTo(string datasetsRoot, string folderName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(datasetsRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(folderName);

        var target = Path.Combine(datasetsRoot, folderName);
        foreach (var source in Directory.EnumerateFiles(Folder, "*", SearchOption.AllDirectories))
        {
            var destination = Path.Combine(target, Path.GetRelativePath(Folder, source));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(source, destination, overwrite: true);
        }

        return target;
    }
}
