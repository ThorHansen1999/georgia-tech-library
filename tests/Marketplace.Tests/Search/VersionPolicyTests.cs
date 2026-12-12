using SearchService.Search;

namespace Marketplace.Tests.Search;

public class VersionPolicyTests
{
    [Fact]
    public void First_message_for_a_book_is_applied() => Assert.True(VersionPolicy.ShouldApply(null, 1));

    [Fact]
    public void Newer_version_is_applied() => Assert.True(VersionPolicy.ShouldApply(3, 4));

    [Fact]
    public void A_version_can_be_skipped_when_messages_arrive_out_of_order() => Assert.True(VersionPolicy.ShouldApply(3, 5));

    [Fact]
    public void Duplicate_is_ignored() => Assert.False(VersionPolicy.ShouldApply(4, 4));

    [Fact]
    public void Older_message_arriving_late_is_ignored() => Assert.False(VersionPolicy.ShouldApply(5, 4));
}
