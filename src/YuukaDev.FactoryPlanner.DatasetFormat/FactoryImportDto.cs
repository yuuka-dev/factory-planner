using System.Collections.Generic;

namespace YuukaDev.FactoryPlanner.DatasetFormat;

/// <summary>取り込みのファイルの全体の入れ物．中身を詰めて <see cref="FactoryImportJsonWriter"/> に渡す．</summary>
public sealed class FactoryImportDto
{
    /// <summary>形式の版．</summary>
    public int FormatVersion { get; set; } = FactoryImportFields.CurrentFormatVersion;

    /// <summary>書き出した時刻．ISO 8601 の UTC．例 <c>2027-01-02T12:34:56Z</c>．</summary>
    public string CreatedAtUtc { get; set; } = "";

    /// <summary>機械の箱（建物 × レシピ × 台数）．</summary>
    public List<FactoryImportBoxDto> Boxes { get; } = new();

    /// <summary>箱どうしの線．</summary>
    public List<FactoryImportLinkDto> Links { get; } = new();

    /// <summary>箱にしなかったものなどの報告．</summary>
    public FactoryImportReportDto Report { get; } = new();
}

/// <summary>機械の箱の 1 つ．</summary>
public sealed class FactoryImportBoxDto
{
    /// <summary>建物の ID（<c>dataset.json</c> と同じ）．</summary>
    public string BuildingId { get; set; } = "";

    /// <summary>レシピの ID（<c>dataset.json</c> と同じ）．</summary>
    public string RecipeId { get; set; } = "";

    /// <summary>台数．1 以上．</summary>
    public int Count { get; set; }
}

/// <summary>線の 1 本．</summary>
public sealed class FactoryImportLinkDto
{
    /// <summary>出す側の箱（<see cref="FactoryImportDto.Boxes"/> の中の順の番号．0 から）．</summary>
    public int From { get; set; }

    /// <summary>受ける側の箱の番号．</summary>
    public int To { get; set; }

    /// <summary>流れる製品の ID．</summary>
    public string ProductId { get; set; } = "";
}

/// <summary>取り込みの報告．</summary>
public sealed class FactoryImportReportDto
{
    /// <summary>レシピを割り当てていない機械の数．</summary>
    public int MachinesWithoutRecipe { get; set; }

    /// <summary>レシピを 2 つ以上割り当てた機械の数．</summary>
    public int MachinesWithSeveralRecipes { get; set; }

    /// <summary>箱にしなかった，機械でない建物（建物ごとの数）．</summary>
    public List<FactoryImportOtherBuildingDto> OtherBuildings { get; } = new();

    /// <summary>上限に当たって，読むのを途中でやめたか．</summary>
    public bool Truncated { get; set; }
}

/// <summary>箱にしなかった建物の 1 種類．</summary>
public sealed class FactoryImportOtherBuildingDto
{
    /// <summary>建物の ID．</summary>
    public string Id { get; set; } = "";

    /// <summary>数．</summary>
    public int Count { get; set; }
}
