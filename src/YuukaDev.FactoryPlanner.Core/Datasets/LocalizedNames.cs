using System.Collections.Immutable;
using YuukaDev.FactoryPlanner.DatasetFormat;

namespace YuukaDev.FactoryPlanner.Core.Datasets;

/// <summary>言語コードごとの名前．</summary>
public sealed class LocalizedNames
{
    /// <summary>画面の言語に合う名前が無いときに出す言語．</summary>
    private const string EnglishCode = "en-US";

    /// <summary>名前が 1 つも無いもの．</summary>
    public static LocalizedNames Empty { get; } = new([]);

    /// <summary>言語コードと名前の組から作る．同じ言語が 2 回あるときは，あとのもの．</summary>
    public LocalizedNames(IEnumerable<KeyValuePair<string, string>> byLanguage)
    {
        var names = ImmutableSortedDictionary.CreateBuilder<string, string>(StringComparer.Ordinal);
        foreach (var (language, name) in byLanguage)
        {
            names[language] = name;
        }

        ByLanguage = names.ToImmutable();
    }

    /// <summary>言語コードの順（Ordinal）に並んだ名前．</summary>
    public IReadOnlyDictionary<string, string> ByLanguage { get; }

    /// <summary>
    /// 画面の言語の名前．順は，(1) 言語コードがそのままのもの，(2) <see cref="LanguageMatch.Pick"/> で合うもの，
    /// (3) <c>en-US</c>，(4) 言語コードの順で最初のもの，(5) <paramref name="fallbackId"/>．
    /// 空文字の名前は「無い」として扱う．
    /// </summary>
    public string Resolve(string language, string fallbackId)
    {
        // 一覧と並べ替えで何度も呼ばれるので，そのまま当たるときは割り当てをしない
        return TryGetName(language, out var name) ? name : ResolveOther(language, fallbackId);
    }

    private string ResolveOther(string language, string fallbackId)
    {
        var named = ByLanguage.Where(static pair => pair.Value.Length > 0).Select(static pair => pair.Key);
        if (LanguageMatch.Pick(language, named) is { } matched)
        {
            return ByLanguage[matched];
        }

        if (TryGetName(EnglishCode, out var english))
        {
            return english;
        }

        // ByLanguage は言語コードの順に並んでいるので，最初に見つかる名前でよい
        return ByLanguage.Values.FirstOrDefault(static other => other.Length > 0) ?? fallbackId;
    }

    private bool TryGetName(string language, out string name)
    {
        if (ByLanguage.TryGetValue(language, out var found) && found.Length > 0)
        {
            name = found;
            return true;
        }

        name = "";
        return false;
    }
}
