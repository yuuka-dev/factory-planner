using System.Collections.Immutable;
using System.IO;
using YuukaDev.FactoryPlanner.Core.Plans;

namespace YuukaDev.FactoryPlanner.App.Shell;

// MainViewModel のうち，ファイルの操作（新規・開く・保存・未保存の確認・最近開いたファイル）
internal sealed partial class MainViewModel
{
    /// <summary>
    /// 計画ファイルを開く（未保存の確認はしない）．開けなければ知らせて，いまの計画・ファイル・未保存の印を変えない．
    /// </summary>
    /// <returns>開けたら true．</returns>
    public bool OpenFile(string path)
    {
        var folder = State.Dataset.FolderPath;
        if (!LoadFile(path))
        {
            return false;
        }

        // データセットが替わったら，そのゲームに届いている取り込みをする
        if (State.Dataset.FolderPath != folder)
        {
            CheckImports();
        }

        return true;
    }

    // 開くところまで（取り込みは，呼んだ側がする）
    private bool LoadFile(string path)
    {
        var fullPath = path;
        PlanDocument document;
        try
        {
            fullPath = Path.GetFullPath(path);
            document = PlanFile.Load(fullPath);
        }
        catch (PlanFileException e)
        {
            var key = e.Error switch
            {
                PlanFileError.NewerVersion => "error.open.newer",
                PlanFileError.InvalidContent => "error.open.invalid",
                _ => "error.open.broken",
            };
            _log.Error($"計画を開けません: {fullPath}", e);
            _dialogs.ShowError(State.Loc.Format(key, fullPath));
            return false;
        }
        catch (Exception e) when (IsFileFailure(e))
        {
            _log.Error($"計画を開けません: {fullPath}", e);
            _dialogs.ShowError(State.Loc.Format("error.open.io", fullPath, e.Message));
            return false;
        }

        // 同じ ID（t1 など）のタブは項目が残るので，打ちかけの名前が新しいファイルに書かれないように，入れ替える前にやめる
        PlanTabs.CancelRename();
        State.Reset(document.Book, document.ActiveTab);
        FilePath = fullPath;
        _fileGameName = document.DatasetGameName;
        ClearSelection();

        // 前のファイルと同じ ID（t1，t2，…）のタブがあるので，覚えは入れ替える
        _views.Clear();
        foreach (var (tab, view) in State.Book.Tabs.Zip(document.Views))
        {
            _views[tab.Id] = view;
        }

        ShowView();
        Notice = "";
        RememberRecentFile(fullPath);

        // データの知らせは，上で知らせを空にしたあとに入れる
        SelectDatasetFor(document.DatasetGameName);
        return true;
    }

    /// <summary>窓を閉じてよいか．未保存なら聞く．</summary>
    public bool CanClose() => ConfirmDiscard();

    // ----- 開く・保存 -----

    private void NewPlan()
    {
        if (!ConfirmDiscard())
        {
            return;
        }

        PlanTabs.CancelRename();
        State.Reset(PlanBook.Empty);
        FilePath = null;
        _fileGameName = null;
        ClearSelection();
        _views.Clear();
        ShowView();
        Notice = "";
    }

    private void Open()
    {
        if (ConfirmDiscard() && _dialogs.PickOpenFile() is { } path)
        {
            OpenFile(path);
        }
    }

    private void OpenRecent(RecentFileItem? item)
    {
        if (item is null || !ConfirmDiscard())
        {
            return;
        }

        // 開けなくて，ファイルが無ければ，一覧から外す（あるのに開けないだけなら残す）
        if (!OpenFile(item.Path) && !File.Exists(item.Path))
        {
            ForgetRecentFile(item.Path);
        }
    }

    // 未保存なら聞く．先へ進んでよければ true（「保存」は，書けたときだけ）
    private bool ConfirmDiscard()
    {
        if (!State.History.IsDirty)
        {
            return true;
        }

        return _dialogs.ConfirmSave(DocumentName) switch
        {
            SaveChoice.Save => Save(),
            SaveChoice.Discard => true,
            _ => false,
        };
    }

    // 保存先が決まっていなければ聞く．書けたら true
    private bool Save() => FilePath is { } path ? WriteTo(path) : SaveAs();

    private bool SaveAs()
    {
        var suggested = FilePath is { } current
            ? Path.GetFileName(current)
            : State.Loc["file.untitled"] + PlanFile.Extension;
        return _dialogs.PickSaveFile(suggested) is { } path && WriteTo(path);
    }

    // 書けなければ知らせて，何も変えない
    private bool WriteTo(string path)
    {
        var gameName = State.HasDataset ? State.Dataset.GameName : _fileGameName;
        var fullPath = path;
        try
        {
            fullPath = Path.GetFullPath(path);
            PlanFile.Save(fullPath, CurrentDocument(gameName));
        }
        catch (Exception e) when (IsFileFailure(e))
        {
            _log.Error($"計画を保存できません: {fullPath}", e);
            _dialogs.ShowError(State.Loc.Format("error.save.io", fullPath, e.Message));
            return false;
        }

        _fileGameName = gameName;
        FilePath = fullPath;
        State.History.MarkSaved();
        Notice = State.Loc.Format("notice.saved", Path.GetFileName(fullPath));
        RememberRecentFile(fullPath);
        return true;
    }

    // タブの全部と，選んでいるタブ．見え方は，選んでいるタブは編集面のいまのもので，ほかは覚えたもの（無ければ既定）．
    // 保存に失敗しても変わらないように，覚えには書かない（出しているタブの分は，そのタブを出るときに覚える）
    private PlanDocument CurrentDocument(string? gameName)
    {
        var shown = Editor.GetView();
        var views = State.Book.Tabs
            .Select(tab => tab.Id == _shownTabId ? shown : _views.GetValueOrDefault(tab.Id, PlanView.Default))
            .ToImmutableList();
        return new PlanDocument(State.Book, gameName, views, State.Book.IndexOf(State.ActiveTabId));
    }

    // 別の計画にも同じ ID の箱（同じレシピ）があると，前の選択が残るので，空にする
    private void ClearSelection()
    {
        Editor.SelectedNodes.Clear();
        Editor.SelectedLinks.Clear();
    }

    private void RememberRecentFile(string fullPath)
    {
        ChangeSettings(_settings.WithRecentFile(fullPath));
        ShowRecentFiles();
    }

    private void ForgetRecentFile(string path)
    {
        ChangeSettings(_settings.WithoutRecentFile(path));
        ShowRecentFiles();
    }

    private void ShowRecentFiles()
    {
        RecentFiles.Clear();
        foreach (var file in _settings.RecentFiles)
        {
            RecentFiles.Add(new RecentFileItem(file, Path.GetFileName(file)));
        }

        Raise(nameof(HasRecentFiles));
    }

    // ファイルやフォルダを扱うときの失敗（パスとして使えない文字があるときの例外も含む）
    private static bool IsFileFailure(Exception e) =>
        e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;
}
