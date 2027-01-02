using System.IO;
using YuukaDev.FactoryPlanner.App.Services;

namespace YuukaDev.FactoryPlanner.App.Shell;

// MainViewModel のうち，データの操作（一覧・選択・読み直し・見本・窓が前に出たとき）
internal sealed partial class MainViewModel
{
    /// <summary>
    /// 窓が前に出たときに呼ぶ．置いてあるデータセットが変わっていたら，読み直す．
    /// 見張りが知らせなかった取り込み（起動の直後や，あとからできた置き場所のもの）が残っていれば，取り込む．
    /// </summary>
    public void OnActivated()
    {
        ReloadIfChanged();
        _importWatcher?.Ensure();
        if (HasPendingImports())
        {
            OnImportsArrived();
        }
    }

    // 置いてあるデータセットが変わっていたら読み直して true
    private bool ReloadIfChanged()
    {
        // 起動の前（一覧をまだ作っていない）は，比べるものが無い
        if (_signature is null || _library.Signature() == _signature)
        {
            return false;
        }

        Reload();
        return true;
    }

    // ----- データセット -----

    // 置いてあるものを見て，一覧を作り直す．選択は，呼んだ側が入れる
    private void RebuildDatasets()
    {
        // 一覧を作る間の変化を見逃さないように，印は先に取る
        _signature = _library.Signature();
        ReplaceDatasets(_library.List());
    }

    // 言語を変えたとき．中身は読み直さず，一覧の文字だけを作り直す．選択は保つ
    private void RelabelDatasets()
    {
        var selected = _selectedDataset?.Choice;
        ReplaceDatasets([.. Datasets.Select(option => option.Choice)]);
        _selectedDataset = Datasets.FirstOrDefault(option => option.Choice == selected);
        Raise(nameof(SelectedDataset));
    }

    private void ReplaceDatasets(IEnumerable<DatasetChoice> choices)
    {
        Datasets.Clear();
        foreach (var choice in choices)
        {
            Datasets.Add(new DatasetOption(choice, DatasetLabels.For(choice, State.Loc)));
        }

        Raise(nameof(HasNoUsableDataset));
        Raise(nameof(ShowsGuide));
    }

    private DatasetOption? FindByFolder(string folder) =>
        Datasets.FirstOrDefault(option => IsSameFolder(option.Choice.FolderPath, folder));

    // データを読んで，選んだことにする．使えないもの・読めないものは，選ばずに false
    private bool TryUse(DatasetOption option)
    {
        if (!option.Choice.IsUsable || _library.Load(option.Choice.FolderPath) is not { } dataset)
        {
            return false;
        }

        _selectedDataset = option;
        State.SetDataset(dataset);
        Raise(nameof(SelectedDataset));
        RememberDataset(option.Choice.FolderPath);
        return true;
    }

    // 最後に使ったもの，駄目なら最初の使えるもの．どれも使えなければ，選ばない
    private void SelectInitialDataset(string? lastFolder)
    {
        foreach (var option in Datasets.OrderByDescending(option => IsSameFolder(option.Choice.FolderPath, lastFolder)))
        {
            if (TryUse(option))
            {
                break;
            }
        }
    }

    private DatasetOption? FindUsableByGameName(string gameName) =>
        Datasets.FirstOrDefault(option => option.Choice.IsUsable && option.Choice.GameName == gameName);

    // 開いたファイルのゲーム名と同じデータを選ぶ．無ければ，いまの選択のまま知らせる
    private void SelectDatasetFor(string? gameName)
    {
        if (string.IsNullOrEmpty(gameName) || (State.HasDataset && State.Dataset.GameName == gameName))
        {
            return;
        }

        if (FindUsableByGameName(gameName) is not { } match || !TryUse(match))
        {
            _datasetWarning = State.HasDataset
                ? State.Loc.Format("notice.dataset.fallback", gameName, State.Dataset.GameName)
                : State.Loc.Format("notice.dataset.missing", gameName);
            Notice = _datasetWarning;
        }
    }

    // 絵を忘れ，一覧を作り直して，同じデータを読み直す．計画と履歴は変えない
    private void Reload()
    {
        _icons.Clear();
        var previous = _selectedDataset?.Choice.FolderPath;
        RebuildDatasets();

        if (previous is null)
        {
            SelectWhenNoneWasSelected();
        }
        else if (FindByFolder(previous) is not { } again || !TryUse(again))
        {
            // 選んでいたものが無くなった・使えなくなったら，選択なし
            _selectedDataset = null;
            State.SetDataset(null);
            Raise(nameof(SelectedDataset));
        }

        Notice = State.Loc["notice.reloaded"];
        CheckImports();
    }

    // 何も選んでいなかったときの読み直し．計画のゲーム名と同じデータを選ぶ．
    // 無ければ，空の計画だけ起動と同じ決まりで選ぶ（中身のある計画を，黙って別のデータで計算し直さない）
    private void SelectWhenNoneWasSelected()
    {
        var match = string.IsNullOrEmpty(_fileGameName) ? null : FindUsableByGameName(_fileGameName);
        if ((match is null || !TryUse(match)) && IsPlanBlank)
        {
            SelectInitialDataset(_settings.LastDatasetFolder);
        }
    }

    private void UseSample()
    {
        if (_library.ExtractSample() is not { } sample)
        {
            _dialogs.ShowError(State.Loc["error.sample"]);
            return;
        }

        RebuildDatasets();
        if (FindByFolder(sample.FolderPath) is not { } option || !TryUse(option))
        {
            // 一覧を作り直したので，画面の選択は入れ直させる
            Raise(nameof(SelectedDataset));
            return;
        }

        CheckImports();
    }

    // フォルダは，フルパスに直し，大文字・小文字を区別せずに比べる．直せないものは，違うとする
    private static bool IsSameFolder(string folder, string? other)
    {
        if (other is null)
        {
            return false;
        }

        try
        {
            return string.Equals(Normalize(folder), Normalize(other), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (IsFileFailure(e))
        {
            return false;
        }

        static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }
}
