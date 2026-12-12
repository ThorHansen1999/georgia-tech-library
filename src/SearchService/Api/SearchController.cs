using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using SearchService.Search;

namespace SearchService.Api;

public sealed record SearchResponse(string Query, int Page, int PageSize, long Total, IReadOnlyList<BookSearchResult> Results);

[ApiController]
[Route("api/books")]
public sealed class SearchController(BookSearchRepository books) : ControllerBase
{
    /// <summary>
    /// Search for books in stock by words in the title. Public - no login needed.
    /// Results are paged so the response size, and therefore the response time, stays bounded.
    /// </summary>
    [HttpGet("search")]
    [ProducesResponseType<SearchResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<SearchResponse>> Search(
        [FromQuery, Required, StringLength(200)] string q,
        [FromQuery, Range(1, 100)] int page = 1,
        [FromQuery, Range(1, 50)] int pageSize = 20)
    {
        var query = SearchQueryBuilder.Build(q);
        if (query is null)
        {
            ModelState.AddModelError(nameof(q), "The search text must contain at least one letter or digit.");
            return ValidationProblem(ModelState);
        }

        var result = await books.SearchAsync(query, page, pageSize);
        return new SearchResponse(q, page, pageSize, result.Total, result.Books);
    }
}
