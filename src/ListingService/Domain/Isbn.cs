namespace ListingService.Domain;

/// <summary>
/// ISBN handling. Any text is accepted as an ISBN (easier to demo), but a real ISBN is normalised to
/// ISBN-13 without hyphens, so the same book entered as "0-13-110362-8" (ISBN-10) and "978-0131103627"
/// (ISBN-13) is still recognised as one book.
/// </summary>
public static class Isbn
{
    public static bool TryNormalize(string? input, out string isbn13)
    {
        isbn13 = "";
        if (string.IsNullOrWhiteSpace(input)) return false;

        var compact = new string(input.Where(c => c is not ('-' or ' ')).ToArray()).ToUpperInvariant();

        if (compact.Length == 13 && compact.All(char.IsAsciiDigit) && Isbn13CheckDigit(compact) == compact[12] - '0')
        {
            isbn13 = compact;
            return true;
        }

        if (compact.Length == 10 && compact[..9].All(char.IsAsciiDigit)
            && (char.IsAsciiDigit(compact[9]) || compact[9] == 'X') && IsValidIsbn10(compact))
        {
            var withoutCheck = "978" + compact[..9];
            isbn13 = withoutCheck + Isbn13CheckDigit(withoutCheck);
            return true;
        }

        return false;
    }

    public static bool IsValid(string? input) => TryNormalize(input, out _);

    /// <summary>
    /// The key a book is stored under: a valid ISBN becomes ISBN-13 without hyphens,
    /// anything else is used as typed (trimmed).
    /// </summary>
    public static string ToKey(string input) =>
        TryNormalize(input, out var isbn13) ? isbn13 : input.Trim();

    // ISBN-10: sum of digit * weight (10..1) must be divisible by 11. 'X' means 10.
    private static bool IsValidIsbn10(string isbn10)
    {
        var sum = 0;
        for (var i = 0; i < 10; i++)
        {
            var value = isbn10[i] == 'X' ? 10 : isbn10[i] - '0';
            sum += value * (10 - i);
        }
        return sum % 11 == 0;
    }

    // ISBN-13: weights alternate 1,3,1,3... over the first 12 digits.
    private static int Isbn13CheckDigit(string digits)
    {
        var sum = 0;
        for (var i = 0; i < 12; i++)
        {
            sum += (digits[i] - '0') * (i % 2 == 0 ? 1 : 3);
        }
        return (10 - sum % 10) % 10;
    }
}
