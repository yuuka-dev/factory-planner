namespace YuukaDev.FactoryPlanner.App.Tests;

/// <summary>ソースのファイルを読むテストのための，リポジトリの中の場所．</summary>
internal static class RepositoryPaths
{
    /// <summary>テストの出力から上へたどって，<c>FactoryPlanner.slnx</c> のあるフォルダ．</summary>
    public static string Root { get; } = FindRoot();

    /// <summary>アプリのプロジェクトのフォルダ．</summary>
    public static string AppSource { get; } = Path.Combine(Root, "src", "YuukaDev.FactoryPlanner.App");

    private static string FindRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "FactoryPlanner.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException($"FactoryPlanner.slnx が，テストの出力の上に見つかりません: {AppContext.BaseDirectory}");
    }
}
