using System.Collections.Immutable;

namespace YuukaDev.FactoryPlanner.Core.Imports;

/// <summary>読み込んだ取り込みのファイル（ゲームで囲った範囲の，箱と線）．</summary>
/// <param name="CreatedAtUtc">ゲームが書き出した時刻（UTC）．</param>
/// <param name="Boxes">機械の箱．</param>
/// <param name="Links">箱どうしの線．両端は <paramref name="Boxes"/> の中を指す．</param>
/// <param name="Report">箱にしなかったものなどの報告．</param>
public sealed record FactoryImport(DateTime CreatedAtUtc, ImmutableArray<ImportBox> Boxes, ImmutableArray<ImportLink> Links,
    ImportReport Report);

/// <summary>機械の箱の 1 つ（建物 × レシピ × 台数）．台数は 1 以上．</summary>
public sealed record ImportBox(string BuildingId, string RecipeId, int Count);

/// <summary>線の 1 本．</summary>
/// <param name="From">出す側の箱の番号（0 から）．</param>
/// <param name="To">受ける側の箱の番号．</param>
/// <param name="ProductId">製品の ID．</param>
public sealed record ImportLink(int From, int To, string ProductId);

/// <summary>取り込みの報告．</summary>
/// <param name="MachinesWithoutRecipe">レシピを割り当てていない機械の数．</param>
/// <param name="MachinesWithSeveralRecipes">レシピを 2 つ以上割り当てた機械の数．</param>
/// <param name="OtherBuildings">箱にしなかった，機械でない建物．</param>
/// <param name="Truncated">上限に当たって，ゲーム側で読むのを途中でやめたか．</param>
public sealed record ImportReport(int MachinesWithoutRecipe, int MachinesWithSeveralRecipes,
    ImmutableArray<ImportOtherBuilding> OtherBuildings, bool Truncated);

/// <summary>箱にしなかった建物の 1 種類．</summary>
public sealed record ImportOtherBuilding(string Id, int Count);
