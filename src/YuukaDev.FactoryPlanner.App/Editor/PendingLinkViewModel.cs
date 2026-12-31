using System.Windows.Input;
using YuukaDev.FactoryPlanner.App.Mvvm;

namespace YuukaDev.FactoryPlanner.App.Editor;

/// <summary>引いている途中の線．Nodify の PendingConnection に結び付ける．</summary>
internal sealed class PendingLinkViewModel
{
    // 引き始めた丸．引いていなければ null．
    private PortViewModel? _start;

    /// <param name="completed">丸から丸へ引き終えたときに呼ぶ（始めた丸，離した所の丸）．同じ丸のこともある．</param>
    internal PendingLinkViewModel(Action<PortViewModel, PortViewModel> completed)
    {
        StartedCommand = new RelayCommand<PortViewModel>(port => _start = port);
        CompletedCommand = new RelayCommand<PortViewModel>(end =>
        {
            var start = _start;
            _start = null;

            // 空いた所で離したら end は null．何もしない．
            if (start is not null && end is not null)
            {
                completed(start, end);
            }
        });
    }

    /// <summary>引き始めた．引数は，始めた丸（<see cref="PortViewModel"/>）．</summary>
    public ICommand StartedCommand { get; }

    /// <summary>引き終えた．引数は，離した所の丸．空いた所なら null．</summary>
    public ICommand CompletedCommand { get; }

    /// <summary>引くのをやめる．このあと <see cref="CompletedCommand"/> が呼ばれても，何もしない．</summary>
    internal void Cancel() => _start = null;
}
