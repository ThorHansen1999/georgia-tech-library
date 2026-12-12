namespace SearchService.Search;

/// <summary>
/// The rule that makes the search read model idempotent and safe against out-of-order delivery:
/// a StockChanged message is only applied if it is newer than what we already have.
/// </summary>
public static class VersionPolicy
{
    public static bool ShouldApply(long? currentVersion, long incomingVersion) =>
        currentVersion is null || incomingVersion > currentVersion;
}
