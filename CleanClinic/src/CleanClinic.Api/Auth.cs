using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using CleanClinic.Application.Abstractions;
using CleanClinic.Application.Accounts;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace CleanClinic.Api;

// Đăng nhập xong server phát JWT, đặt trong cookie HttpOnly (JavaScript không đọc được).
// Token tự mang danh tính nên instance nào cũng kiểm được, không cần session dùng chung.
internal sealed class TokenIssuer(SymmetricSecurityKey key)
{
    public const string CookieName = "cc_auth";
    public const string Issuer = "cleanclinic";
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(8);

    public string Create(UserSession user)
    {
        var claims = new List<Claim>
        {
            new("sub", user.UserId.ToString()),
            new("username", user.Username),
            new("name", user.DisplayName),
            new("role", user.Role),
        };
        if (user.DoctorId is { } doctorId) claims.Add(new("doctor", doctorId.ToString()));

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Issuer = Issuer,
            Audience = Issuer,
            Expires = DateTime.UtcNow.Add(Lifetime),
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
        });
    }
}

internal sealed class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? User => accessor.HttpContext?.User;
    public bool IsAdmin => User?.IsInRole("Admin") == true;
    public int? DoctorId => int.TryParse(User?.FindFirst("doctor")?.Value, out var id) ? id : null;
}

public static class Auth
{
    public sealed record LoginBody(string? Username, string? Password);

    public static IServiceCollection AddClinicAuth(this IServiceCollection services, IConfiguration config)
    {
        // Khoá ký lấy từ cấu hình Auth:SigningKey (biến môi trường Auth__SigningKey). Không có thì sinh ngẫu nhiên:
        // vẫn chạy, nhưng mọi người phải đăng nhập lại mỗi lần app khởi động.
        var secret = config["Auth:SigningKey"];
        var key = new SymmetricSecurityKey(string.IsNullOrWhiteSpace(secret)
            ? RandomNumberGenerator.GetBytes(32)
            : SHA256.HashData(Encoding.UTF8.GetBytes(secret)));

        services.AddSingleton(new TokenIssuer(key));
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, CurrentUser>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
        {
            o.MapInboundClaims = false;
            o.TokenValidationParameters = new TokenValidationParameters
            {
                ValidIssuer = TokenIssuer.Issuer,
                ValidAudience = TokenIssuer.Issuer,
                IssuerSigningKey = key,
                NameClaimType = "name",
                RoleClaimType = "role",
            };
            o.Events = new JwtBearerEvents
            {
                OnMessageReceived = context =>
                {
                    context.Token = context.Request.Cookies[TokenIssuer.CookieName];
                    return Task.CompletedTask;
                },
            };
        });
        services.AddAuthorizationBuilder().AddPolicy("Admin", policy => policy.RequireRole("Admin"));

        // Chống dò mật khẩu: 20 lần đăng nhập mỗi phút cho một IP.
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(
                context.Request.Headers["X-Forwarded-For"].FirstOrDefault()?.Split(',')[0].Trim()
                    ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
        });
        return services;
    }

    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/auth");

        auth.MapPost("/login", async (LoginBody body, ISender sender, TokenIssuer tokens, HttpContext http, CancellationToken ct) =>
        {
            var result = await sender.Send(new AuthenticateQuery(body.Username ?? "", body.Password ?? ""), ct);
            if (result.IsFailure) return Results.Problem(title: result.Error!.Message, statusCode: StatusCodes.Status401Unauthorized);

            http.Response.Cookies.Append(TokenIssuer.CookieName, tokens.Create(result.Value), new CookieOptions
            {
                HttpOnly = true,
                SameSite = SameSiteMode.Lax,
                Secure = http.Request.IsHttps || http.Request.Headers["X-Forwarded-Proto"] == "https",
                MaxAge = TokenIssuer.Lifetime,
                Path = "/",
            });
            return Results.Ok(result.Value);
        }).RequireRateLimiting("login");

        auth.MapPost("/logout", (HttpContext http) =>
        {
            http.Response.Cookies.Delete(TokenIssuer.CookieName);
            return Results.NoContent();
        });

        auth.MapGet("/me", (ClaimsPrincipal user, ICurrentUser current) => Results.Ok(new
        {
            username = user.FindFirst("username")?.Value,
            displayName = user.Identity?.Name,
            role = current.IsAdmin ? "Admin" : "Doctor",
            doctorId = current.DoctorId,
        })).RequireAuthorization();

        // Chỉ để dùng thử: trang đăng nhập hiện sẵn tài khoản mẫu. Tắt bằng Demo:ShowAccounts = false.
        auth.MapGet("/demo-accounts", (IConfiguration config) => config.GetValue<bool>("Demo:ShowAccounts")
            ? Results.Ok(new { usernames = Infrastructure.DependencyInjection.DemoUsernames, password = config["Demo:Password"] })
            : Results.Ok(new { usernames = Array.Empty<string>(), password = (string?)null }));
    }
}
