using YuukaDev.FactoryPlanner.App.Mvvm;
using YuukaDev.FactoryPlanner.App.State;
using YuukaDev.FactoryPlanner.Core.Numerics;
using YuukaDev.FactoryPlanner.Core.Plans;

namespace YuukaDev.FactoryPlanner.App.Editor;

/// <summary>編集面の線の 1 本．両端は，箱の口そのもの．</summary>
internal sealed class LinkViewModel : ObservableObject
{
    private string _label = "";
    private bool _isDisposal;
    private bool _isInactive;

    internal LinkViewModel(PlanLink link, PortViewModel source, PortViewModel target)
    {
        Link = link;
        Source = source;
        Target = target;
    }

    /// <summary>計画の線．</summary>
    public PlanLink Link { get; }

    /// <summary>出口．</summary>
    public PortViewModel Source { get; }

    /// <summary>入口．</summary>
    public PortViewModel Target { get; }

    /// <summary>流れる量の文字．決まらなければ ""．</summary>
    public string Label
    {
        get => _label;
        private set => Set(ref _label, value);
    }

    /// <summary>行き先が捨てる入口か（破線）．</summary>
    public bool IsDisposal
    {
        get => _isDisposal;
        private set => Set(ref _isDisposal, value);
    }

    /// <summary>流れが決まらないか（灰色）．</summary>
    public bool IsInactive
    {
        get => _isInactive;
        private set => Set(ref _isInactive, value);
    }

    /// <summary>計算の結果から，表示の値を入れ直す．</summary>
    /// <param name="flow">流れる量．計算に入らない線は null．</param>
    internal void Update(Rational? flow)
    {
        Label = flow is { } known ? DisplayText.Amount(known) : "";
        IsInactive = flow is null;

        // 計算の結果の印は，計算に入らない線では偽になる．行き先の丸で決める．
        IsDisposal = Target.IsDisposal;
    }
}
