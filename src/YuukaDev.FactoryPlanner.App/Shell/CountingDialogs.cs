using YuukaDev.FactoryPlanner.App.Panels;
using YuukaDev.FactoryPlanner.App.State;

namespace YuukaDev.FactoryPlanner.App.Shell;

/// <summary>
/// 出している窓を数える <see cref="IDialogs"/>．返事を待つ間も画面のスレッドは知らせを処理するので，
/// 外から届くもの（ゲームからの取り込み）が，操作の途中の計画を変えないようにするのに使う．
/// </summary>
/// <param name="inner">実際に窓を出すもの．</param>
internal sealed class CountingDialogs(IDialogs inner) : IDialogs
{
    private int _open;

    /// <summary>返事を待っている窓があるか．</summary>
    public bool IsOpen => _open > 0;

    public string? PickOpenFile() => Ask(inner.PickOpenFile);

    public string? PickSaveFile(string suggestedName) => Ask(() => inner.PickSaveFile(suggestedName));

    public SaveChoice ConfirmSave(string documentName) => Ask(() => inner.ConfirmSave(documentName));

    public void ShowError(string message) => Ask(() =>
    {
        inner.ShowError(message);
        return true;
    });

    public ManualEdit? EditManual(ManualEditorViewModel editor) => Ask(() => inner.EditManual(editor));

    private T Ask<T>(Func<T> ask)
    {
        _open++;
        try
        {
            return ask();
        }
        finally
        {
            _open--;
        }
    }
}
