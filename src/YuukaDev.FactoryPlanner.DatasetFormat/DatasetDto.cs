using System;
using System.Collections.Generic;

namespace YuukaDev.FactoryPlanner.DatasetFormat;

/// <summary>データセット（<c>dataset.json</c> の全体）の入れ物．中身を詰めて <see cref="DatasetJsonWriter"/> に渡す．</summary>
public sealed class DatasetDto
{
    /// <summary>形式の版．</summary>
    public int FormatVersion { get; set; } = DatasetFields.CurrentFormatVersion;

    /// <summary>書き出した時刻．ISO 8601 の UTC．例 <c>2026-12-27T13:27:00Z</c>．</summary>
    public string ExportedAtUtc { get; set; } = "";

    /// <summary>ゲームの名前（<c>game.name</c>）．</summary>
    public string GameName { get; set; } = "";

    /// <summary>ゲームの版（<c>game.version</c>）．</summary>
    public string GameVersion { get; set; } = "";

    /// <summary>名前を書いた言語（例 <c>ja-JP</c>）．いまの表示言語と英語（<c>en-US</c>）で，表示言語が英語なら 1 つ．</summary>
    public List<string> Languages { get; } = new();

    /// <summary>そのゲームで有効な MOD（本体と DLC を含む）．</summary>
    public List<ModDto> Mods { get; } = new();

    /// <summary>レシピの入出力，建設の資材，集落，農場に出てくる製品．</summary>
    public List<ProductDto> Products { get; } = new();

    /// <summary>レシピのある建物（解放していないものも含む）．</summary>
    public List<BuildingDto> Buildings { get; } = new();

    /// <summary>集落のデータ．読めなければ null（<c>settlement</c> を書かない）．</summary>
    public SettlementDto? Settlement { get; set; }

    /// <summary>農場・作物・肥料・畜産のデータ．読めなければ null（<c>farming</c> を書かない）．</summary>
    public FarmingDto? Farming { get; set; }
}

/// <summary>有効な MOD の 1 つ．</summary>
public sealed class ModDto
{
    /// <summary>MOD の ID．</summary>
    public string Id { get; set; } = "";

    /// <summary>MOD の表示名．</summary>
    public string DisplayName { get; set; } = "";

    /// <summary>MOD の版．</summary>
    public string Version { get; set; } = "";

    /// <summary>本体・DLC・そのほかの MOD の区別（<see cref="DatasetFields"/> の <c>ModKind…</c>）．</summary>
    public string Kind { get; set; } = "";
}

/// <summary>製品の 1 つ．</summary>
public sealed class ProductDto
{
    /// <summary>製品の ID．</summary>
    public string Id { get; set; } = "";

    /// <summary>製品の種類（<see cref="DatasetFields"/> の <c>ProductKind…</c>）．</summary>
    public string Kind { get; set; } = "";

    /// <summary>この製品を定義している MOD の ID．</summary>
    public string Mod { get; set; } = "";

    /// <summary>アイコンのファイル名（<see cref="DatasetFields.IconsFolder"/> の中）．無ければ null．</summary>
    public string? Icon { get; set; }

    /// <summary>言語コードごとの名前．</summary>
    public SortedDictionary<string, string> Names { get; } = new(StringComparer.Ordinal);
}

/// <summary>建物・農場・畜産の建物に共通の項目．</summary>
public abstract class BuildingBaseDto
{
    /// <summary>建物の ID．</summary>
    public string Id { get; set; } = "";

    /// <summary>この建物を定義している MOD の ID．</summary>
    public string Mod { get; set; } = "";

    /// <summary>アイコンのファイル名（<see cref="DatasetFields.IconsFolder"/> の中）．無ければ null．</summary>
    public string? Icon { get; set; }

    /// <summary>そのゲームで解放済みかどうか．</summary>
    public bool IsUnlocked { get; set; }

    /// <summary>1 台に要る労働者の数．</summary>
    public int Workers { get; set; }

    /// <summary>1 台を建てるのに要る資材．null は不明（<c>buildCost</c> を書かない），空ならただで建つ．</summary>
    public List<BuildCostItemDto>? BuildCost { get; set; }

    /// <summary>言語コードごとの名前．</summary>
    public SortedDictionary<string, string> Names { get; } = new(StringComparer.Ordinal);
}

/// <summary>建物の 1 つ．</summary>
public sealed class BuildingDto : BuildingBaseDto
{
    /// <summary>この建物のレシピ（解放していないものも含む）．</summary>
    public List<RecipeDto> Recipes { get; } = new();
}

/// <summary>建設の資材の 1 つ．</summary>
public sealed class BuildCostItemDto
{
    /// <summary>製品の ID．</summary>
    public string Product { get; set; } = "";

    /// <summary>1 台あたりの個数（1 以上）．</summary>
    public long Quantity { get; set; }
}

/// <summary>レシピの 1 つ．</summary>
public sealed class RecipeDto
{
    /// <summary>レシピの ID．</summary>
    public string Id { get; set; } = "";

    /// <summary>
    /// ゲームがレシピに持たせている，製品が消える理由（例 <c>General</c>）．
    /// <see cref="DatasetFields.DestroyReasonDumpedOnTerrain"/> なら，捨てるレシピ．
    /// </summary>
    public string DestroyReason { get; set; } = "";

    /// <summary>そのゲームで解放済みかどうか．</summary>
    public bool IsUnlocked { get; set; }

    /// <summary>1 回にかかる時間（ティック．1 か月 = 600 ティック）．</summary>
    public int DurationTicks { get; set; }

    /// <summary>1 台が使う電力（kW）．電力は，入出力の製品には入れない．</summary>
    public decimal ElectricityKw { get; set; }

    /// <summary>1 台が発電する電力（kW）．</summary>
    public decimal GeneratedKw { get; set; }

    /// <summary>言語コードごとの名前．ほとんどのレシピには無い（空なら <c>names</c> を書かない）．</summary>
    public SortedDictionary<string, string> Names { get; } = new(StringComparer.Ordinal);

    /// <summary>入力．</summary>
    public List<RecipeItemDto> Inputs { get; } = new();

    /// <summary>出力．</summary>
    public List<RecipeItemDto> Outputs { get; } = new();
}

/// <summary>レシピの入力か出力の 1 つ．</summary>
public sealed class RecipeItemDto
{
    /// <summary>製品の ID．</summary>
    public string Product { get; set; } = "";

    /// <summary>1 回あたりの量（<see cref="IsRate"/> が真なら，所要時間で割らない量）．決まっていなければ null．</summary>
    public decimal? Quantity { get; set; }

    /// <summary>ゲームの「月あたりに直さない」印．真なら，量を所要時間で割らず，そのまま台数を掛けて使う．</summary>
    public bool IsRate { get; set; }
}
