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

/// <summary>計画ファイル 1 つの中身．元に戻す・やり直しの対象は <c>Book</c> だけ．</summary>
/// <param name="Book">タブの並び（タブごとの計画と名前）．</param>
/// <param name="DatasetGameName">計画を組んだデータのゲーム名．無ければ null．</param>
/// <param name="Views">タブごとの画面の見え方（タブと同じ順）．足りない分は <see cref="PlanView.Default"/>．</param>
/// <param name="ActiveTab">選んでいたタブの位置（0 から）．範囲の外は，0 として扱う．</param>
public sealed record PlanDocument(PlanBook Book, string? DatasetGameName, ImmutableList<PlanView> Views, int ActiveTab)
{
    /// <summary>タブ 1 つ（名前は空）の計画ファイル．</summary>
    public PlanDocument(Plan plan, string? datasetGameName, PlanView view)
        : this(PlanBook.Single(plan), datasetGameName, [view], 0)
    {
    }

    /// <summary>選んでいたタブの計画．<c>with</c> で入れ替えると，そのタブだけが変わる．</summary>
    public Plan Plan
    {
        get => Book.Tabs[ShownTab].Plan;
        init => Book = PlanBookEdits.SetPlan(Book, Book.Tabs[ShownTab].Id, value);
    }

    /// <summary>選んでいたタブの見え方．<c>with</c> で入れ替えると，そのタブだけが変わる．</summary>
    public PlanView View
    {
        get => ViewOf(ShownTab);
        init
        {
            var views = Views;
            while (views.Count <= ShownTab)
            {
                views = views.Add(PlanView.Default);
            }

            Views = views.SetItem(ShownTab, value);
        }
    }

    // 選んでいたタブの位置．範囲の外なら，最初のタブ
    internal int ShownTab => ActiveTab >= 0 && ActiveTab < Book.Tabs.Count ? ActiveTab : 0;

    // その位置のタブの見え方
    internal PlanView ViewOf(int tab) => tab < Views.Count ? Views[tab] : PlanView.Default;
}

/// <summary>
/// 計画ファイル（<c>.fplan</c>）の読み書き．
/// 開いた計画の中身は，黙って消さない・書き換えない．中身がおかしいファイルは，直して開かずに <see cref="PlanFileException"/> にする．
/// 集落の入力（<c>settlement</c>）と自動で組む入力（<c>chain</c>）も同じで，型や形がおかしい値，読んで書き戻すと中身が変わる値が
/// あれば開かない．項目が無いのは空の入力．データに無い ID は，そのまま持つ．知らない項目は，箱や線と同じく無視する．
/// </summary>
public static class PlanFile
{
    /// <summary>
    /// 開ける形式の版の上限．書くときは，タブが 2 つ以上あるか名前を付けたタブがあれば版 3（タブを持つ形）．
    /// タブが 1 つで名前が空なら，これまでの形で，集落かラインの入力があれば 2，どちらも無ければ 1．
    /// 古い版のアプリは，知らない中身を保存で落とすので，版が新しいファイルは開くのを断る．
    /// </summary>
    public const int CurrentFormatVersion = 3;

    // タブを持つ形になった版．CurrentFormatVersion が先へ進んでも変わらない
    private const int TabsFormatVersion = 3;

    // 集落もラインも使わない計画の版（v1.1.0 が開ける）
    private const int BasicFormatVersion = 1;

    // 集落かラインの入力がある計画の版
    private const int InputsFormatVersion = 2;

    // 版 3 で根にあると，読まれずに保存で消える項目（タブの中にあるもの）
    private static readonly string[] TabContentNames = ["nodes", "links", "settlement", "chain", "view"];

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
            var version = CheckFormatVersion(root);
            RejectDuplicateNames(json);

            // dataset が無ければ，中の項目も「無い」になる
            TryGet(root, "dataset", out var dataset);
            var gameName = ReadString(dataset, "gameName");
            if (version >= TabsFormatVersion)
            {
                return ReadTabs(root, gameName);
            }

            // 版 1・2 の tabs は読まれないので，開くと保存で消える
            return TryGet(root, "tabs", out _)
                ? throw Invalid($"形式の版 {version} なのに，tabs があります．")
                : new PlanDocument(ReadPlan(root), gameName, ReadView(root));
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
        var tabs = document.Book.Tabs;

        // タブが 1 つで名前が空なら，タブを持たない形で書く（1.2.2 以前のアプリで開けて，中身も変わらない）
        var single = tabs.Count == 1 && tabs[0].Name.Length == 0;

        writer.WriteStartObject();
        writer.WriteNumber("formatVersion", single ? SingleFormatVersion(tabs[0].Plan) : TabsFormatVersion);

        writer.WriteStartObject("dataset");
        writer.WriteString("gameName", document.DatasetGameName);    // null は null と書かれる
        writer.WriteEndObject();

        if (single)
        {
            WriteContent(writer, tabs[0].Plan, document.ViewOf(0));
        }
        else
        {
            writer.WriteNumber("activeTab", document.ShownTab);
            writer.WriteStartArray("tabs");
            for (var i = 0; i < tabs.Count; i++)
            {
                writer.WriteStartObject();
                writer.WriteString("name", tabs[i].Name);
                WriteContent(writer, tabs[i].Plan, document.ViewOf(i));
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }

        writer.WriteEndObject();
    }

    private static int SingleFormatVersion(Plan plan) =>
        plan.Settlement.IsEmpty && plan.Chain.IsEmpty ? BasicFormatVersion : InputsFormatVersion;

    // 計画 1 つと見え方．版 1・2 では根に，版 3 ではタブの中に書く
    private static void WriteContent(Utf8JsonWriter writer, Plan plan, PlanView view)
    {
        writer.WriteStartArray("nodes");
        foreach (var node in plan.Nodes)
        {
            WriteNode(writer, node);
        }

        writer.WriteEndArray();

        writer.WriteStartArray("links");
        foreach (var link in plan.Links)
        {
            writer.WriteStartObject();
            WritePort(writer, "from", link.From);
            WritePort(writer, "to", link.To);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();

        // 何も入れていなければ書かない（集落を使わない計画のファイルは，これまでと同じになる）
        if (!plan.Settlement.IsEmpty)
        {
            WriteSettlement(writer, plan.Settlement);
        }

        if (!plan.Chain.IsEmpty)
        {
            WriteChain(writer, plan.Chain);
        }

        writer.WriteStartObject("view");
        writer.WriteNumber("x", FiniteOr(view.X, 0));
        writer.WriteNumber("y", FiniteOr(view.Y, 0));
        writer.WriteNumber("zoom", FiniteOr(view.Zoom, 1));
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
        // 読むときに断る形は書かない（開けないファイルを作らない）: 同じ製品の目標は足し，0 以下の量は落とす（解くときと同じ）
        foreach (var product in input.Targets.Where(target => target.PerMonth.Sign > 0)
            .GroupBy(target => target.ProductId, StringComparer.Ordinal))
        {
            var perMonth = product.Aggregate(Rational.Zero, (total, target) => total + target.PerMonth);
            writer.WriteStartObject();
            writer.WriteString("product", product.Key);
            writer.WriteNumber("perMonth", ChainToPlan.ToDecimal(perMonth));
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

    // 根と版を確かめて，版を返す．版が新しいファイルは，中身を調べる前に NewerVersion にする
    private static long CheckFormatVersion(JsonElement root)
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

        return version;
    }

    // 版 3（タブを持つ形）．タブの 1 つでもおかしければ，ファイル全体を開かない
    private static PlanDocument ReadTabs(JsonElement root, string? gameName)
    {
        if (TabContentNames.FirstOrDefault(name => TryGet(root, name, out _)) is { } misplaced)
        {
            throw Invalid($"形式の版 {TabsFormatVersion} なのに，根に {misplaced} があります．");
        }

        if (!TryGet(root, "tabs", out var list) || list.ValueKind != JsonValueKind.Array || list.GetArrayLength() == 0)
        {
            throw Invalid("tabs が，1 つ以上の要素を持つ配列ではありません．");
        }

        var tabs = ImmutableList.CreateBuilder<PlanTab>();
        var views = ImmutableList.CreateBuilder<PlanView>();
        foreach (var element in list.EnumerateArray())
        {
            var position = tabs.Count + 1;
            var name = "";
            try
            {
                if (element.ValueKind != JsonValueKind.Object)
                {
                    throw Invalid("タブがオブジェクトではありません．");
                }

                if (TryGetShaped(element, "name", JsonValueKind.String, out var value))
                {
                    name = value.GetString()!;
                }

                // タブの ID はファイルに無いので，位置から振る
                tabs.Add(new PlanTab($"t{position}", name, ReadPlan(element)));
                views.Add(ReadView(element));
            }
            catch (PlanFileException e)
            {
                var label = name.Length > 0 ? $"タブ {position}（{name}）" : $"タブ {position}";
                throw new PlanFileException(e.Error, $"{label}: {e.Message}", e);
            }
        }

        // activeTab は，view と同じく緩く読む
        var active = TryGet(root, "activeTab", out var number) && number.ValueKind == JsonValueKind.Number
            && number.TryGetInt32(out var index) && index >= 0 && index < tabs.Count
                ? index
                : 0;
        return new PlanDocument(new PlanBook(tabs.ToImmutable()), gameName, views.ToImmutable(), active);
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

    // 自動で組む入力．項目が無ければ空．おかしい値があれば，ファイルを開かない（読み飛ばすと，次の保存で消える）
    private static ChainInput ReadChain(JsonElement root)
    {
        if (!TryGetShaped(root, "chain", JsonValueKind.Object, out var chain))
        {
            return ChainInput.Empty;
        }

        var targets = ChainInput.Empty.Targets.ToBuilder();
        if (TryGetShaped(chain, "targets", JsonValueKind.Array, out var list))
        {
            var products = new HashSet<string>(StringComparer.Ordinal);
            foreach (var element in list.EnumerateArray())
            {
                var product = RequireId(element, "product");
                if (!TryGet(element, "perMonth", out var value) || value.ValueKind != JsonValueKind.Number
                    || !value.TryGetDecimal(out var perMonth) || perMonth <= 0)
                {
                    throw Invalid($"目標 {product} の量（perMonth）が，0 より大きい数ではありません．");
                }

                if (!products.Add(product))
                {
                    throw Invalid($"目標 {product} が 2 つあります．");
                }

                targets.Add(new ChainTarget(product, Rational.FromDecimal(perMonth)));
            }
        }

        var choices = ChainInput.Empty.Choices.ToBuilder();
        if (TryGetShaped(chain, "choices", JsonValueKind.Object, out var byProduct))
        {
            foreach (var property in byProduct.EnumerateObject())
            {
                choices[RequireName(property, "choices")] =
                    new ProcessKey(RequireId(property.Value, "building"), RequireId(property.Value, "recipe"));
            }
        }

        return new ChainInput(targets.ToImmutable(), choices.ToImmutable());
    }

    // 集落の入力．項目が無ければ空．おかしい値があれば，ファイルを開かない
    private static SettlementInput ReadSettlement(JsonElement root)
    {
        if (!TryGetShaped(root, "settlement", JsonValueKind.Object, out var settlement))
        {
            return SettlementInput.Empty;
        }

        long population = 0;
        if (TryGet(settlement, "population", out var number)
            && !(number.ValueKind == JsonValueKind.Number && number.TryGetInt64(out population) && population >= 0))
        {
            throw Invalid("人口（population）が，0 以上の整数ではありません．");
        }

        var foods = SettlementInput.Empty.FoodProductIds.ToBuilder();
        if (TryGetShaped(settlement, "foods", JsonValueKind.Array, out var list))
        {
            foreach (var food in list.EnumerateArray())
            {
                if (!foods.Add(AsId(food, "foods の要素")))
                {
                    throw Invalid($"食料 {food.GetString()} が 2 つあります．");
                }
            }
        }

        var modules = SettlementInput.Empty.ModuleByNeed.ToBuilder();
        if (TryGetShaped(settlement, "modules", JsonValueKind.Object, out var byNeed))
        {
            foreach (var property in byNeed.EnumerateObject())
            {
                modules[RequireName(property, "modules")] = AsId(property.Value, "modules の値");
            }
        }

        return new SettlementInput(
            population,
            ReadOptionalId(settlement, "housing"),
            foods.ToImmutable(),
            modules.ToImmutable(),
            ReadOptionalId(settlement, "hospital"),
            ReadOptionalId(settlement, "medicalProduct"));
    }

    // 項目があれば真．あるのに形（オブジェクトか配列か）が違えば，開かない
    private static bool TryGetShaped(JsonElement owner, string name, JsonValueKind kind, out JsonElement value)
    {
        if (!TryGet(owner, name, out value))
        {
            return false;
        }

        return value.ValueKind == kind ? true : throw Invalid($"{name} の形がおかしいです．");
    }

    // ID は，空でない文字列
    private static string AsId(JsonElement value, string what) =>
        value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } id
            ? id
            : throw Invalid($"{what} が，空でない文字列ではありません．");

    // 必ず要る ID の項目．owner がオブジェクトでないときも，「無い」になる
    private static string RequireId(JsonElement owner, string name) =>
        TryGet(owner, name, out var value) ? AsId(value, name) : throw Invalid($"{name} がありません．");

    // 無くてもよい ID の項目．無ければ null
    private static string? ReadOptionalId(JsonElement owner, string name) =>
        TryGet(owner, name, out var value) ? AsId(value, name) : null;

    // ID を名前にした項目の名前
    private static string RequireName(JsonProperty property, string what) =>
        property.Name.Length > 0 ? property.Name : throw Invalid($"{what} に，名前の無い項目があります．");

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
