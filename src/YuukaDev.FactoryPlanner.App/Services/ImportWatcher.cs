using System.IO;
using System.Windows.Threading;
using YuukaDev.FactoryPlanner.DatasetFormat;

namespace YuukaDev.FactoryPlanner.App.Services;

/// <summary>
/// データセットの置き場所の下の <c>imports</c> に，取り込みのファイルが届くのを見張る．
/// 続けて届いた分はまとめて，作ったスレッドで <see cref="Changed"/> を 1 回上げる．置き場所が無ければ何もしない（作らない）．
/// <see cref="Ensure"/> と <see cref="Dispose"/> は，作ったスレッドから呼ぶ（<see cref="Dispose"/> のあとに <see cref="Changed"/> が上がらないように）．
/// </summary>
internal sealed class ImportWatcher : IDisposable
{
    /// <summary>最後の知らせから，この時間だけ待ってまとめる．</summary>
    public static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(300);

    private readonly string _root;
    private readonly AppLog _log;
    private readonly SynchronizationContext _context;
    private readonly Timer _timer;

    // _watcher と _disposed は，見張りの知らせ（別のスレッド）からも触るので，これで守る
    private readonly Lock _gate = new();
    private FileSystemWatcher? _watcher;
    private bool _disposed;

    /// <summary>作って，見張り始める．</summary>
    /// <param name="datasetsRoot">データセットの置き場所．</param>
    /// <param name="log">ログの書き先．</param>
    public ImportWatcher(string datasetsRoot, AppLog log)
    {
        _root = datasetsRoot;
        _log = log;
        _context = SynchronizationContext.Current ?? new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher);
        _timer = new Timer(_ => _context.Post(_ => Raise(), null));
        Ensure();
    }

    /// <summary>取り込みのファイルが届いた（か，<see cref="Retry"/> を呼んだ）あとに，作ったスレッドで上がる．</summary>
    public event Action? Changed;

    /// <summary>見張っていなくて，置き場所があれば，見張り始める．</summary>
    public void Ensure()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            if (!Directory.Exists(_root))
            {
                Stop();
                return;
            }

            if (_watcher is not null)
            {
                return;
            }

            FileSystemWatcher? watcher = null;
            try
            {
                watcher = new FileSystemWatcher(_root, "*" + FactoryImportFields.FileExtension)
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.FileName,
                };
                watcher.Created += OnArrived;
                watcher.Renamed += OnArrived;
                watcher.Error += OnError;
                watcher.EnableRaisingEvents = true;
                _watcher = watcher;
            }
            catch (Exception e)
            {
                watcher?.Dispose();
                _log.Error($"取り込みのフォルダを見張れません: {_root}", e);
            }
        }
    }

    /// <summary>少し置いて（<see cref="Delay"/>），<see cref="Changed"/> を上げる．</summary>
    public void Retry()
    {
        lock (_gate)
        {
            if (!_disposed)
            {
                _timer.Change(Delay, Timeout.InfiniteTimeSpan);
            }
        }
    }

    /// <summary>見張りをやめる．このあと <see cref="Changed"/> は上がらない．</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            Stop();
            _timer.Dispose();
        }
    }

    // imports の直下の *.json だけ（done へ移した分と，データの書き出しは数えない）
    private void OnArrived(object sender, FileSystemEventArgs e)
    {
        if (e.FullPath.EndsWith(FactoryImportFields.FileExtension, StringComparison.OrdinalIgnoreCase)
            && string.Equals(Path.GetFileName(Path.GetDirectoryName(e.FullPath)), FactoryImportFields.ImportsFolder,
                StringComparison.OrdinalIgnoreCase))
        {
            Retry();
        }
    }

    // 知らせがあふれたか，置き場所が消えた: 見張り直して，取りこぼしが無いように 1 回知らせる
    private void OnError(object sender, ErrorEventArgs e)
    {
        _log.Error($"取り込みのフォルダの見張りが止まりました: {_root}", e.GetException());
        lock (_gate)
        {
            Stop();
        }

        Retry();
    }

    // _gate の中で呼ぶ
    private void Stop()
    {
        _watcher?.Dispose();
        _watcher = null;
    }

    // 作ったスレッドで動く．ここから例外を出すと，アプリが終わるので，ログに書く
    private void Raise()
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            Ensure();
            Changed?.Invoke();
        }
        catch (Exception e)
        {
            _log.Error("取り込みの途中でエラーが起きました", e);
        }
    }
}
