using System.ComponentModel.DataAnnotations;
using Contracts;
using ListingService.Api;

namespace Marketplace.Tests.Listing;

public class ListingValidationTests
{
    private static NewListing ValidBook() => new()
    {
        Isbn = "978-0-13-110362-7",
        Title = "The C Programming Language",
        Author = "Kernighan & Ritchie",
        Condition = BookCondition.Used,
        Price = 150m,
        Quantity = 1
    };

    private static List<string> Errors(object model)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true);
        return results.SelectMany(r => r.MemberNames).ToList();
    }

    [Fact]
    public void A_valid_book_has_no_errors() => Assert.Empty(Errors(ValidBook()));

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public void Quantity_must_be_between_1_and_100(int quantity)
    {
        var book = ValidBook();
        book.Quantity = quantity;
        Assert.Contains(nameof(NewListing.Quantity), Errors(book));
    }

    [Fact]
    public void Price_must_be_positive()
    {
        var book = ValidBook();
        book.Price = 0m;
        Assert.Contains(nameof(NewListing.Price), Errors(book));
    }

    [Fact]
    public void Isbn_checksum_is_validated()
    {
        var book = ValidBook();
        book.Isbn = "9780131103620";
        Assert.Contains(nameof(NewListing.Isbn), Errors(book));
    }

    [Fact]
    public void Condition_is_required()
    {
        var book = ValidBook();
        book.Condition = null;
        Assert.Contains(nameof(NewListing.Condition), Errors(book));
    }

    [Fact]
    public void A_request_must_contain_between_1_and_50_books()
    {
        Assert.Contains(nameof(CreateListingsRequest.Books), Errors(new CreateListingsRequest { Books = [] }));
        Assert.Contains(nameof(CreateListingsRequest.Books),
            Errors(new CreateListingsRequest { Books = Enumerable.Range(0, 51).Select(_ => ValidBook()).ToList() }));
    }
}
