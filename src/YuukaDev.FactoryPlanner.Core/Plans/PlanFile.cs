using System.Buffers;
using System.Collections.Immutable;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using YuukaDev.FactoryPlanner.Core.Chains;
using YuukaDev.FactoryPlanner.Core.Numerics;
using YuukaDev.FactoryPlanner.Core.Settlements;

namespace YuukaDev.FactoryPlanner.Core.Plans;

/// <summary>画面の見え方（移動と拡大縮小）．</summary>
/// <param name="X">横の移動．</param>
/// <param name="Y">縦の移動．</param>
/// <param name="Zoom">拡大率．0 より大きい．</param>
public sealed record PlanView(double X, double Y, double Zoom)
{
    /// <summary>移動も拡大縮小もしていない見え方．</summary>
    public static PlanView Default { get; } = new(0, 0, 1);
}

/// <summary>計画ファイル 1 つの中身．元に戻す・やり直しの対象は <c>Plan</c> だけ．</summary>
/// <param name="Plan">箱と線と，集落の入力と，自動で組む入力．</param>
/// <param name="DatasetGameName">計画を組んだデータのゲーム名．無ければ null．</param>
/// <param name="View">画面の見え方．</param>
public sealed record PlanDocument(Plan Plan, string? DatasetGameName, PlanView View);

/// <summary>
/// 計画ファイル（<c>.fplan</c>）の読み書き．
/// 開いた計画の中身は，黙って消さない・書き換えない．中身がおかしいファイルは，直して開かずに <see cref="PlanFileException"/> にする．
/// ただし集落の入力（<c>settlement</c>）のおかしい値は，その項目だけを既定（0 か空）にして開く．
/// 自動で組む入力（<c>chain</c>）のおかしい要素は，その要素だけを読み飛ばす．
/// </summary>
public static class PlanFile
{
    /// <summary>書き出す形式の版．開けるのは，この版まで．</summary>
    public const int CurrentFormatVersion = 1;

    /// <summary>計画ファイルの拡張子．</summary>
    public const string Extension = ".fplan";

    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Indented = true,    // 字下げは 2 文字（既定のまま）
        NewLine = "\n",
        // かな・漢字などは \u にせず，そのまま書く．一部の字（全角の空白 U+3000，BMP の外の字など）は，.NET の決まりで \uXXXX の形になる（読めば元に戻る）．
        // HTML に埋め込むものではないので，< や > もそのまま書く緩い方でよい
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    // UTF-8 でないバイト列を，別の文字に置き換えずに例外にする
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>JSON の文字列にする．字下げは 2 文字，改行は <c>\n</c>，末尾に改行を 1 つ．</summary>
    public static string Serialize(PlanDocument document)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, WriterOptions))
        {
            WriteDocument(writer, document);
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan) + "\n";
    }

    /// <summary>JSON の文字列を読む．</summary>
    /// <exception cref="PlanFileException">JSON として読めないか，版が新しいか，中身がおかしい．</exception>
    public static PlanDocument Deserialize(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            CheckFormatVersion(root);
            RejectDuplicateNames(json);

            // dataset が無ければ，中の項目も「無い」になる
            TryGet(root, "dataset", out var dataset);
            return new PlanDocument(ReadPlan(root), ReadString(dataset, "gameName"), ReadView(root));
        }
        // 片方だけのサロゲートの \u 書きは，解析は通り，文字にするところで InvalidOperationException になる
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            throw new PlanFileException(PlanFileError.BrokenJson, "計画ファイルが JSON として読めません．", e);
        }
    }

    /// <summary>ファイルを読む．ファイルが無い・開けないときの例外は，そのまま投げる．</summary>
    /// <exception cref="PlanFileException">中身を開けない．</exception>
    public static PlanDocument Load(string path)
    {
        // 文字への変換は，ここで行う．File.ReadAllText は，先頭に BOM があると，渡した厳しい変換を使わず，
        // UTF-8 でないバイトを別の文字に置き換える．UTF-8 の BOM は，自分で飛ばす
        var body = File.ReadAllBytes(path).AsSpan();
        if (body.StartsWith(Encoding.UTF8.Preamble))
        {
            body = body[Encoding.UTF8.Preamble.Length..];
        }

        string json;
        try
        {
            // Shift_JIS などで保存し直されたファイルを，文字を置き換えて開くと，次の保存で中身が壊れる
            json = StrictUtf8.GetString(body);
        }
        catch (DecoderFallbackException e)
        {
            throw new PlanFileException(PlanFileError.BrokenJson, "計画ファイルが UTF-8 として読めません．", e);
        }

        return Deserialize(json);
    }

    /// <summary>
    /// ファイルに書く（BOM なしの UTF-8）．同じフォルダの一時ファイルに全部書いてから，元のファイルと置き換える．
    /// 失敗したときは，一時ファイルを消して，例外をそのまま投げる（元のファイルは残る）．
    /// </summary>
    public static void Save(string path, PlanDocument document)
    {
        var bytes = Encoding.UTF8.GetBytes(Serialize(document));    // GetBytes は BOM を付けない
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);    // 置き換える前に，中身をディスクまで書く（直後の電源断で空にしない）
            }

            File.Move(temporary, path, overwrite: true);
        }
        catch
        {
            DeleteIfPossible(temporary);
            throw;
        }
    }

    private static void DeleteIfPossible(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // 後始末の失敗で，もとの例外を隠さない
        }
    }

    private static void WriteDocument(Utf8JsonWriter writer, PlanDocument document)
    {
        writer.WriteStartObject();
        writer.WriteNumber("formatVersion", CurrentFormatVersion);

        writer.WriteStartObject("dataset");
        writer.WriteString("gameName", document.DatasetGameName);    // null は null と書かれる
        writer.WriteEndObject();

        writer.WriteStartArray("nodes");
        foreach (var node in document.Plan.Nodes)
        {
            WriteNode(writer, node);
        }

        writer.WriteEndArray();

        writer.WriteStartArray("links");
        foreach (var link in document.Plan.Links)
        {
            writer.WriteStartObject();
            WritePort(writer, "from", link.From);
            WritePort(writer, "to", link.To);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();

        // 何も入れていなければ書かない（集落を使わない計画のファイルは，これまでと同じになる）
        if (!document.Plan.Settlement.IsEmpty)
        {
            WriteSettlement(writer, document.Plan.Settlement);
        }

        if (!document.Plan.Chain.IsEmpty)
        {
            WriteChain(writer, document.Plan.Chain);
        }

        writer.WriteStartObject("view");
        writer.WriteNumber("x", FiniteOr(document.View.X, 0));
        writer.WriteNumber("y", FiniteOr(document.View.Y, 0));
        writer.WriteNumber("zoom", FiniteOr(document.View.Zoom, 1));
        writer.WriteEndObject();

        writer.WriteEndObject();
    }

    private static void WriteSettlement(Utf8JsonWriter writer, SettlementInput input)
    {
        writer.WriteStartObject("settlement");
        writer.WriteNumber("population", input.Population);
        WriteOptional(writer, "housing", input.HousingId);

        writer.WriteStartArray("foods");
        foreach (var food in input.FoodProductIds)
        {
            writer.WriteStringValue(food);
        }

        writer.WriteEndArray();

        writer.WriteStartObject("modules");
        foreach (var (need, module) in input.ModuleByNeed)
        {
            writer.WriteString(need, module);
        }

        writer.WriteEndObject();

        WriteOptional(writer, "hospital", input.HospitalId);
        WriteOptional(writer, "medicalProduct", input.MedicalProductId);
        writer.WriteEndObject();
    }

    private static void WriteChain(Utf8JsonWriter writer, ChainInput input)
    {
        writer.WriteStartObject("chain");
        writer.WriteStartArray("targets");
        foreach (var target in input.Targets)
        {
            writer.WriteStartObject();
            writer.WriteString("product", target.ProductId);
            writer.WriteNumber("perMonth", ChainToPlan.ToDecimal(target.PerMonth));
            writer.WriteEndObject();
        }

        writer.WriteEndArray();

        writer.WriteStartObject("choices");
        foreach (var (product, process) in input.Choices)
        {
            writer.WriteStartObject(product);
            writer.WriteString("building", process.BuildingId);
            writer.WriteString("recipe", process.RecipeId);
            writer.WriteEndObject();
        }

        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    // null は書かない
    private static void WriteOptional(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is not null)
        {
            writer.WriteString(name, value);
        }
    }

    private static void WriteNode(Utf8JsonWriter writer, PlanNode node)
    {
        switch (node)
        {
            case MachineNode machine:
                writer.WriteStartObject();
                writer.WriteString("id", machine.Id);
                writer.WriteString("kind", "machine");
                writer.WriteString("building", machine.BuildingId);
                writer.WriteString("recipe", machine.RecipeId);
                writer.WriteNumber("count", machine.Count);
                writer.WriteNumber("x", FiniteOr(machine.X, 0));
                writer.WriteNumber("y", FiniteOr(machine.Y, 0));
                writer.WriteEndObject();
                break;

            case ManualNode manual:
                writer.WriteStartObject();
                writer.WriteString("id", manual.Id);
                writer.WriteString("kind", "manual");
                writer.WriteString("title", manual.Title);
                WriteRows(writer, "inputs", manual.Inputs);
                WriteRows(writer, "outputs", manual.Outputs);
                writer.WriteNumber("x", FiniteOr(manual.X, 0));
                writer.WriteNumber("y", FiniteOr(manual.Y, 0));
                writer.WriteEndObject();
                break;

            case UnknownNode unknown:
                // 中身は元のまま書き，位置だけをいまのものにする（x と y が無ければ末尾に足される）
                var raw = JsonNode.Parse(unknown.RawJson)!.AsObject();
                raw["x"] = FiniteOr(unknown.X, 0);
                raw["y"] = FiniteOr(unknown.Y, 0);
                raw.WriteTo(writer);
                break;

            default:
                throw new NotSupportedException($"書き方の決まっていない箱です: {node.GetType().Name}");
        }
    }

    // 有限でない数（NaN や無限大）は JSON に書けず，保存が失敗するので，読むときの既定の値にして書く
    private static double FiniteOr(double value, double fallback) => double.IsFinite(value) ? value : fallback;

    private static void WriteRows(Utf8JsonWriter writer, string name, ImmutableList<ManualItem> rows)
    {
        writer.WriteStartArray(name);
        foreach (var row in rows)
        {
            writer.WriteStartObject();
            writer.WriteString("product", row.ProductId);
            writer.WriteNumber("perMonth", row.PerMonth);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static void WritePort(Utf8JsonWriter writer, string name, PortRef port)
    {
        writer.WriteStartObject(name);
        writer.WriteString("node", port.NodeId);
        writer.WriteString("product", port.ProductId);
        writer.WriteEndObject();
    }

    // 根と版を確かめる．版が新しいファイルは，中身を調べる前に NewerVersion にする
    private static void CheckFormatVersion(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new PlanFileException(PlanFileError.BrokenJson, "計画ファイルの根がオブジェクトではありません．");
        }

        // int に収まらない大きな版も「新しい版」にするので，long で読む
        if (!TryGet(root, "formatVersion", out var value) || value.ValueKind != JsonValueKind.Number
            || !value.TryGetInt64(out var version) || version < 1)
        {
            throw Invalid("形式の版（formatVersion）が，1 以上の整数ではありません．");
        }

        if (version > CurrentFormatVersion)
        {
            throw new PlanFileException(PlanFileError.NewerVersion,
                $"形式の版 {version} の計画は開けません（開けるのは版 {CurrentFormatVersion} まで）．");
        }
    }

    // 同じ名前の項目が 2 つあると，後のものだけが読まれて，前のものが保存で消える
    private static void RejectDuplicateNames(string json)
    {
        try
        {
            JsonDocument.Parse(json, new JsonDocumentOptions { AllowDuplicateProperties = false }).Dispose();
        }
        catch (JsonException e)
        {
            // この文字列は，重なりを許す読み方では読めているので，失敗の理由は重なりだけ
            throw new PlanFileException(PlanFileError.InvalidContent, "同じ名前の項目が 2 つあります．", e);
        }
    }

    private static Plan ReadPlan(JsonElement root)
    {
        var nodes = ImmutableList.CreateBuilder<PlanNode>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var element in ReadArray(root, "nodes"))
        {
            var node = ReadNode(element);
            if (!ids.Add(node.Id))
            {
                throw Invalid($"箱の ID {node.Id} が重なっています．");
            }

            nodes.Add(node);
        }

        // まったく同じ線は，最初の 1 本だけにする．先の箱が無い線は，消さずに持つ
        return new Plan(nodes.ToImmutable(), ReadArray(root, "links").Select(ReadLink).Distinct().ToImmutableList())
        {
            Settlement = ReadSettlement(root),
            Chain = ReadChain(root),
        };
    }

    // 自動で組む入力．項目が無ければ空．おかしい目標と選択は，その要素だけを読み飛ばす
    private static ChainInput ReadChain(JsonElement root)
    {
        // chain が無いか，オブジェクトでなければ，中の項目も「無い」になる
        TryGet(root, "chain", out var chain);

        var targets = ChainInput.Empty.Targets.ToBuilder();
        if (TryGet(chain, "targets", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var element in list.EnumerateArray())
            {
                if (ReadOptionalId(element, "product") is { } product
                    && TryGet(element, "perMonth", out var value) && value.ValueKind == JsonValueKind.Number
                    && value.TryGetDecimal(out var perMonth) && perMonth > 0)
                {
                    targets.Add(new ChainTarget(product, Rational.FromDecimal(perMonth)));
                }
            }
        }

        var choices = ChainInput.Empty.Choices.ToBuilder();
        if (TryGet(chain, "choices", out var byProduct) && byProduct.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in byProduct.EnumerateObject())
            {
                if (property.Name.Length > 0 && ReadOptionalId(property.Value, "building") is { } building
                    && ReadOptionalId(property.Value, "recipe") is { } recipe)
                {
                    choices[property.Name] = new ProcessKey(building, recipe);
                }
            }
        }

        return new ChainInput(targets.ToImmutable(), choices.ToImmutable());
    }

    // 集落の入力．項目が無ければ空．おかしい値は，その項目だけを既定にする（ファイル全体は失敗にしない）
    private static SettlementInput ReadSettlement(JsonElement root)
    {
        // settlement が無いか，オブジェクトでなければ，中の項目も「無い」になる
        TryGet(root, "settlement", out var settlement);

        var population = TryGet(settlement, "population", out var number) && number.ValueKind == JsonValueKind.Number
            && number.TryGetInt64(out var value)
                ? value
                : 0;

        var foods = SettlementInput.Empty.FoodProductIds.ToBuilder();
        if (TryGet(settlement, "foods", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var food in list.EnumerateArray())
            {
                if (food.ValueKind == JsonValueKind.String && food.GetString() is { Length: > 0 } id)
                {
                    foods.Add(id);
                }
            }
        }

        var modules = SettlementInput.Empty.ModuleByNeed.ToBuilder();
        if (TryGet(settlement, "modules", out var byNeed) && byNeed.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in byNeed.EnumerateObject())
            {
                if (property.Name.Length > 0 && property.Value.ValueKind == JsonValueKind.String
                    && property.Value.GetString() is { Length: > 0 } module)
                {
                    modules[property.Name] = module;
                }
            }
        }

        return new SettlementInput(
            population,   // 負は SettlementInput が 0 にする
            ReadOptionalId(settlement, "housing"),
            foods.ToImmutable(),
            modules.ToImmutable(),
            ReadOptionalId(settlement, "hospital"),
            ReadOptionalId(settlement, "medicalProduct"));
    }

    // 無いとき，文字列でないとき，空文字のときは null
    private static string? ReadOptionalId(JsonElement owner, string name) =>
        ReadString(owner, name) is { Length: > 0 } id ? id : null;

    private static PlanNode ReadNode(JsonElement element)
    {
        if (ReadString(element, "id") is not { Length: > 0 } id || ReadString(element, "kind") is not { } kind)
        {
            throw Invalid("id か kind の無い箱があります．");
        }

        var x = ReadNumber(element, "x") ?? 0;
        var y = ReadNumber(element, "y") ?? 0;
        return kind switch
        {
            "machine" => ReadMachineNode(element, id, x, y),
            "manual" => ReadManualNode(element, id, x, y),
            _ => ReadUnknownNode(element, id, kind, x, y),
        };
    }

    private static UnknownNode ReadUnknownNode(JsonElement element, string id, string kind, double x, double y)
    {
        // 中身は解かずに持つので，書き戻せることをここで確かめる
        // （片方だけのサロゲートがあると書くときに例外になり，開けたのに保存できない計画になる）
        using var writer = new Utf8JsonWriter(Stream.Null);
        element.WriteTo(writer);
        return new UnknownNode(id, kind, element.GetRawText(), x, y);
    }

    private static MachineNode ReadMachineNode(JsonElement element, string id, double x, double y)
    {
        if (ReadString(element, "building") is not { } building || ReadString(element, "recipe") is not { } recipe)
        {
            throw Invalid($"機械の箱 {id} に，building か recipe がありません．");
        }

        if (!TryGet(element, "count", out var value) || value.ValueKind != JsonValueKind.Number
            || !value.TryGetInt32(out var count) || count < 1)
        {
            throw Invalid($"機械の箱 {id} の台数（count）が，1 以上の整数ではありません．");
        }

        return new MachineNode(id, building, recipe, count, x, y);
    }

    private static ManualNode ReadManualNode(JsonElement element, string id, double x, double y)
    {
        var title = !TryGet(element, "title", out var value) ? ""
            : value.ValueKind == JsonValueKind.String ? value.GetString()!
            : throw Invalid($"手入力の箱 {id} の題（title）が文字列ではありません．");
        return new ManualNode(id, title, ReadRows(element, "inputs", id), ReadRows(element, "outputs", id), x, y);
    }

    private static ImmutableList<ManualItem> ReadRows(JsonElement node, string side, string nodeId) =>
        ReadArray(node, side).Select(row => ReadRow(row, nodeId)).ToImmutableList();

    private static ManualItem ReadRow(JsonElement row, string nodeId)
    {
        if (ReadString(row, "product") is not { } product)
        {
            throw Invalid($"手入力の箱 {nodeId} に，product の無い行があります．");
        }

        if (!TryGet(row, "perMonth", out var value) || value.ValueKind != JsonValueKind.Number
            || !value.TryGetDecimal(out var perMonth) || perMonth < 0)
        {
            throw Invalid($"手入力の箱 {nodeId} の {product} の量（perMonth）が，0 以上の数ではありません．");
        }

        return new ManualItem(product, perMonth);
    }

    private static PlanLink ReadLink(JsonElement link) => new(ReadPort(link, "from"), ReadPort(link, "to"));

    private static PortRef ReadPort(JsonElement link, string end)
    {
        // 線や端がオブジェクトでないときは，中の項目が「無い」になる
        TryGet(link, end, out var port);
        if (ReadString(port, "node") is not { } node || ReadString(port, "product") is not { } product)
        {
            throw Invalid($"線の {end} に，node か product がありません．");
        }

        return new PortRef(node, product);
    }

    private static PlanView ReadView(JsonElement root)
    {
        // view が無ければ，中の項目も「無い」になる
        TryGet(root, "view", out var view);
        var zoom = ReadNumber(view, "zoom") is double value && value > 0 ? value : 1;
        return new PlanView(ReadNumber(view, "x") ?? 0, ReadNumber(view, "y") ?? 0, zoom);
    }

    private static PlanFileException Invalid(string message) => new(PlanFileError.InvalidContent, message);

    // owner がオブジェクトで，name の項目があるときだけ true
    private static bool TryGet(JsonElement owner, string name, out JsonElement value)
    {
        value = default;
        return owner.ValueKind == JsonValueKind.Object && owner.TryGetProperty(name, out value);
    }

    // 無いときも，文字列でないときも null
    private static string? ReadString(JsonElement owner, string name) =>
        TryGet(owner, name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    // 無いとき，数でないとき，double に収まらないときは null（1e400 は無限大になり，書き戻せない）
    private static double? ReadNumber(JsonElement owner, string name) =>
        TryGet(owner, name, out var value) && value.ValueKind == JsonValueKind.Number
        && value.TryGetDouble(out var number) && double.IsFinite(number)
            ? number
            : null;

    // 項目が無ければ空．配列でないものを空とみなすと，保存で中身が消えるので，開かない
    private static IEnumerable<JsonElement> ReadArray(JsonElement owner, string name)
    {
        if (!TryGet(owner, name, out var value))
        {
            return [];
        }

        return value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray()
            : throw Invalid($"{name} が配列ではありません．");
    }
}
