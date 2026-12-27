using System.Windows;

namespace YuukaDev.FactoryPlanner.App;

/// <summary>
/// アプリの入口．<see cref="Application"/> は 1 つのプロセスに 1 つしか作れないので，テストでは作らない．
/// </summary>
public partial class App : Application
{
    /// <inheritdoc />
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // 起動の中身（設定，データ，画面の裏側の組み立て）は，窓の枠を作るときに入れる．
        new MainWindow().Show();
    }
}
