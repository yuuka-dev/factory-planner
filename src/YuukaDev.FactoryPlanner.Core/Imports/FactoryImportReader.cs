using System.Collections.Immutable;
using System.Text.Json;
using YuukaDev.FactoryPlanner.DatasetFormat;

namespace YuukaDev.FactoryPlanner.Core.Imports;

/// <summary>
/// 取り込みのファイルを読んで <see cref="FactoryImport"/> にする．版・時刻・箱がおかしいファイルは，全体を読まない．
/// 使えない線と，報告の中の使えない値は，それだけを捨てる．知らない項目は無視する．
/// </summary>
public static class FactoryImportReader
{
    /// <summary>JSON の文字列を読む．</summary>
    /// <exception cref="FactoryImportException">読めないか，形式の版が新しい．</exception>
    public static FactoryImport Read(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return ReadRoot(document.RootElement);
        }
        // 片方だけのサロゲートの \u 書きは，解析は通り，文字にするところで InvalidOperationException になる
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            throw new FactoryImportException(FactoryImportError.Invalid, "取り込みのファイルが JSON として読めません．", e);
        }
    }

    private static FactoryImport ReadRoot(JsonElement root)
    {
        // 新しい版は中の形が違うかもしれないので，ほかの項目より先に版を見る（根がオブジェクトでなければ「無い」になる）
        if (!TryGet(root, FactoryImportFields.FormatVersion, out var versionValue)
            || versionValue.ValueKind != JsonValueKind.Number || !versionValue.TryGetInt64(out var version) || version < 1)
        {
            throw Invalid("取り込みのファイルに形式の版がありません．");
        }

        if (version > FactoryImportFields.CurrentFormatVersion)
        {
            throw new FactoryImportException(FactoryImportError.TooNew,
                $"形式の版 {version} の取り込みは読めません（読めるのは版 {FactoryImportFields.CurrentFormatVersion}）．");
        }

        var createdAt = ReadCreatedAt(root);
        var boxes = ReadBoxes(root);
        return new FactoryImport(createdAt, boxes, ReadLinks(root, boxes.Length), ReadReport(root));
    }

    private static DateTime ReadCreatedAt(JsonElement root) =>
        TryGet(root, FactoryImportFields.CreatedAtUtc, out var value) && value.ValueKind == JsonValueKind.String
            && value.TryGetDateTimeOffset(out var time)
            ? time.UtcDateTime
            : throw Invalid("取り込みのファイルの書き出した時刻が読めません．");

    private static ImmutableArray<ImportBox> ReadBoxes(JsonElement root)
    {
        if (!TryGet(root, FactoryImportFields.Boxes, out var array) || array.ValueKind != JsonValueKind.Array)
        {
            throw Invalid("取り込みのファイルに箱の一覧がありません．");
        }

        var boxes = ImmutableArray.CreateBuilder<ImportBox>();
        foreach (var box in array.EnumerateArray())
        {
            // 箱は 1 つでも欠けると線の番号がずれるので，ファイル全体を読まない
            if (ReadId(box, FactoryImportFields.BuildingId) is not { } buildingId
                || ReadId(box, FactoryImportFields.RecipeId) is not { } recipeId
                || ReadInt(box, FactoryImportFields.Count) is not { } count || count < 1)
            {
                throw Invalid($"取り込みのファイルの {boxes.Count + 1} 個目の箱が読めません．");
            }

            boxes.Add(new ImportBox(buildingId, recipeId, count));
        }

        return boxes.ToImmutable();
    }

    private static ImmutableArray<ImportLink> ReadLinks(JsonElement root, int boxCount)
    {
        var links = ImmutableArray.CreateBuilder<ImportLink>();
        var seen = new HashSet<ImportLink>();
        foreach (var item in ReadArray(root, FactoryImportFields.Links))
        {
            if (ReadInt(item, FactoryImportFields.From) is { } from && from >= 0 && from < boxCount
                && ReadInt(item, FactoryImportFields.To) is { } to && to >= 0 && to < boxCount
                && from != to
                && ReadId(item, FactoryImportFields.ProductId) is { } productId)
            {
                var link = new ImportLink(from, to, productId);
                if (seen.Add(link))
                {
                    links.Add(link);
                }
            }
        }

        return links.ToImmutable();
    }

    // report が無ければ，中の項目も「無い」になり，全部 0 になる
    private static ImportReport ReadReport(JsonElement root)
    {
        TryGet(root, FactoryImportFields.Report, out var report);
        var others = ImmutableArray.CreateBuilder<ImportOtherBuilding>();
        foreach (var item in ReadArray(report, FactoryImportFields.OtherBuildings))
        {
            if (ReadId(item, FactoryImportFields.Id) is { } id
                && ReadInt(item, FactoryImportFields.Count) is { } count && count >= 1)
            {
                others.Add(new ImportOtherBuilding(id, count));
            }
        }

        return new ImportReport(
            Math.Max(ReadInt(report, FactoryImportFields.MachinesWithoutRecipe) ?? 0, 0),
            Math.Max(ReadInt(report, FactoryImportFields.MachinesWithSeveralRecipes) ?? 0, 0),
            others.ToImmutable(),
            TryGet(report, FactoryImportFields.Truncated, out var truncated) && truncated.ValueKind == JsonValueKind.True);
    }

    private static FactoryImportException Invalid(string message) => new(FactoryImportError.Invalid, message);

    // owner がオブジェクトで，name の項目があるときだけ true
    private static bool TryGet(JsonElement owner, string name, out JsonElement value)
    {
        value = default;
        return owner.ValueKind == JsonValueKind.Object && owner.TryGetProperty(name, out value);
    }

    // ID は，文字列でないものも，空文字も「無い」
    private static string? ReadId(JsonElement owner, string name) =>
        TryGet(owner, name, out var value) && value.ValueKind == JsonValueKind.String
            && value.GetString() is { Length: > 0 } id ? id : null;

    private static int? ReadInt(JsonElement owner, string name) =>
        TryGet(owner, name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number
            : null;

    private static IEnumerable<JsonElement> ReadArray(JsonElement owner, string name) =>
        TryGet(owner, name, out var value) && value.ValueKind == JsonValueKind.Array ? value.EnumerateArray() : [];
}
