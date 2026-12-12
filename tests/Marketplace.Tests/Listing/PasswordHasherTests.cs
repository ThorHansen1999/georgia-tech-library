using ListingService.Auth;

namespace Marketplace.Tests.Listing;

public class PasswordHasherTests
{
    [Fact]
    public void Correct_password_verifies()
    {
        var hash = PasswordHasher.Hash("Passw0rd!");
        Assert.True(PasswordHasher.Verify("Passw0rd!", hash));
    }

    [Fact]
    public void Wrong_password_fails()
    {
        var hash = PasswordHasher.Hash("Passw0rd!");
        Assert.False(PasswordHasher.Verify("passw0rd!", hash));
    }

    [Fact]
    public void Same_password_gets_different_hashes_because_of_the_salt()
    {
        Assert.NotEqual(PasswordHasher.Hash("Passw0rd!"), PasswordHasher.Hash("Passw0rd!"));
    }

    [Fact]
    public void Malformed_hash_fails_instead_of_throwing()
    {
        Assert.False(PasswordHasher.Verify("Passw0rd!", "not-a-hash"));
    }
}
