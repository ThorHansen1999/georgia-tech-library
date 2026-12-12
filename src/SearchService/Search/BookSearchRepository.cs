using Contracts;
using NRedisStack;
using NRedisStack.RedisStackCommands;
using NRedisStack.Search;
using NRedisStack.Search.Literals.Enums;
using StackExchange.Redis;

namespace SearchService.Search;

public sealed record BookSearchResult(string Isbn, string Title, string Author, int NewCount, int UsedCount);

public sealed record SearchPage(long Total, IReadOnlyList<BookSearchResult> Books);

/// <summary>
/// The search read model. Each book is a Redis hash "book:{isbn}", and a Redis Query Engine index on
/// the title (an inverted index: word → books) makes a search take the same time whether there are
/// 100 or 10 million books.
/// </summary>
public sealed class BookSearchRepository(IConnectionMultiplexer redis, ILogger<BookSearchRepository> logger)
{
    public const string IndexName = "idx:books";
    public const string KeyPrefix = "book:";

    private IDatabase Db => redis.GetDatabase();

    public static string KeyFor(string isbn) => KeyPrefix + isbn;

    /// <summary>Creates the index if it does not exist. Several instances may call this at the same time.</summary>
    public async Task EnsureIndexAsync(CancellationToken ct)
    {
        const int maxAttempts = 15;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                var ft = Db.FT();
                if ((await ft._ListAsync()).Any(name => name.ToString() == IndexName)) return;

                await ft.CreateAsync(IndexName,
                    FTCreateParams.CreateParams().On(IndexDataType.HASH).Prefix(KeyPrefix).NoStopwords(),
                    new Schema()
                        .AddTextField("title")
                        .AddTextField("author")
                        .AddTagField("isbn")
                        .AddNumericField("totalCount"));
                logger.LogInformation("Created search index {Index}", IndexName);
                return;
            }
            catch (RedisServerException ex) when (ex.Message.Contains("already exists", StringComparison.OrdinalIgnoreCase))
            {
                return; // Another instance created it first.
            }
            catch (Exception ex) when (attempt < maxAttempts && ex is RedisException or RedisConnectionException or TimeoutException)
            {
                logger.LogWarning(ex, "Redis not ready (attempt {Attempt}/{Max}). Retrying in 2 seconds", attempt, maxAttempts);
                await Task.Delay(TimeSpan.FromSeconds(2), ct);
            }
        }
    }

    /// <summary>
    /// Stores the book's new state if the message is newer than what we have (see <see cref="VersionPolicy"/>).
    /// Uses an optimistic Redis transaction: if another instance changes the version between our read and
    /// write, the write is discarded and we try again.
    /// </summary>
    /// <returns>True if applied, false if ignored as old or duplicate.</returns>
    public async Task<bool> UpsertAsync(StockChanged message)
    {
        var key = KeyFor(message.Isbn);
        for (var attempt = 1; attempt <= 10; attempt++)
        {
            var stored = await Db.HashGetAsync(key, "version");
            long? current = stored.HasValue ? (long)stored : null;
            if (!VersionPolicy.ShouldApply(current, message.Version)) return false;

            var transaction = Db.CreateTransaction();
            transaction.AddCondition(current is null
                ? Condition.HashNotExists(key, "version")
                : Condition.HashEqual(key, "version", current.Value));
            _ = transaction.HashSetAsync(key,
            [
                new HashEntry("isbn", message.Isbn),
                new HashEntry("title", message.Title),
                new HashEntry("author", message.Author),
                new HashEntry("newCount", message.NewCount),
                new HashEntry("usedCount", message.UsedCount),
                new HashEntry("totalCount", message.NewCount + message.UsedCount),
                new HashEntry("version", message.Version)
            ]);

            if (await transaction.ExecuteAsync()) return true;
        }

        throw new InvalidOperationException($"Could not update {key} after repeated concurrent changes.");
    }

    public async Task<SearchPage> SearchAsync(string query, int page, int pageSize)
    {
        var request = new Query(query)
            .Limit((page - 1) * pageSize, pageSize)
            .ReturnFields("isbn", "title", "author", "newCount", "usedCount")
            .Dialect(2);

        var result = await Db.FT().SearchAsync(IndexName, request);
        var books = result.Documents.Select(d => new BookSearchResult(
            (string)d["isbn"]!,
            (string)d["title"]!,
            (string)d["author"]!,
            (int)d["newCount"],
            (int)d["usedCount"])).ToList();

        return new SearchPage(result.TotalResults, books);
    }
}
