using System.Collections.Immutable;
using YuukaDev.FactoryPlanner.App.State;

namespace YuukaDev.FactoryPlanner.App.Panels;

/// <summary>左の欄のタブ．</summary>
internal enum LeftTab { Recipes, Products, Buildings }

/// <summary>レシピの一覧を，何で絞り込んでいるか．</summary>
internal enum FocusKind { Product, Building }

/// <summary>素材のタブの 1 行．Counts は「作る N・使う M」．</summary>
internal sealed record ProductRow(string ProductId, string Name, string? IconPath, int MadeBy, int UsedBy, string Counts);

/// <summary>建物のタブの 1 行．Counts は「レシピ N」．IsLocked は，建物がはっきり未解放のとき．
/// Cost は 1 台を建てる資材で，不明か，ただのときは空．</summary>
internal sealed record BuildingRow(string BuildingId, string Name, string? IconPath, int RecipeCount, string Counts, bool IsLocked,
    ImmutableArray<BuildCostView> Cost);

/// <summary>レシピの一覧の絞り込み（素材か建物の 1 つ）．</summary>
internal sealed record RecipeFocus(FocusKind Kind, string Id, string Name, string? IconPath);
