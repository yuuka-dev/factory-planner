using YuukaDev.FactoryPlanner.App.Panels;
using YuukaDev.FactoryPlanner.App.State;

namespace YuukaDev.FactoryPlanner.App.Shell;

/// <summary>未保存の確認の答え．</summary>
internal enum SaveChoice { Save, Discard, Cancel }

/// <summary>窓を出す操作．裏側は，これを通してだけ窓を出す（テストは偽物を入れる）．</summary>
internal interface IDialogs
{
    /// <summary>開くファイルを聞く．</summary>
    /// <returns>選んだファイル．取り消しは null．</returns>
    string? PickOpenFile();

    /// <summary>保存先を聞く．</summary>
    /// <param name="suggestedName">初めに出すファイルの名前．</param>
    /// <returns>選んだ場所．取り消しは null．</returns>
    string? PickSaveFile(string suggestedName);

    /// <summary>未保存の変更を保存するかを聞く．</summary>
    /// <param name="documentName">出す名前（ファイル名か「無題」）．</param>
    SaveChoice ConfirmSave(string documentName);

    /// <summary>エラーを知らせる．</summary>
    /// <param name="message">その言語の文．</param>
    void ShowError(string message);

    /// <summary>手入力の箱の中身を変える窓を出す．</summary>
    /// <param name="editor">窓の裏側．</param>
    /// <returns>決定した中身．取り消しは null．</returns>
    ManualEdit? EditManual(ManualEditorViewModel editor);
}
