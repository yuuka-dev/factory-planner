using System;
using System.IO;
using System.Text;
using System.Threading;

namespace YuukaDev.FactoryPlanner.Export;

/// <summary>
/// 一時ファイルに書いてから置き換えて，ファイルを書く（置き先が書きかけの中身にならないように）．
/// アプリが置き先を開いている最中に呼ぶこともあるので，失敗したら少し待ってやり直す．
/// 待つ間は呼んだスレッドが止まるので，裏のスレッドから呼ぶ．
/// </summary>
public static class AtomicFile
{
    /// <summary>一時ファイルの名前の末尾．置き先の名前のあとに付ける．</summary>
    public const string TempSuffix = ".tmp";

    /// <summary>回数を指定しないときに試す回数（最初の 1 回を含む）．</summary>
    public const int DefaultAttempts = 5;

    /// <summary>間隔を指定しないときの，やり直すまでに待つ時間（ミリ秒）．</summary>
    public const int DefaultRetryDelayMilliseconds = 200;

    /// <summary>既定の回数と間隔で，ファイルを書く．</summary>
    /// <param name="path">置き先．フォルダが無ければ作る．</param>
    /// <param name="bytes">中身．</param>
    public static void WriteAllBytes(string path, byte[] bytes) =>
        WriteAllBytes(path, bytes, DefaultAttempts, DefaultRetryDelayMilliseconds);

    /// <summary>
    /// ファイルを書く．<see cref="IOException"/> か <see cref="UnauthorizedAccessException"/> で失敗したら，
    /// 一時ファイルを消し，待ってからやり直す．最後も失敗したら，置き先は変えずに，その例外を出す．
    /// </summary>
    /// <param name="path">置き先．フォルダが無ければ作る．</param>
    /// <param name="bytes">中身．</param>
    /// <param name="attempts">合わせて何回まで試すか．1 以下なら 1 回だけ．</param>
    /// <param name="retryDelayMilliseconds">やり直すまでに待つ時間（ミリ秒）．0 以下なら待たない．</param>
    /// <exception cref="ArgumentException"><paramref name="path"/> が null か空．</exception>
    /// <exception cref="ArgumentNullException"><paramref name="bytes"/> が null．</exception>
    public static void WriteAllBytes(string path, byte[] bytes, int attempts, int retryDelayMilliseconds)
    {
        if (string.IsNullOrEmpty(path))
        {
            throw new ArgumentException("置き先のパスがありません．", nameof(path));
        }

        if (bytes is null)
        {
            throw new ArgumentNullException(nameof(bytes));
        }

        var folder = Path.GetDirectoryName(Path.GetFullPath(path));
        if (folder is not null)
        {
            Directory.CreateDirectory(folder);
        }

        var temp = path + TempSuffix;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                WriteToDisk(temp, bytes);
                MoveIntoPlace(temp, path);
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                TryDelete(temp);
                if (attempt >= attempts)
                {
                    throw;
                }

                // 0 以下は待たない（Thread.Sleep は，-1 だと無限に待ち，ほかの負の値だと例外を出す）．
                if (retryDelayMilliseconds > 0)
                {
                    Thread.Sleep(retryDelayMilliseconds);
                }
            }
        }
    }

    /// <summary>既定の回数と間隔で，文字列を BOM なしの UTF-8 で書く．</summary>
    /// <param name="path">置き先．フォルダが無ければ作る．</param>
    /// <param name="text">中身．</param>
    public static void WriteAllText(string path, string text) =>
        WriteAllText(path, text, DefaultAttempts, DefaultRetryDelayMilliseconds);

    /// <summary>
    /// 文字列を BOM なしの UTF-8 で書く．やり直し方は <see cref="WriteAllBytes(string, byte[], int, int)"/> と同じ．
    /// </summary>
    /// <param name="path">置き先．フォルダが無ければ作る．</param>
    /// <param name="text">中身．</param>
    /// <param name="attempts">合わせて何回まで試すか．1 以下なら 1 回だけ．</param>
    /// <param name="retryDelayMilliseconds">やり直すまでに待つ時間（ミリ秒）．0 以下なら待たない．</param>
    /// <exception cref="ArgumentException"><paramref name="path"/> が null か空．</exception>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> が null．</exception>
    public static void WriteAllText(string path, string text, int attempts, int retryDelayMilliseconds)
    {
        if (text is null)
        {
            throw new ArgumentNullException(nameof(text));
        }

        // GetBytes は BOM を付けない．
        WriteAllBytes(path, Encoding.UTF8.GetBytes(text), attempts, retryDelayMilliseconds);
    }

    private static void WriteToDisk(string temp, byte[] bytes)
    {
        // Create は，前の書き込みの残りがあれば切り詰める．
        using var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None);
        stream.Write(bytes, 0, bytes.Length);
        // 置き換える前にディスクまで流す（直後に電源が落ちても，置き先が空にならないように）．
        stream.Flush(true);
    }

    private static void MoveIntoPlace(string temp, string path)
    {
        if (File.Exists(path))
        {
            File.Replace(temp, path, null);
        }
        else
        {
            File.Move(temp, path);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // 消せなくても構わない（次の書き込みが上書きする）．ここで例外を出すと，元の失敗が隠れる．
        }
    }
}
