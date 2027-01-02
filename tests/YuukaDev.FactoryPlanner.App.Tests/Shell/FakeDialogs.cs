using YuukaDev.FactoryPlanner.App.Panels;
using YuukaDev.FactoryPlanner.App.Shell;
using YuukaDev.FactoryPlanner.App.State;

namespace YuukaDev.FactoryPlanner.App.Tests;

/// <summary>
/// 窓を出す代わりに，テストが決めた値を返して，呼ばれた記録を残す偽物．
/// 何も決めていないときは，取り消しと同じ値を返す（テストが，勝手に保存したり，変更を捨てたりしないように）．
/// </summary>
internal sealed class FakeDialogs : IDialogs
{
    /// <summary>開くファイルを聞かれたら返す値．null は取り消し．</summary>
    public string? NextOpenFile { get; set; }

    /// <summary>保存先を聞かれたら返す値．null は取り消し．</summary>
    public string? NextSaveFile { get; set; }

    /// <summary>未保存の確認の答え．</summary>
    public SaveChoice NextSaveChoice { get; set; } = SaveChoice.Cancel;

    /// <summary>未保存の確認を出している間（答えを返す前）に呼ぶ．</summary>
    public Action? WhileConfirmingSave { get; set; }

    /// <summary>手入力の箱の窓の結果．null は取り消し．</summary>
    public ManualEdit? NextManualEdit { get; set; }

    /// <summary>出したエラーの文．</summary>
    public List<string> Errors { get; } = [];

    /// <summary>未保存の確認に渡された名前（聞かれた順）．</summary>
    public List<string> ConfirmSaveCalls { get; } = [];

    /// <summary>開くファイルを聞かれた回数．</summary>
    public int PickOpenCalls { get; private set; }

    /// <summary>保存先を聞かれたときの，初めに出すファイルの名前（聞かれた順）．</summary>
    public List<string> PickSaveCalls { get; } = [];

    /// <summary>手入力の箱の窓に渡された裏側（出した順）．</summary>
    public List<ManualEditorViewModel> EditManualCalls { get; } = [];

    public string? PickOpenFile()
    {
        PickOpenCalls++;
        return NextOpenFile;
    }

    public string? PickSaveFile(string suggestedName)
    {
        PickSaveCalls.Add(suggestedName);
        return NextSaveFile;
    }

    public SaveChoice ConfirmSave(string documentName)
    {
        ConfirmSaveCalls.Add(documentName);
        WhileConfirmingSave?.Invoke();
        return NextSaveChoice;
    }

    public void ShowError(string message) => Errors.Add(message);

    public ManualEdit? EditManual(ManualEditorViewModel editor)
    {
        EditManualCalls.Add(editor);
        return NextManualEdit;
    }
}
