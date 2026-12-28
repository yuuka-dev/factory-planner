using System.Collections.Immutable;
using System.Text;
using YuukaDev.FactoryPlanner.App.State;
using YuukaDev.FactoryPlanner.Core.Datasets;

namespace YuukaDev.FactoryPlanner.App.Panels;

/// <summary>検索の当て方（左の一覧と，手入力の箱の製品の検索が使う）．</summary>
internal static class RecipeSearch
{
    /// <summary>語に分ける．NFKC に直して（全角の英数字と空白を半角にする），空白で区切る．空の語は入れない．</summary>
    public static ImmutableArray<string> Words(string? text) =>
        string.IsNullOrEmpty(text)
            ? []
            : [.. Normalize(text).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)];

    /// <summary>語の全部が haystack に含まれるか（haystack も NFKC に直す．大文字・小文字を区別しない）．語が無ければ真．</summary>
    public static bool Matches(string haystack, ImmutableArray<string> words)
    {
        if (words.IsEmpty)
        {
            return true;
        }

        var normalized = Normalize(haystack);
        return words.All(word => normalized.Contains(word, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// 検索の対象: 建物の名前と ID，レシピの ID，入出力の製品の名前と ID を，改行でつないだもの．名前は，いまの言語のもの．
    /// </summary>
    public static string Haystack(Building building, Recipe recipe, PlannerState state)
    {
        var products = recipe.Inputs.Concat(recipe.Outputs).Select(item => item.ProductId).Distinct();
        IEnumerable<string> parts =
        [
            state.BuildingName(building.Id), building.Id, recipe.Id,
            .. products.SelectMany(id => new[] { state.ProductName(id), id }),
        ];

        return string.Join('\n', parts);
    }

    // NFKC にする．半端なサロゲート（貼り付けなどで入りうる）があると Normalize は例外を投げるので，先に U+FFFD に置き換える．
    private static string Normalize(string text) =>
        string.Concat(text.EnumerateRunes()).Normalize(NormalizationForm.FormKC);
}
