namespace YuukaDev.FactoryPlanner.App.Tests;

public sealed class RelayCommandTests
{
    // 実行できる条件が偽の間は実行できず，実行すると処理が 1 回動く．
    [Fact]
    public void Execute_RunsAction_AndHonorsCanExecute()
    {
        var allowed = false;
        var runs = 0;
        var command = new RelayCommand(() => runs++, () => allowed);

        Assert.False(command.CanExecute(null));

        allowed = true;
        Assert.True(command.CanExecute(null));

        command.Execute(null);
        Assert.Equal(1, runs);
    }

    // 条件を省くと，いつでも実行できる．
    [Fact]
    public void Execute_NoCondition_CanAlwaysExecute()
    {
        var command = new RelayCommand(() => { });

        Assert.True(command.CanExecute(null));
    }

    // 引数つきの命令は，型が合えばその値を，合わなければ（null を含めて）既定の値を渡す．
    [Fact]
    public void Generic_PassesTypedParameter_OrDefault()
    {
        var received = new List<string?>();
        var command = new RelayCommand<string>(received.Add, value => value is not null);

        command.Execute("a");
        command.Execute(5);
        command.Execute(null);

        Assert.Equal(["a", null, null], received);
        Assert.True(command.CanExecute("a"));
        Assert.False(command.CanExecute(5));
        Assert.False(command.CanExecute(null));
    }

    // 「実行できるかが変わった」の知らせは，呼んだ回数だけ上がる．
    [Fact]
    public void RaiseCanExecuteChanged_RaisesEvent()
    {
        var plain = new RelayCommand(() => { });
        var typed = new RelayCommand<string>(_ => { });
        var raised = 0;
        plain.CanExecuteChanged += (_, _) => raised++;
        typed.CanExecuteChanged += (_, _) => raised += 10;

        plain.RaiseCanExecuteChanged();
        Assert.Equal(1, raised);

        typed.RaiseCanExecuteChanged();
        Assert.Equal(11, raised);
    }
}
