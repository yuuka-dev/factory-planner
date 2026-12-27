using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Windows.Input;
using YuukaDev.FactoryPlanner.App.Mvvm;
using YuukaDev.FactoryPlanner.App.State;
using YuukaDev.FactoryPlanner.Core.Plans;
using Amounts = YuukaDev.FactoryPlanner.App.State.AmountText;

namespace YuukaDev.FactoryPlanner.App.Panels;

/// <summary>手入力の箱の 1 行．</summary>
internal sealed class ManualRowViewModel : ObservableObject
{
    private string _amountText;

    /// <summary>製品と，打ち直せる形の量の文字から作る．</summary>
    public ManualRowViewModel(string productId, string name, string? iconPath, string amountText)
    {
        ProductId = productId;
        Name = name;
        IconPath = iconPath;
        _amountText = amountText;
    }

    /// <summary>製品の ID．</summary>
    public string ProductId { get; }

    /// <summary>製品の名前．</summary>
    public string Name { get; }

    /// <summary>製品の絵のファイルの場所．無ければ null．</summary>
    public string? IconPath { get; }

    /// <summary>量の欄の文字（月あたり）．</summary>
    public string AmountText
    {
        get => _amountText;
        set
        {
            if (Set(ref _amountText, value))
            {
                Raise(nameof(IsValid));
            }
        }
    }

    /// <summary>量の文字が読めるか．</summary>
    public bool IsValid => Amounts.TryParseAmount(AmountText, out _);
}

/// <summary>足せる製品の 1 つ．</summary>
internal sealed record ProductChoice(string ProductId, string Name, string? IconPath);

/// <summary>手入力の箱の中身を変える窓の裏側．作った時点の言語とデータで作る．</summary>
internal sealed class ManualEditorViewModel : ObservableObject
{
    private readonly PlannerState _state;

    // 全部の製品と，その検索の対象の文字（名前と ID）．
    private readonly ImmutableArray<(ProductChoice Choice, string Haystack)> _all;

    private string _title;
    private string _searchText = "";
    private bool _canAccept;

    /// <summary>node が null なら新しい箱（題は既定の文字で，行は無い）．</summary>
    public ManualEditorViewModel(PlannerState state, ManualNode? node)
    {
        _state = state;
        _title = node?.Title ?? state.Loc["node.manual.defaultTitle"];
        Inputs = Load(node?.Inputs);
        Outputs = Load(node?.Outputs);
        Inputs.CollectionChanged += (_, _) => UpdateCanAccept();
        Outputs.CollectionChanged += (_, _) => UpdateCanAccept();
        _canAccept = AllValid();

        _all =
        [
            .. state.Dataset.Products.Select(product =>
            {
                var choice = new ProductChoice(product.Id, state.ProductName(product.Id), state.ProductIconPath(product.Id));
                return (choice, choice.Name + "\n" + choice.ProductId);
            }),
        ];
        Filter();

        AddInputCommand = new RelayCommand<ProductChoice>(choice => Add(Inputs, choice));
        AddOutputCommand = new RelayCommand<ProductChoice>(choice => Add(Outputs, choice));
        RemoveCommand = new RelayCommand<ManualRowViewModel>(Remove);
    }

    /// <summary>箱の題．</summary>
    public string Title
    {
        get => _title;
        set => Set(ref _title, value);
    }

    /// <summary>入口の行．</summary>
    public ObservableCollection<ManualRowViewModel> Inputs { get; }

    /// <summary>出口の行．</summary>
    public ObservableCollection<ManualRowViewModel> Outputs { get; }

    /// <summary>製品の検索の欄の文字．変えると，<see cref="Products"/> を絞り直す．</summary>
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (Set(ref _searchText, value))
            {
                Filter();
            }
        }
    }

    /// <summary>検索に当たる製品（データセットの順．検索が空なら全部）．検索のたびに，丸ごと差し替える．</summary>
    public ImmutableArray<ProductChoice> Products { get; private set; }

    /// <summary>当たる製品が無いか．</summary>
    public bool HasNoProducts => Products.IsEmpty;

    /// <summary>入口に製品を足す．引数は <see cref="ProductChoice"/>．</summary>
    public ICommand AddInputCommand { get; }

    /// <summary>出口に製品を足す．引数は <see cref="ProductChoice"/>．</summary>
    public ICommand AddOutputCommand { get; }

    /// <summary>行を消す．引数は <see cref="ManualRowViewModel"/>（どちらの側の行でも）．</summary>
    public ICommand RemoveCommand { get; }

    /// <summary>全部の行の量が読めるか（決定できるか）．</summary>
    public bool CanAccept => _canAccept;

    /// <summary>「決定」で受け取る結果．<see cref="CanAccept"/> が偽なら null．</summary>
    public ManualEdit? Result() =>
        CanAccept ? new ManualEdit(Title.Trim(), ToItems(Inputs), ToItems(Outputs)) : null;

    // 読めることを確かめた行を，計画の行にする．
    private static ImmutableList<ManualItem> ToItems(IEnumerable<ManualRowViewModel> rows) =>
        rows.Select(row =>
        {
            Amounts.TryParseAmount(row.AmountText, out var amount);
            return new ManualItem(row.ProductId, amount);
        }).ToImmutableList();

    // 同じ製品の行の量を足す．計画ファイルの量に上限は無いので，decimal の上限で止める（あふれると例外になる）．
    // どちらも 0 以上．上限で止めた量は読めない量になるので，そのまま決定はできない．
    private static decimal AddUpTo(decimal total, decimal amount) =>
        amount > decimal.MaxValue - total ? decimal.MaxValue : total + amount;

    // 箱の片側の行を読む．同じ製品の行は，量を足して 1 行にする（GroupBy は，最初に出てきた順にグループを返す）．
    private ObservableCollection<ManualRowViewModel> Load(ImmutableList<ManualItem>? items) =>
        new((items ?? []).GroupBy(item => item.ProductId).Select(group => CreateRow(
            group.Key,
            Amounts.FormatAmount(group.Aggregate(0m, (total, item) => AddUpTo(total, item.PerMonth))))));

    private ManualRowViewModel CreateRow(string productId, string amountText)
    {
        var row = new ManualRowViewModel(
            productId, _state.ProductName(productId), _state.ProductIconPath(productId), amountText);
        row.PropertyChanged += (_, _) => UpdateCanAccept();
        return row;
    }

    // その側に同じ製品の行があれば，何もしない．
    private void Add(ObservableCollection<ManualRowViewModel> side, ProductChoice? choice)
    {
        if (choice is null || side.Any(row => row.ProductId == choice.ProductId))
        {
            return;
        }

        side.Add(CreateRow(choice.ProductId, Amounts.FormatAmount(0m)));
    }

    private void Remove(ManualRowViewModel? row)
    {
        if (row is not null && !Inputs.Remove(row))
        {
            Outputs.Remove(row);
        }
    }

    private bool AllValid() => Inputs.Concat(Outputs).All(row => row.IsValid);

    // 行の量が変わるたびと，行を足す・消すたびに見直し，変わったときだけ知らせる．
    private void UpdateCanAccept() => Set(ref _canAccept, AllValid(), nameof(CanAccept));

    // いまの検索の文字で絞って，Products を差し替える．
    private void Filter()
    {
        var words = RecipeSearch.Words(_searchText);
        Products = [.. _all.Where(entry => RecipeSearch.Matches(entry.Haystack, words)).Select(entry => entry.Choice)];
        Raise(nameof(Products));
        Raise(nameof(HasNoProducts));
    }
}
