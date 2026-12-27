using System.Globalization;
using System.IO;
using System.Text;

namespace YuukaDev.FactoryPlanner.App.Services;

/// <summary>ログ．どのメソッドも例外を出さない（書けなければ，あきらめる）．どのスレッドから呼んでもよい．</summary>
internal sealed class AppLog
{
    /// <summary>残すログのファイルの数（今日のものを含む）．</summary>
    public const int MaxFiles = 10;

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly AppPaths _paths;
    private readonly Func<DateTime> _now;
    private readonly Lock _gate = new();
    private bool _trimmed;

    /// <summary>置き場所と，時計を指定して作る．</summary>
    /// <param name="paths">置き場所．</param>
    /// <param name="now">いまの時刻（テストで日付を決めるため．既定は <see cref="DateTime.Now"/>）．</param>
    public AppLog(AppPaths paths, Func<DateTime>? now = null)
    {
        _paths = paths;
        _now = now ?? (static () => DateTime.Now);
    }

    /// <summary>いま書く先のファイル（<c>app-yyyyMMdd.log</c>）．</summary>
    public string CurrentFile => FileFor(_now());

    /// <summary>ふつうの出来事を書く．</summary>
    public void Info(string message) => Write("INFO", message, null);

    /// <summary>失敗を書く．例外があれば，次の行から中身を書く．</summary>
    public void Error(string message, Exception? exception = null) => Write("ERROR", message, exception);

    private string FileFor(DateTime time) =>
        Path.Combine(_paths.LogsFolder, $"app-{time.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}.log");

    private void Write(string level, string message, Exception? exception)
    {
        try
        {
            // 同時に書くと，ファイルの共有の違反で行が消えるので，1 つずつにする
            lock (_gate)
            {
                var time = _now();
                var file = FileFor(time);
                Directory.CreateDirectory(_paths.LogsFolder);
                if (!_trimmed)
                {
                    DeleteOldFiles(file);
                    _trimmed = true;
                }

                var text = new StringBuilder()
                    .Append(time.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture))
                    .Append(" [").Append(level).Append("] ").Append(message).Append('\n');
                if (exception is not null)
                {
                    text.Append(exception).Append('\n');
                }

                File.AppendAllText(file, text.ToString().ReplaceLineEndings("\r\n"), Utf8);
            }
        }
        catch (Exception)
        {
            // ログが書けないことで，アプリを止めない
        }
    }

    // 今日のもの（current）を含めて MaxFiles 個になるように，名前の古い順に消す．今日のものは消さない
    private void DeleteOldFiles(string current)
    {
        var others = Directory.EnumerateFiles(_paths.LogsFolder, "app-*.log")
            .Where(file => !string.Equals(file, current, StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
        foreach (var file in others.Take(Math.Max(0, others.Count - (MaxFiles - 1))))
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // 消せなくても，続ける
            }
        }
    }
}
