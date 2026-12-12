using System.Text.RegularExpressions;

namespace SearchService.Search;

/// <summary>
/// Turns the user's search text into a Redis Query Engine query.
/// <para>
/// "intro calc" → <c>@title:(intro* calc*) @totalCount:[1 +inf]</c>:
/// every word must match the start of a word in the title, and only books in stock are returned.
/// </para>
/// Only letters and digits are kept, so user input can never inject query syntax.
/// </summary>
public static partial class SearchQueryBuilder
{
    public const int MaxTerms = 10;

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex WordPattern();

    public static IReadOnlyList<string> Tokenize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return [];
        return WordPattern().Matches(text)
            .Select(m => m.Value.ToLowerInvariant())
            .Distinct()
            .Take(MaxTerms)
            .ToList();
    }

    /// <returns>The query, or null if the text contains no searchable words.</returns>
    public static string? Build(string? text)
    {
        var terms = Tokenize(text);
        if (terms.Count == 0) return null;

        // Prefix search needs at least 2 characters in Redis; a single character must match a whole word.
        var parts = terms.Select(t => t.Length >= 2 ? t + "*" : t);
        return $"@title:({string.Join(' ', parts)}) @totalCount:[1 +inf]";
    }
}
