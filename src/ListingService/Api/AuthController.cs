using System.ComponentModel.DataAnnotations;
using ListingService.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ListingService.Api;

public sealed record LoginRequest([Required] string Username, [Required] string Password);

[ApiController]
[Route("api/auth")]
public sealed class AuthController(TokenService tokens) : ControllerBase
{
    /// <summary>Log in with username and password and receive a JWT to send as "Authorization: Bearer &lt;token&gt;".</summary>
    [HttpPost("token")]
    [AllowAnonymous]
    [ProducesResponseType<TokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public ActionResult<TokenResponse> CreateToken(LoginRequest request)
    {
        var token = tokens.TryIssueToken(request.Username, request.Password);
        return token is null
            ? Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Invalid username or password")
            : Ok(token);
    }
}
