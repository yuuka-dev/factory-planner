using System.IO;
using System.Text;
using System.Text.Json;

namespace YuukaDev.FactoryPlanner.App.Localization;

/// <summary>
/// 画面の文言の表．画面の文言は，言語ごとのファイル <c>Localization/Strings/{コード}.json</c> だけに置く（EXE に埋め込む）．
/// <c>en.json</c> が元で，ほかの言語に無い鍵は，英語で出す．<c>{0}</c> などは <c>string.Format</c> の差し込み．
/// </summary>
internal static class Texts
{
    // 起動のときに 1 回だけ読む．書き換えないので，どのスレッドから引いてもよい
    private static readonly Catalog Loaded = Load();

    /// <summary>鍵の全部（英語のファイルの鍵．ファイルの順）．</summary>
    public static IReadOnlyList<string> Keys => Loaded.Keys;

    /// <summary>読めなかったファイルごとの 1 行．その言語は，空の表として扱っている．</summary>
    public static IReadOnlyList<string> LoadErrors => Loaded.Errors;

    /// <summary>言語のファイルにある分だけの表．ファイルが無い言語は，空．</summary>
    /// <param name="language">言語．</param>
    public static IReadOnlyDictionary<string, string> Table(UiLanguage language) => Loaded.Tables[language];

    /// <summary>
    /// 鍵の文言を返す．その言語に無ければ英語，英語にも無ければ鍵そのもの（画面を止めない）．
    /// </summary>
    /// <param name="language">言語．</param>
    /// <param name="key">鍵（<c>menu.file</c> など）．</param>
    public static string Get(UiLanguage language, string key) =>
        Lookup(Table(language), Table(UiLanguage.English), key);

    /// <summary><see cref="Get"/> の引き方．空文字は，無いと同じ．</summary>
    /// <param name="table">その言語の表．</param>
    /// <param name="english">英語の表．</param>
    /// <param name="key">鍵．</param>
    internal static string Lookup(IReadOnlyDictionary<string, string> table, IReadOnlyDictionary<string, string> english,
        string key) =>
        table.TryGetValue(key, out var text) && text.Length > 0 ? text
        : english.TryGetValue(key, out var fallback) && fallback.Length > 0 ? fallback
        : key;

    /// <summary>
    /// 言語のファイルの中身を読む．形は「鍵 → 文言」の平らなオブジェクトで，返す表は，ファイルの鍵の順．
    /// </summary>
    /// <param name="json">ファイルの中身．</param>
    /// <exception cref="FormatException">JSON でない，オブジェクトでない，値が文字列でない，同じ鍵が 2 回ある．</exception>
    internal static IReadOnlyDictionary<string, string> Parse(string json)
    {
        var table = new OrderedDictionary<string, string>(StringComparer.Ordinal);
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException("JSON のオブジェクトではありません");
            }

            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (property.Value.ValueKind != JsonValueKind.String)
                {
                    throw new FormatException($"値が文字列ではありません: {property.Name}");
                }

                if (!table.TryAdd(property.Name, property.Value.GetString()!))
                {
                    throw new FormatException($"同じ鍵が 2 回あります: {property.Name}");
                }
            }
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            // InvalidOperationException は，文字にできない \u の書き方（サロゲートの片割れ）を取り出したとき
            throw new FormatException($"JSON として読めません: {e.Message.ReplaceLineEndings(" ")}", e);
        }

        return table;
    }

    private static Catalog Load()
    {
        var assembly = typeof(Texts).Assembly;
        var tables = new Dictionary<UiLanguage, IReadOnlyDictionary<string, string>>();
        var errors = new List<string>();
        foreach (var language in UiLanguage.All)
        {
            var name = $"strings/{language.Code}.json";
            IReadOnlyDictionary<string, string> table = new OrderedDictionary<string, string>();
            using var stream = assembly.GetManifestResourceStream(name);
            if (stream is not null)
            {
                try
                {
                    using var reader = new StreamReader(stream, Encoding.UTF8);
                    table = Parse(reader.ReadToEnd());
                }
                catch (FormatException e)
                {
                    // 壊れた訳で，アプリを止めない（その言語は英語で出る）
                    errors.Add($"{name}: {e.Message}");
                }
            }

            tables.Add(language, table);
        }

        return new Catalog(tables, [.. tables[UiLanguage.English].Keys], errors);
    }

    // 読んだ結果
    private sealed record Catalog(
        IReadOnlyDictionary<UiLanguage, IReadOnlyDictionary<string, string>> Tables,
        IReadOnlyList<string> Keys,
        IReadOnlyList<string> Errors);
}
