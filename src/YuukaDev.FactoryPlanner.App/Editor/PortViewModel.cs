using System.Windows;
using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.App.Mvvm;
using YuukaDev.FactoryPlanner.App.State;
using YuukaDev.FactoryPlanner.Core.Calculation;
using YuukaDev.FactoryPlanner.Core.Plans;

namespace YuukaDev.FactoryPlanner.App.Editor;

/// <summary>口に付ける札の種類．</summary>
internal enum BadgeKind { None, Shortage, External, Headroom, Surplus }

/// <summary>箱の口（丸）の 1 つ．値が変わるプロパティは PropertyChanged を上げる（箱・線も同じ）．</summary>
internal sealed class PortViewModel : ObservableObject
{
    private PortResult? _result;
    private string _name = "";
    private string? _iconPath;
    private string _quantityText = "";
    private BadgeKind _badge;
    private string _badgeText = "";
    private string _hint = "";
    private bool _isPhantom;
    private bool _isDisposal;
    private bool _canConnect;
    private bool _isConnected;
    private Point _anchor;

    internal PortViewModel(NodeViewModel node, PortDirection direction, string productId)
    {
        Node = node;
        Direction = direction;
        ProductId = productId;
        Ref = new PortRef(node.Id, productId);
    }

    /// <summary>この口を持つ箱．</summary>
    public NodeViewModel Node { get; }

    /// <summary>入口か出口か．</summary>
    public PortDirection Direction { get; }

    /// <summary>入口か．</summary>
    public bool IsInput => Direction == PortDirection.Input;

    /// <summary>製品の ID．</summary>
    public string ProductId { get; }

    /// <summary>線の端としての指し方（箱の ID と製品の ID）．</summary>
    public PortRef Ref { get; }

    /// <summary>計算の結果．幻の丸は null．</summary>
    public PortResult? Result
    {
        get => _result;
        private set => Set(ref _result, value);
    }

    /// <summary>製品の名前．</summary>
    public string Name
    {
        get => _name;
        private set => Set(ref _name, value);
    }

    /// <summary>製品の絵のファイルの場所．無ければ null．</summary>
    public string? IconPath
    {
        get => _iconPath;
        private set => Set(ref _iconPath, value);
    }

    /// <summary>量の文字．捨てる入口は「届いた量 / 捨てられる量」．幻の丸は ""．</summary>
    public string QuantityText
    {
        get => _quantityText;
        private set => Set(ref _quantityText, value);
    }

    /// <summary>札の種類．</summary>
    public BadgeKind Badge
    {
        get => _badge;
        private set => Set(ref _badge, value);
    }

    /// <summary>札の文字．札が無ければ ""．</summary>
    public string BadgeText
    {
        get => _badgeText;
        private set => Set(ref _badgeText, value);
    }

    /// <summary>「あと何台で足りる」の文字．無ければ ""．</summary>
    public string Hint
    {
        get => _hint;
        private set
        {
            if (Set(ref _hint, value))
            {
                Raise(nameof(HasHint));
            }
        }
    }

    /// <summary><see cref="Hint"/> があるか．</summary>
    public bool HasHint => Hint.Length > 0;

    /// <summary>線の端だが，箱にその口が無い（幻の丸）．</summary>
    public bool IsPhantom
    {
        get => _isPhantom;
        private set => Set(ref _isPhantom, value);
    }

    /// <summary>捨てる入口か．</summary>
    public bool IsDisposal
    {
        get => _isDisposal;
        private set => Set(ref _isDisposal, value);
    }

    /// <summary>線をつなげるか（幻でなく，量が決まっている）．</summary>
    public bool CanConnect
    {
        get => _canConnect;
        private set => Set(ref _canConnect, value);
    }

    /// <summary>描いている線が 1 本以上あるか．</summary>
    public bool IsConnected
    {
        get => _isConnected;
        internal set => Set(ref _isConnected, value);
    }

    /// <summary>線の端の位置．Nodify が書く．</summary>
    public Point Anchor
    {
        get => _anchor;
        set => Set(ref _anchor, value);
    }

    /// <summary>計算の結果から，表示の値を入れ直す．</summary>
    /// <param name="result">この口の結果．幻の丸は null．</param>
    /// <param name="isDisposal">捨てる入口か．</param>
    /// <param name="state">名前・絵・言語を引く所．</param>
    internal void Update(PortResult? result, bool isDisposal, PlannerState state)
    {
        Result = result;
        IsPhantom = result is null;
        IsDisposal = isDisposal;
        CanConnect = result is { State: not PortState.UnknownQuantity };
        Name = state.ProductName(ProductId);
        IconPath = state.ProductIconPath(ProductId);
        QuantityText = result is null ? ""
            : isDisposal ? $"{DisplayText.Amount(result.Delivered)} / {DisplayText.Amount(result.Quantity)}"
            : DisplayText.Amount(result.Quantity);
        (Badge, BadgeText) = BadgeOf(result, state.Loc);
        Hint = result?.Hint is { } hint
            ? state.Loc.Format("hint.moreMachines", state.BuildingName(hint.BuildingId), hint.Count)
            : "";
    }

    // 札は，丸めた数字ではなく，計算の状態で決める．過不足なし・量が決まっていない口・幻の丸は，札なし．
    private static (BadgeKind Kind, string Text) BadgeOf(PortResult? result, Loc loc) => result?.State switch
    {
        PortState.Shortage => (BadgeKind.Shortage, loc.Format("badge.shortage", DisplayText.Amount(result.Gap))),
        PortState.External => (BadgeKind.External, loc["badge.external"]),
        PortState.Headroom => (BadgeKind.Headroom, loc.Format("badge.headroom", DisplayText.Amount(result.Gap))),
        PortState.Surplus => (BadgeKind.Surplus, loc.Format("badge.surplus", DisplayText.Amount(result.Gap))),
        _ => (BadgeKind.None, ""),
    };
}
