using CleanClinic.Application.Accounts;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CleanClinic.Api.Controllers;

public sealed record LoginRequest(string? Username, string? Password);

[Route("api/auth")]
public sealed class AuthController(ISender sender, TokenIssuer tokens, ICurrentUser current, IConfiguration config) : ApiController(sender)
{
    [HttpPost("login"), AllowAnonymous, EnableRateLimiting("login")]
    public async Task<IActionResult> Login(LoginRequest body, CancellationToken ct)
    {
        var result = await Sender.Send(new AuthenticateQuery(body.Username ?? "", body.Password ?? ""), ct);
        if (result.IsFailure) return Problem(title: result.Error!.Message, statusCode: StatusCodes.Status401Unauthorized);

        var user = result.Value;
        Response.Cookies.Append(TokenIssuer.CookieName, tokens.Create(user), new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Secure = Request.IsHttps || Request.Headers["X-Forwarded-Proto"] == "https",
            MaxAge = TokenIssuer.Lifetime,
            Path = "/",
        });
        return Ok(new { user.Username, user.DisplayName, user.Role, user.DoctorId, permissions = Permissions.For(user.Role) });
    }

    [HttpPost("logout"), AllowAnonymous]
    public IActionResult Logout()
    {
        Response.Cookies.Delete(TokenIssuer.CookieName);
        return NoContent();
    }

    [HttpGet("me"), Authorize]
    public IActionResult Me()
    {
        var role = User.FindFirst("role")?.Value;
        return Ok(new
        {
            username = User.FindFirst("username")?.Value,
            displayName = User.Identity?.Name,
            role,
            doctorId = current.DoctorId,
            permissions = Permissions.For(role),
        });
    }

    // Chỉ để dùng thử: trang đăng nhập hiện sẵn tài khoản mẫu. Tắt bằng Demo:ShowAccounts = false.
    [HttpGet("demo-accounts"), AllowAnonymous]
    public IActionResult DemoAccounts() => config.GetValue<bool>("Demo:ShowAccounts")
        ? Ok(new { usernames = Infrastructure.DependencyInjection.DemoUsernames, password = config["Demo:Password"] })
        : Ok(new { usernames = Array.Empty<string>(), password = (string?)null });
}
