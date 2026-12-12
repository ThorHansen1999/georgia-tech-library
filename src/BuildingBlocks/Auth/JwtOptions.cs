namespace BuildingBlocks.Auth;

public sealed class JwtOptions
{
    public string Issuer { get; set; } = "gtl-marketplace";
    public string Audience { get; set; } = "gtl-marketplace";

    /// <summary>Shared HMAC key (min. 32 characters). Every service that validates tokens needs the same key.</summary>
    public string SigningKey { get; set; } = "";

    public int LifetimeMinutes { get; set; } = 60;
}

public static class Roles
{
    public const string Student = "Student";
    public const string Librarian = "Librarian";
}

/// <summary>Claim names used in our tokens (standard JWT names, no Microsoft URI mapping).</summary>
public static class ClaimNames
{
    public const string Subject = "sub";
    public const string Role = "role";
}
