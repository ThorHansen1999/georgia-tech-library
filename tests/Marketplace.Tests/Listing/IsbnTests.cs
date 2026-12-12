using ListingService.Domain;

namespace Marketplace.Tests.Listing;

public class IsbnTests
{
    [Theory]
    [InlineData("9780131103627", "9780131103627")]       // ISBN-13
    [InlineData("978-0-13-110362-7", "9780131103627")]   // with hyphens
    [InlineData("0131103628", "9780131103627")]          // ISBN-10 → converted to ISBN-13
    [InlineData("0-13-110362-8", "9780131103627")]
    [InlineData("080442957X", "9780804429573")]          // ISBN-10 with X as check digit
    [InlineData("080442957x", "9780804429573")]          // lower-case x
    public void Valid_isbns_are_normalised_to_isbn13(string input, string expected)
    {
        Assert.True(Isbn.TryNormalize(input, out var isbn13));
        Assert.Equal(expected, isbn13);
    }

    [Theory]
    [InlineData("9780131103620")]   // wrong check digit
    [InlineData("0131103627")]      // wrong ISBN-10 check digit
    [InlineData("978013110362")]    // too short
    [InlineData("97801311036270")]  // too long
    [InlineData("97801311O3627")]   // letter O instead of zero
    [InlineData("")]
    [InlineData(null)]
    public void Invalid_isbns_are_rejected(string? input)
    {
        Assert.False(Isbn.IsValid(input));
    }
}

public class IsbnKeyTests
{
    [Theory]
    [InlineData("0-13-110362-8", "9780131103627")]  // real ISBN-10 → ISBN-13, so it groups with the same book
    [InlineData("978-0-13-110362-7", "9780131103627")]
    [InlineData("123", "123")]                      // anything else is used as typed
    [InlineData("  DEMO-1  ", "DEMO-1")]            // ...but trimmed
    [InlineData("9780131103620", "9780131103620")]  // invalid check digit → kept as typed
    public void Key_is_normalised_isbn13_or_the_trimmed_text(string input, string expected)
    {
        Assert.Equal(expected, Isbn.ToKey(input));
    }
}
