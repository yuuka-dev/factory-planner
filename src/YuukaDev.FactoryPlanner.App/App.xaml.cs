using System.Windows;
using System.Windows.Threading;
using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.App.Services;
using YuukaDev.FactoryPlanner.App.Shell;
using YuukaDev.FactoryPlanner.App.State;

namespace YuukaDev.FactoryPlanner.App;

/// <summary>
/// アプリの入口．<see cref="Application"/> は 1 つのプロセスに 1 つしか作れないので，テストでは作らない．
/// </summary>
public partial class App : Application
{
    private AppLog? _log;
    private bool _failed;

    /// <inheritdoc />
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandledException;
        try
        {
            Start(e.Args.Length > 0 ? e.Args[0] : null);
        }
        catch (Exception exception)
        {
            Fail(exception);
        }
    }

    /// <summary>
    /// Windows の終了・再起動・サインアウト．未保存の計画があれば，窓は出さずに終了を止める
    /// （終了の中では，窓を閉じる側の「取消」が効かないため．Windows が，このアプリが終了を妨げていると出し，戻って保存できる）．
    /// </summary>
    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        base.OnSessionEnding(e);
        if (MainWindow is MainWindow window && window.HasUnsavedChanges())
        {
            e.Cancel = true;
        }
    }

    // 部品を組み立てて，窓を出す
    private void Start(string? fileToOpen)
    {
        var paths = AppPaths.Default;
        _log = new AppLog(paths);
        var settings = new SettingsStore(paths, _log);
        var library = new DatasetLibrary(paths, _log);
        var state = new PlannerState(Loc.Instance);
        var dialogs = new WindowsDialogs(() => MainWindow, Loc.Instance);
        var viewModel = new MainViewModel(state, library, settings, IconCache.Shared, _log, dialogs);
        viewModel.Start(fileToOpen);

        var window = new MainWindow(viewModel);
        window.ApplyPlacement(viewModel.InitialPlacement, new Rect(SystemParameters.VirtualScreenLeft,
            SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight));
        MainWindow = window;
        window.Show();
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        Fail(e.Exception);
    }

    // 予期しないエラー: ログに書き，1 回だけ知らせて，終了する
    private void Fail(Exception exception)
    {
        _log?.Error("予期しないエラー", exception);
        if (_failed)
        {
            // 知らせている間や，終了の途中で起きたもの
            return;
        }

        _failed = true;
        MessageBox.Show(Loc.Instance.Format("error.fatal", _log?.CurrentFile ?? ""), Loc.Instance["app.title"],
            MessageBoxButton.OK, MessageBoxImage.Error);
        Shutdown(1);
    }
}
