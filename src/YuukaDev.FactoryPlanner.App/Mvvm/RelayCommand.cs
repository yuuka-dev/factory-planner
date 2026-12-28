using System.Windows.Input;

namespace YuukaDev.FactoryPlanner.App.Mvvm;

/// <summary>ボタンなどに結び付ける命令．実行する処理と，実行できる条件を渡して作る．</summary>
/// <param name="execute">実行する処理．</param>
/// <param name="canExecute">実行できる条件．省略すると，いつでも実行できる．</param>
internal sealed class RelayCommand(Action execute, Func<bool>? canExecute = null) : ICommand
{
    /// <inheritdoc />
    public event EventHandler? CanExecuteChanged;

    /// <inheritdoc />
    public bool CanExecute(object? parameter) => canExecute?.Invoke() ?? true;

    /// <inheritdoc />
    public void Execute(object? parameter) => execute();

    /// <summary>実行できるかどうかが変わったことを，結び付け先（ボタンなど）に伝える．</summary>
    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

/// <summary>
/// 引数を受け取る命令．画面から渡された引数が <typeparamref name="T"/> でないとき（null を含む）は，既定の値（参照型なら null）を渡す．
/// </summary>
/// <typeparam name="T">引数の型．</typeparam>
/// <param name="execute">実行する処理．</param>
/// <param name="canExecute">実行できる条件．省略すると，いつでも実行できる．</param>
internal sealed class RelayCommand<T>(Action<T?> execute, Func<T?, bool>? canExecute = null) : ICommand
{
    /// <inheritdoc />
    public event EventHandler? CanExecuteChanged;

    /// <inheritdoc />
    public bool CanExecute(object? parameter) => canExecute?.Invoke(Cast(parameter)) ?? true;

    /// <inheritdoc />
    public void Execute(object? parameter) => execute(Cast(parameter));

    /// <summary>実行できるかどうかが変わったことを，結び付け先（ボタンなど）に伝える．</summary>
    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);

    /// <summary>画面から来た引数を，<typeparamref name="T"/> として読む．違う型なら，既定の値．</summary>
    private static T? Cast(object? parameter) => parameter is T value ? value : default;
}
