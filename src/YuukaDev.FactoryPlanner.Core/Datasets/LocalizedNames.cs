using System.Collections.Immutable;

namespace YuukaDev.FactoryPlanner.Core.Datasets;

/// <summary>言語コードごとの名前．</summary>
public sealed class LocalizedNames
{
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
    /// 選んだ言語の名前．無ければ，ほかの言語のうち言語コードの順で最初のもの．それも無ければ <paramref name="fallbackId"/>．
    /// 空文字の名前は「無い」として扱う．
    /// </summary>
    public string Resolve(string language, string fallbackId)
    {
        if (ByLanguage.TryGetValue(language, out var name) && name.Length > 0)
        {
            return name;
        }

        // ByLanguage は言語コードの順に並んでいるので，最初に見つかる名前でよい
        return ByLanguage.Values.FirstOrDefault(static other => other.Length > 0) ?? fallbackId;
    }
}
