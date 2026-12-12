using BuildingBlocks.Auth;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ListingService.Auth;

public sealed class AuthUser
{
    public string Username { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string[] Roles { get; set; } = [];
}

public sealed class AuthUsersOptions
{
    /// <summary>Demo users from configuration. In a real system this would be a separate identity provider.</summary>
    public List<AuthUser> Users { get; set; } = [];
}

public sealed record TokenResponse(string AccessToken, string TokenType, DateTimeOffset ExpiresAt);

/// <summary>Checks username/password and issues a signed JWT carrying the user id ("sub") and roles.</summary>
public sealed class TokenService(IOptions<AuthUsersOptions> users, IOptions<JwtOptions> jwt, TimeProvider clock)
{
    // Used when the username does not exist, so a wrong username takes as long as a wrong password
    // (otherwise response time would reveal which usernames exist).
    private static readonly string DummyHash = PasswordHasher.Hash(Guid.NewGuid().ToString());

    public TokenResponse? TryIssueToken(string username, string password)
    {
        var user = users.Value.Users.FirstOrDefault(u => string.Equals(u.Username, username, StringComparison.OrdinalIgnoreCase));
        var passwordOk = PasswordHasher.Verify(password, user?.PasswordHash ?? DummyHash);
        if (user is null || !passwordOk) return null;

        var options = jwt.Value;
        var now = clock.GetUtcNow();
        var expires = now.AddMinutes(options.LifetimeMinutes);

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = options.Issuer,
            Audience = options.Audience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expires.UtcDateTime,
            SigningCredentials = new SigningCredentials(AuthExtensions.CreateSigningKey(options), SecurityAlgorithms.HmacSha256),
            Claims = new Dictionary<string, object>
            {
                [ClaimNames.Subject] = user.Username,
                [ClaimNames.Role] = user.Roles,
                ["jti"] = Guid.NewGuid().ToString()
            }
        };

        return new TokenResponse(new JsonWebTokenHandler().CreateToken(descriptor), "Bearer", expires);
    }
}
