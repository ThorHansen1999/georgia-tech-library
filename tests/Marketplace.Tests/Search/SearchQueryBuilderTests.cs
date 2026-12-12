using SearchService.Search;

namespace Marketplace.Tests.Search;

public class SearchQueryBuilderTests
{
    [Fact]
    public void Words_become_prefix_terms_and_only_books_in_stock_are_returned()
    {
        Assert.Equal("@title:(intro* calc*) @totalCount:[1 +inf]", SearchQueryBuilder.Build("Intro Calc"));
    }

    [Fact]
    public void Query_syntax_in_user_input_is_stripped()
    {
        // Characters like @ | - ( ) * mean something in the Redis query language and must not get through.
        Assert.Equal("@title:(java* ai*) @totalCount:[1 +inf]", SearchQueryBuilder.Build("@java | -(ai*)"));
    }

    [Fact]
    public void Single_characters_are_matched_as_whole_words()
    {
        Assert.Equal("@title:(c programming*) @totalCount:[1 +inf]", SearchQueryBuilder.Build("C# programming"));
    }

    [Fact]
    public void Danish_letters_are_kept()
    {
        Assert.Equal("@title:(økonomi* bøger*) @totalCount:[1 +inf]", SearchQueryBuilder.Build("Økonomi bøger"));
    }

    [Fact]
    public void Duplicate_words_are_removed_and_the_number_of_words_is_capped()
    {
        Assert.Equal(["data"], SearchQueryBuilder.Tokenize("data DATA Data"));
        Assert.Equal(SearchQueryBuilder.MaxTerms, SearchQueryBuilder.Tokenize(string.Join(' ', Enumerable.Range(0, 30).Select(i => $"w{i}"))).Count);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("*-@!")]
    [InlineData(null)]
    public void Text_without_letters_or_digits_gives_no_query(string? text)
    {
        Assert.Null(SearchQueryBuilder.Build(text));
    }
}
