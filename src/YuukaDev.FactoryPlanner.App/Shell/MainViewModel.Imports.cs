using System.Globalization;
using System.IO;
using YuukaDev.FactoryPlanner.App.Editor;
using YuukaDev.FactoryPlanner.App.Services;
using YuukaDev.FactoryPlanner.Core.Calculation;
using YuukaDev.FactoryPlanner.Core.Imports;
using YuukaDev.FactoryPlanner.Core.Plans;

namespace YuukaDev.FactoryPlanner.App.Shell;

// MainViewModel のうち，ゲームからの取り込み（届いたファイルを，新しいタブにする）
internal sealed partial class MainViewModel
{
    // ほかが開いているファイルを，続けて取りに行く回数
    private const int MaxLockedAttempts = 5;

    // ほかが開いていて取れなかったファイル → 取りに行った回数
    private readonly Dictionary<string, int> _lockedImports = new(StringComparer.OrdinalIgnoreCase);

    // done へ移せないと知らせたファイル（同じものは，2 度知らせない）
    private readonly HashSet<string> _stuckImports = new(StringComparer.OrdinalIgnoreCase);

    private ImportWatcher? _importWatcher;

    // 最後に出した，データが無いという知らせと，取り込みの知らせ（次の知らせで消さないように，覚えておく）
    private string _datasetWarning = "";
    private string _importNotice = "";

    /// <summary>取り込みのフォルダを見張り始める．画面のスレッドから呼び，終わるときに <see cref="StopWatchingImports"/> を呼ぶ．</summary>
    public void WatchImports()
    {
        if (_importWatcher is null)
        {
            _importWatcher = new ImportWatcher(_library.Paths.DatasetsRoot, _log);
            _importWatcher.Changed += OnImportsArrived;

            // 起動のときに使用中だったものは，ここからやり直す
            if (_lockedImports.Count > 0)
            {
                _importWatcher.Retry();
            }
        }
    }

    /// <summary>見張りをやめる．</summary>
    public void StopWatchingImports()
    {
        _importWatcher?.Dispose();
        _importWatcher = null;
    }

    /// <summary>
    /// 開いているデータセットに届いている取り込みを，全部新しいタブにして，知らせを出す．
    /// 届いていなくて，ほかのゲームに届いていれば，知らせるだけにする．データセットを選んでいなければ，何もしない．
    /// </summary>
    /// <returns>窓で返事を待っている間で，まだ見ていなければ false（ファイルは残っている）．</returns>
    public bool CheckImports()
    {
        // 返事のあとに計画を入れ替える操作（新規・開くなど）の途中で足すと，取り込んだタブが消える
        if (_dialogs.IsOpen)
        {
            return false;
        }

        if (!State.HasDataset || State.Dataset.FolderPath is not { } folder)
        {
            return true;
        }

        var files = _inbox.Pending(folder);
        if (files.Count == 0)
        {
            TellOtherGames(folder);
            return true;
        }

        // タブを足すと知らせが消えるので，先に覚える
        var before = Notice;

        // 知らせは，最後に取り込んだもの．取り込めなかったファイルがあれば，上書きされないように後ろに付ける
        string? imported = null;
        string? unreadable = null;
        string? locked = null;
        foreach (var file in files)
        {
            var taken = _inbox.Take(file);
            if (taken.Status == ImportTakeStatus.Locked)
            {
                locked = RetryLocked(file) ?? locked;
                continue;
            }

            _lockedImports.Remove(file);
            if (taken.Status == ImportTakeStatus.Gone)
            {
                continue;
            }

            if (taken.Status != ImportTakeStatus.Stuck)
            {
                _stuckImports.Remove(file);
            }
            else if (!_stuckImports.Add(file))
            {
                continue;
            }

            if (taken.Import is { } import && AddImport(import, file) is { } text)
            {
                imported = text;
            }
            else
            {
                unreadable = State.Loc.Format("notice.import.bad", Path.GetFileName(file));
            }
        }

        if (imported is not null || unreadable is not null || locked is not null)
        {
            // 使用中で諦めた知らせだけのときは，少し前に出した取り込みの知らせを残す
            ShowImportNotice(before, keepImportNotice: imported is null && unreadable is null,
                imported, unreadable, locked);
        }

        return true;
    }

    // 使用中のファイル: 少し置いてやり直す．MaxLockedAttempts 回目も使用中なら，知らせる文を返して数え直す
    // （ファイルは残るので，次の確認でまた取りに行く）
    private string? RetryLocked(string file)
    {
        var attempts = _lockedImports.GetValueOrDefault(file) + 1;
        if (attempts < MaxLockedAttempts)
        {
            _lockedImports[file] = attempts;
            _importWatcher?.Retry();
            return null;
        }

        _lockedImports.Remove(file);
        return State.Loc.Format("notice.import.locked", Path.GetFileName(file));
    }

    // 取り込みの知らせを出す．出ている知らせがデータが無いというものなら，消さずに後ろに付ける
    private void ShowImportNotice(string before, bool keepImportNotice, params string?[] texts)
    {
        var kept = keepImportNotice && before == _importNotice ? before
            : _datasetWarning.Length > 0 && before.StartsWith(_datasetWarning, StringComparison.Ordinal) ? _datasetWarning
            : "";
        var added = texts.OfType<string>().Where(text => !kept.Contains(text, StringComparison.Ordinal));
        _importNotice = string.Join(" ", added.Prepend(kept).Where(static text => text.Length > 0));
        Notice = _importNotice;
    }

    private bool HasPendingImports() =>
        State.HasDataset && State.Dataset.FolderPath is { } folder && _inbox.Pending(folder).Count > 0;

    // 見張りが知らせたとき
    private void OnImportsArrived()
    {
        if (_dialogs.IsOpen)
        {
            _importWatcher?.Retry();
            return;
        }

        // 書き出し MOD は，データも書き直す．古いデータで取り込むと新しい箱が落ちるので，先に読み直す（取り込みもする）
        if (!ReloadIfChanged())
        {
            CheckImports();
        }
    }

    // 取り込み 1 つを新しいタブにして，知らせの文を返す．箱が 1 つも置けなければ，タブは作らない．
    // 計画にできなければ null（ファイルは done にあるので，もう読まない）
    private string? AddImport(FactoryImport import, string file)
    {
        ImportResult built;
        try
        {
            built = BuildImport(import);
        }
        catch (Exception e)
        {
            _log.Error($"取り込みを計画にできません: {file}", e);
            return null;
        }

        if (built.Boxes > 0)
        {
            var time = import.CreatedAtUtc.ToLocalTime().ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);
            PlanTabs.AddImported(State.Loc.Format("import.tab", time), built.Plan);
            Page = MainPage.Plan;
        }

        return ImportNotice(import.Report, built);
    }

    // 並べ方を「整列」と同じにするには，箱の大きさに札の行が要る．札は線をつないだ計画の計算で決まるので，
    // 先に 1 回組んで計算してから，その大きさで組み直す（同じ入力なら，箱の ID も同じになる）
    private ImportResult BuildImport(FactoryImport import)
    {
        var draft = ImportToPlan.Build(import, State.Dataset, static _ => (0, 0));
        var results = PlanCalculator.Calculate(draft.Plan, State.Dataset).Nodes;
        return ImportToPlan.Build(import, State.Dataset, node =>
        {
            var size = NodePlacement.EstimateSize(results[node.Id]);
            return (size.Width, size.Height);
        });
    }

    private string ImportNotice(ImportReport report, ImportResult built)
    {
        var loc = State.Loc;
        var texts = new List<string>
        {
            built.Boxes > 0 ? loc.Format("notice.import.done", built.Boxes, built.Links) : loc["notice.import.empty"],
        };

        if (built.DroppedBoxes > 0 || built.DroppedLinks > 0)
        {
            texts.Add(loc.Format("notice.import.dropped", built.DroppedBoxes, built.DroppedLinks));
        }

        // ファイルの数は信じないので，足すときにあふれない型にする
        var others = report.OtherBuildings.Sum(building => (long)building.Count);
        if (report.MachinesWithoutRecipe > 0 || others > 0 || report.MachinesWithSeveralRecipes > 0)
        {
            texts.Add(loc.Format("notice.import.report",
                report.MachinesWithoutRecipe, others, report.MachinesWithSeveralRecipes));
        }

        if (report.Truncated)
        {
            texts.Add(loc["notice.import.truncated"]);
        }

        return string.Join(" ", texts);
    }

    // ほかのゲームに届いている取り込みを知らせる（ID が合わないので，取り込まない）
    private void TellOtherGames(string openFolder)
    {
        if (_inbox.OtherGamesWithPending(openFolder) is [var folder, ..])
        {
            var name = FindByFolder(folder)?.Choice.GameName;
            ShowImportNotice(Notice, keepImportNotice: false, State.Loc.Format("notice.import.other",
                string.IsNullOrEmpty(name) ? Path.GetFileName(folder) : name));
        }
    }
}
