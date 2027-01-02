using System.Windows;
using Microsoft.Win32;
using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.App.Panels;
using YuukaDev.FactoryPlanner.App.State;
using YuukaDev.FactoryPlanner.App.Views;
using YuukaDev.FactoryPlanner.Core.Plans;

namespace YuukaDev.FactoryPlanner.App.Shell;

/// <summary>
/// Windows の窓を出す <see cref="IDialogs"/>．<paramref name="owner"/> が null なら，持ち主なしで出す．
/// 窓を出すので，自動のテストは書かない．
/// </summary>
/// <param name="owner">持ち主の窓（まだ無ければ null）．</param>
/// <param name="loc">窓に出す文の言語．</param>
internal sealed class WindowsDialogs(Func<Window?> owner, Loc loc) : IDialogs
{
    /// <inheritdoc />
    public string? PickOpenFile()
    {
        var dialog = new OpenFileDialog { Filter = FileDialogFilter.For(loc) };
        return Show(dialog) ? dialog.FileName : null;
    }

    /// <inheritdoc />
    public string? PickSaveFile(string suggestedName)
    {
        var dialog = new SaveFileDialog
        {
            Filter = FileDialogFilter.For(loc),
            DefaultExt = PlanFile.Extension,
            AddExtension = true,
            FileName = suggestedName,
        };
        return Show(dialog) ? dialog.FileName : null;
    }

    /// <inheritdoc />
    public SaveChoice ConfirmSave(string documentName) =>
        Ask(loc.Format("confirm.save", documentName), MessageBoxButton.YesNoCancel, MessageBoxImage.Question) switch
        {
            MessageBoxResult.Yes => SaveChoice.Save,
            MessageBoxResult.No => SaveChoice.Discard,
            _ => SaveChoice.Cancel,
        };

    /// <inheritdoc />
    public void ShowError(string message) => Ask(message, MessageBoxButton.OK, MessageBoxImage.Warning);

    /// <inheritdoc />
    public ManualEdit? EditManual(ManualEditorViewModel editor)
    {
        var window = new ManualEditorWindow(editor) { Owner = owner() };
        return window.ShowDialog() == true ? editor.Result() : null;
    }

    private bool Show(CommonDialog dialog) =>
        (owner() is { } window ? dialog.ShowDialog(window) : dialog.ShowDialog()) == true;

    private MessageBoxResult Ask(string message, MessageBoxButton buttons, MessageBoxImage image) =>
        owner() is { } window
            ? MessageBox.Show(window, message, loc["app.title"], buttons, image)
            : MessageBox.Show(message, loc["app.title"], buttons, image);
}
