namespace YuukaDev.FactoryPlanner.App.Tests;

public sealed class MainWindowTests
{
    // 窓は，Application なしでも作れる（見せはしない）．
    [Fact]
    public void Window_CanBeCreated()
    {
        Sta.Run(() =>
        {
            var window = new MainWindow();
            try
            {
                Assert.Equal("Factory Planner", window.Title);
            }
            finally
            {
                window.Close();
            }
        });
    }

    // 見本のデータ（dataset.json と，アイコン 19 個）が，EXE に入っている．
    [Fact]
    public void Sample_IsEmbedded()
    {
        var names = typeof(MainWindow).Assembly.GetManifestResourceNames();

        Assert.Contains("sample/dataset.json", names);
        Assert.Equal(19, names.Count(name => name.StartsWith("sample/icons", StringComparison.Ordinal)));
    }
}
