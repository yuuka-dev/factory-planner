using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using YuukaDev.FactoryPlanner.DatasetFormat;

namespace YuukaDev.FactoryPlanner.Export;

/// <summary>
/// 書き出しの進行役が，ゲームの側に頼むこと．どのメンバーもメインスレッド（<see cref="ExportPump.OnFrame"/> の中）で呼ぶ．
/// </summary>
public interface IExportHost
{
    /// <summary>ゲームの値を読む．返したものは裏の仕事で読むので，返したあとは変えない．</summary>
    RawSnapshot ReadSnapshot();

    /// <summary>ゲームの中の絵を PNG にする．絵が無ければ null．返した配列は裏の仕事で書くので，返したあとは変えない．</summary>
    /// <param name="sourcePath">ゲームの中の絵の場所．</param>
    byte[]? RenderIcon(string sourcePath);

    /// <summary>ログに書く．</summary>
    void Info(string message);

    /// <summary>失敗をログに書く．</summary>
    void Error(Exception exception, string message);
}

/// <summary><see cref="ExportPump"/> の設定．</summary>
public sealed class ExportPumpOptions
{
    /// <summary>アイコンの画像の長辺（ピクセル）の既定．</summary>
    public const int DefaultIconMaxSide = 128;

    /// <summary>データセットを置くフォルダ（絶対パス）．この下に，ゲームの名前のフォルダを作る．</summary>
    public string DatasetsRoot { get; set; } = "";

    /// <summary>解放の変化が来なくなってから，書き出すまでの時間（ミリ秒）．</summary>
    public int QuietMilliseconds { get; set; } = 3000;

    /// <summary>1 フレームに描くアイコンの数の上限．1 より小さければ 1 とする．</summary>
    public int IconsPerFrame { get; set; } = 2;

    /// <summary>
    /// その回にまだ 1 つも描けていないのに，これだけ続けて失敗したら，やめる．
    /// 「描けた」は，<see cref="IExportHost.RenderIcon"/> が例外を出さずに戻ったこと（絵でも null でも）．
    /// </summary>
    public int MaxConsecutiveIconFailures { get; set; } = 50;

    /// <summary>印に入れる，絵の長辺．絵を縮めるのは <see cref="IExportHost"/> の側．</summary>
    public int IconMaxSide { get; set; } = DefaultIconMaxSide;

    /// <summary><c>dataset.json</c>，印，報告を書くときに試す回数．</summary>
    public int WriteAttempts { get; set; } = AtomicFile.DefaultAttempts;

    /// <summary><c>dataset.json</c>，印，報告の書き込みをやり直すまでに待つ時間（ミリ秒）．</summary>
    public int WriteRetryDelayMilliseconds { get; set; } = AtomicFile.DefaultRetryDelayMilliseconds;

    /// <summary>書き出した時刻の取り方．</summary>
    public Func<DateTime> UtcNow { get; set; } = () => DateTime.UtcNow;
}

/// <summary>
/// いつゲームの値を読み，いつ書くかを決める進行役．ゲームを待たせないように，読み取りと絵の描画だけをメインスレッドで行い，
/// 組み立てと書き込みは裏の仕事にする．
/// </summary>
/// <remarks>
/// 状態（何もしていない・<c>dataset.json</c> を書いている・アイコンを書いている）は同時に 1 つで，
/// <see cref="OnFrame"/> の中でだけ変える．裏の仕事は結果を「知らせ」として列に入れ，次の <see cref="OnFrame"/> が取り出して実行する．
/// </remarks>
public sealed class ExportPump
{
    private const string ReadFailedMessage = "FactoryPlannerExport: ゲームの値を読めませんでした．この回の書き出しをあきらめます．";
    private const string WriteFailedMessage = "FactoryPlannerExport: 書き出しに失敗しました．前回のデータは，そのまま残っています．";
    private const string ReportFailedMessage = "FactoryPlannerExport: 報告のファイル（export-report.txt）を書けませんでした．";
    private const string IconsSkippedMessage = "FactoryPlannerExport: アイコンを書き出せませんでした（この回は飛ばします）．";

    private readonly ExportPumpOptions _options;
    private readonly string _root;   // 確かめた値を持つ（あとで設定を変えられても，確かめていない場所には書かない）
    private readonly IExportHost _host;
    private readonly IBackgroundWorker _worker;

    // 裏からの知らせ．_noticeGate の lock の中で読み書きする
    private readonly object _noticeGate = new();
    private readonly Queue<Action> _notices = new();

    // どのスレッドからも触る
    private int _changes;            // NotifyUnlockChanged の回数（Interlocked で読み書きする）
    private volatile bool _stopped;

    // メインスレッドだけが触る
    private State _state = State.Idle;
    private bool _started;           // 1 回目の書き出しを始めた
    private bool _datasetWritten;    // dataset.json を書けたことがある（アイコンを付けるのは，初めて書けた回だけ）
    private int _seenChanges;        // 前に見た変化の数
    private int _exportedChanges;    // 書き出したことにした変化の数
    private long _lastChangeAt;      // 最後の変化を見た時刻
    private IconRun? _icons;         // アイコンを書いている間だけ

    // 裏の仕事だけが触る
    private IconTally _lastIcons = new();   // 報告に書く，直前のアイコンの結果

    /// <summary>進行役を作る．最初の <see cref="OnFrame"/> で，1 回目の書き出しを始める．</summary>
    /// <param name="options">設定．</param>
    /// <param name="host">ゲームの側．</param>
    /// <param name="worker">組み立てと書き込みを任せる，裏の係．</param>
    /// <exception cref="ArgumentNullException">引数が null．</exception>
    /// <exception cref="ArgumentException">置き場所（<see cref="ExportPumpOptions.DatasetsRoot"/>）が空か，相対パス．</exception>
    public ExportPump(ExportPumpOptions options, IExportHost host, IBackgroundWorker worker)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _worker = worker ?? throw new ArgumentNullException(nameof(worker));
        _root = options.DatasetsRoot;
        if (string.IsNullOrEmpty(_root) || !Path.IsPathRooted(_root))
        {
            // 相対パスのまま進むと，ゲームのフォルダの中に書いてしまう
            throw new ArgumentException("データセットを置くフォルダは，絶対パスで指定してください．", nameof(options));
        }
    }

    private enum State
    {
        Idle,
        WritingDataset,
        WritingIcons,
    }

    /// <summary>
    /// 1 回目の書き出しを始めたあとで，進行中の書き出しも，アイコンも，待っている変化も無いか．
    /// <see cref="OnFrame"/> と同じスレッドで読む．
    /// </summary>
    public bool IsIdle => _started && _state == State.Idle && ReadChanges() == _exportedChanges;

    /// <summary>解放の状態が変わったことを知らせる．どのスレッドから呼んでもよい．</summary>
    public void NotifyUnlockChanged()
    {
        if (!_stopped)
        {
            Interlocked.Increment(ref _changes);
        }
    }

    /// <summary>進行をやめる．どのスレッドから呼んでもよい．裏に渡してある仕事は，そのまま済む．</summary>
    public void Stop() => _stopped = true;

    /// <summary>進行を 1 フレームぶん進める．メインスレッドから毎フレーム呼ぶ．例外は外へ出さない．</summary>
    /// <param name="nowMilliseconds">いまの時刻（ミリ秒）．増えていく値なら，起点は問わない．</param>
    public void OnFrame(long nowMilliseconds)
    {
        if (_stopped)
        {
            return;
        }

        try
        {
            RunNotices();

            var changes = ReadChanges();
            if (changes != _seenChanges)
            {
                _seenChanges = changes;
                _lastChangeAt = nowMilliseconds;
            }

            if (_state == State.WritingIcons)
            {
                AdvanceIcons();
            }

            if (_state == State.Idle && IsExportDue(nowMilliseconds))
            {
                StartExport();
            }
        }
        catch (Exception e)
        {
            // ここに来るのは，想定していない失敗だけ
            Abandon(e);
        }
    }

    // まだ 1 回も始めていないか，書き出していない変化があって，静かになった
    private bool IsExportDue(long now) =>
        !_stopped && (!_started || (_seenChanges != _exportedChanges && now - _lastChangeAt >= _options.QuietMilliseconds));

    private void StartExport()
    {
        // 読めなくても書けなくても，次の変化が来るまではやり直さないので，先に「書き出した」ことにする
        _started = true;
        _exportedChanges = _seenChanges;

        RawSnapshot snapshot;
        DateTime exportedAtUtc;
        long readMilliseconds;
        try
        {
            var watch = Stopwatch.StartNew();
            snapshot = _host.ReadSnapshot();
            readMilliseconds = watch.ElapsedMilliseconds;
            exportedAtUtc = _options.UtcNow();
        }
        catch (Exception e)
        {
            LogError(e, ReadFailedMessage);
            return;
        }

        var withIcons = !_datasetWritten;
        _state = State.WritingDataset;
        PostToWorker(() => WriteDataset(snapshot, exportedAtUtc, readMilliseconds, withIcons), Abandon);
    }

    // この回の書き出しを取りやめて，次の変化を待つ（毎フレーム繰り返さないため）
    private void Abandon(Exception exception)
    {
        _icons = null;
        _state = State.Idle;
        LogError(exception, WriteFailedMessage);
    }

    // 裏の仕事: 組み立てる → dataset.json を書く → アイコンの対象を決める → 報告を書く → 知らせる
    private void WriteDataset(RawSnapshot snapshot, DateTime exportedAtUtc, long readMilliseconds, bool withIcons)
    {
        var watch = Stopwatch.StartNew();
        var assembled = DatasetAssembler.Assemble(snapshot, exportedAtUtc);
        var folder = Path.Combine(_root, ExportNames.FolderNameFor(snapshot.GameName));
        WriteText(Path.Combine(folder, DatasetFields.FileName), DatasetJsonWriter.Write(assembled.Dataset));
        var summary = new ExportSummary(assembled, snapshot.Notes.ToArray(), readMilliseconds, watch.ElapsedMilliseconds);

        // ここから先は例外を外へ出さない（dataset.json は書けているので，書き出しの失敗にはしない）
        Exception? iconFailure = null;
        var icons = withIcons ? PlanIcons(folder, assembled, summary, out iconFailure) : null;
        var reportFailure = TryWriteReport(folder, summary);
        Notify(() => OnDatasetWritten(folder, summary, icons, iconFailure, reportFailure));
    }

    // 裏の仕事: どのアイコンを描くかを決める．決められなければ null（この回はアイコンを書かない）．
    // そのときの例外は failure で返す（ホストはメインスレッドからだけ呼ぶので，ログは知らせを受けた側で書く）
    private IconRun? PlanIcons(string folder, AssembledDataset assembled, ExportSummary summary, out Exception? failure)
    {
        failure = null;
        var tally = new IconTally();
        try
        {
            var dataset = assembled.Dataset;
            var stamp = IconStamp.Compose(
                dataset.GameVersion,
                dataset.Mods.Select(static mod => new KeyValuePair<string, string>(mod.Id, mod.Version)),
                _options.IconMaxSide);
            var targets = new List<IconRequest>();
            var matches = IconStamp.Matches(folder, stamp);
            if (matches)
            {
                foreach (var icon in assembled.Icons)
                {
                    if (File.Exists(IconPath(folder, icon)))
                    {
                        tally.Existing++;
                    }
                    else
                    {
                        targets.Add(icon);
                    }
                }
            }
            else
            {
                // 絵を書き換える前に印を消す（途中で終わっても，古い印が残らないように）
                IconStamp.Clear(folder);
                targets.AddRange(assembled.Icons);
            }

            return new IconRun(folder, stamp, redrawsAll: !matches, targets, tally, summary);
        }
        catch (Exception e)
        {
            // 古い印が残ったまま絵を書き換えると，次の回に「書き直さなくてよい」と取り違えることがあるので，書かない
            tally.AddNote(IconStamp.FileName, e);
            _lastIcons = tally;
            failure = e;
            return null;
        }
    }

    private void OnDatasetWritten(string folder, ExportSummary summary, IconRun? icons, Exception? iconFailure,
        Exception? reportFailure)
    {
        _datasetWritten = true;
        _icons = icons;
        _state = icons is null ? State.Idle : State.WritingIcons;
        var dataset = summary.Dataset;
        LogInfo(
            $"FactoryPlannerExport: 書き出しました（建物 {dataset.Buildings.Count}，レシピ {summary.RecipeCount}，" +
            $"製品 {dataset.Products.Count}．読み取り {summary.ReadMilliseconds} ms，書き込み {summary.WriteMilliseconds} ms）: {folder}");
        if (iconFailure is not null)
        {
            LogError(iconFailure, IconsSkippedMessage);
        }

        LogReportFailure(reportFailure);
    }

    // アイコンを 1 フレームぶん描いて裏に渡す．全部済むか途中でやめたら，締めくくりの仕事を渡す
    private void AdvanceIcons()
    {
        var run = _icons!;
        if (run.IsClosing)
        {
            return;   // 締めくくりの知らせを待っている
        }

        var limit = Math.Max(1, _options.IconsPerFrame);   // 0 以下だと終わらず，以後の書き出しもできなくなる
        for (var calls = 0; calls < limit && run.HasNext && !run.IsAborted && !_stopped; calls++)
        {
            RenderNext(run);
        }

        if (!_stopped && (run.IsAborted || !run.HasNext))
        {
            run.IsClosing = true;
            var aborted = run.IsAborted;
            PostToWorker(() => CloseIcons(run, aborted), Abandon);
        }
    }

    private void RenderNext(IconRun run)
    {
        var icon = run.TakeNext();
        var tally = run.Tally;
        byte[]? png;
        try
        {
            png = _host.RenderIcon(icon.SourcePath);
        }
        catch (Exception e)
        {
            PostToWorker(
                () =>
                {
                    tally.AddFailure(icon.FileName, e);
                    RemoveOldIcon(run, icon);
                },
                LogUnexpected);
            // 1 つでも描けた回は，描く仕組みは動いているので打ち切らない（描けない絵が並んでいても，後ろを全部試す）
            if (!run.HasDrawn && ++run.ConsecutiveFailures >= _options.MaxConsecutiveIconFailures)
            {
                run.IsAborted = true;
                LogError(e, $"FactoryPlannerExport: アイコンの書き出しを途中でやめました（続けて {run.ConsecutiveFailures} 回失敗）．");
            }

            return;
        }

        run.HasDrawn = true;
        if (png is null)
        {
            PostToWorker(
                () =>
                {
                    tally.Missing++;
                    RemoveOldIcon(run, icon);
                },
                LogUnexpected);
            return;
        }

        PostToWorker(() => WriteIcon(run, icon, png), LogUnexpected);
    }

    // 裏の仕事: アイコンを 1 つ書く．1 回だけ試す．書けなければ失敗に数え，全部を描き直す回なら古いファイルも消す．
    // どちらの回もファイルが無い形になるので，次の回にやり直される（消せないときは印を書かず，次の回に全部を描き直す）
    private static void WriteIcon(IconRun run, IconRequest icon, byte[] png)
    {
        try
        {
            AtomicFile.WriteAllBytes(IconPath(run.Folder, icon), png, attempts: 1, retryDelayMilliseconds: 0);
            run.Tally.Written++;
        }
        catch (Exception e)
        {
            run.Tally.AddFailure(icon.FileName, e);
            RemoveOldIcon(run, icon);
        }
    }

    // 裏の仕事: 全部を描き直す回に描けなかった絵は，古いファイルを消す．
    // 残したまま印を書くと，次の回からは「すでにあった」に数えて，描かなくなるため
    private static void RemoveOldIcon(IconRun run, IconRequest icon)
    {
        if (!run.RedrawsAll)
        {
            return;   // 無いファイルだけを書く回には，古いファイルは無い
        }

        try
        {
            var path = IconPath(run.Folder, icon);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception e)
        {
            run.Tally.AddStaleIcon(icon.FileName, e);
        }
    }

    // 裏の仕事: 印を書く（途中でやめたときと，古い絵が残ったときは書かない） → 報告を書き直す → 知らせる
    private void CloseIcons(IconRun run, bool aborted)
    {
        var tally = run.Tally;
        if (!aborted && !tally.HasStaleIcons)
        {
            try
            {
                WriteText(Path.Combine(run.Folder, IconStamp.FileName), run.Stamp);
            }
            catch (Exception e)
            {
                tally.AddNote(IconStamp.FileName, e);   // 印が無ければ，次の回に全部を描き直すだけ
            }
        }

        tally.IsFinished = true;
        tally.IsAborted = aborted;
        _lastIcons = tally;
        var reportFailure = TryWriteReport(run.Folder, run.Summary);
        var result = tally.Copy();
        Notify(() => OnIconsClosed(result, reportFailure));
    }

    private void OnIconsClosed(IconTally result, Exception? reportFailure)
    {
        _icons = null;
        _state = State.Idle;
        if (!result.IsAborted)
        {
            LogInfo($"FactoryPlannerExport: アイコンを書きました（{result.Counts}）");
        }

        LogReportFailure(reportFailure);
    }

    // 裏の仕事: 報告を書く．書けなくても，書き出しは成功とする．
    // 書けなかったときは例外を返す（ホストはメインスレッドからだけ呼ぶので，ログは知らせを受けた側で書く）
    private Exception? TryWriteReport(string folder, ExportSummary summary)
    {
        try
        {
            WriteText(Path.Combine(folder, ExportReport.FileName), ExportReport.Compose(summary, _lastIcons));
            return null;
        }
        catch (Exception e)
        {
            return e;
        }
    }

    private void LogReportFailure(Exception? failure)
    {
        if (failure is not null)
        {
            LogError(failure, ReportFailedMessage);
        }
    }

    private void WriteText(string path, string text) =>
        AtomicFile.WriteAllText(path, text, _options.WriteAttempts, _options.WriteRetryDelayMilliseconds);

    private static string IconPath(string folder, IconRequest icon) =>
        Path.Combine(folder, DatasetFields.IconsFolder, icon.FileName);

    // 裏に仕事を渡す．仕事の例外は知らせに変える（裏の係の onError には頼らない）
    private void PostToWorker(Action work, Action<Exception> onFailure) =>
        _worker.Post(() =>
        {
            try
            {
                work();
            }
            catch (Exception e)
            {
                Notify(() => onFailure(e));
            }
        });

    private void Notify(Action notice)
    {
        lock (_noticeGate)
        {
            _notices.Enqueue(notice);
        }
    }

    // 裏からの知らせを，全部取り出して実行する
    private void RunNotices()
    {
        while (!_stopped)
        {
            Action notice;
            lock (_noticeGate)
            {
                if (_notices.Count == 0)
                {
                    return;
                }

                notice = _notices.Dequeue();
            }

            notice();   // lock の外で動かす（ログが遅くても，裏の仕事を止めない）
        }
    }

    private int ReadChanges() => Interlocked.CompareExchange(ref _changes, 0, 0);

    private void LogInfo(string message)
    {
        try
        {
            _host.Info(message);
        }
        catch (Exception)
        {
            // ログに書けなくても，進行は止めない
        }
    }

    private void LogError(Exception exception, string message)
    {
        try
        {
            _host.Error(exception, message);
        }
        catch (Exception)
        {
            // ログに書けなくても，進行は止めない
        }
    }

    // 数える仕事の失敗（起きないはずのもの）．進行には影響しないので，ログだけに書く
    private void LogUnexpected(Exception exception) => LogError(exception, WriteFailedMessage);

    // アイコンを書く回の進み具合．Tally は裏の仕事だけが触り，ほかの変わる値はメインスレッドだけが触る
    private sealed class IconRun
    {
        private readonly List<IconRequest> _targets;
        private int _next;

        public IconRun(string folder, string stamp, bool redrawsAll, List<IconRequest> targets, IconTally tally,
            ExportSummary summary)
        {
            Folder = folder;
            Stamp = stamp;
            RedrawsAll = redrawsAll;
            _targets = targets;
            Tally = tally;
            Summary = summary;
        }

        public string Folder { get; }

        public string Stamp { get; }

        /// <summary>印が合わず，全部を描き直す回か（描けなかった絵の古いファイルを消す）．</summary>
        public bool RedrawsAll { get; }

        public IconTally Tally { get; }

        public ExportSummary Summary { get; }

        /// <summary>この回に 1 つでも描けたか．</summary>
        public bool HasDrawn { get; set; }

        /// <summary>1 つも描けないうちに続いた失敗の数．</summary>
        public int ConsecutiveFailures { get; set; }

        public bool IsAborted { get; set; }

        public bool IsClosing { get; set; }

        public bool HasNext => _next < _targets.Count;

        public IconRequest TakeNext() => _targets[_next++];
    }
}
