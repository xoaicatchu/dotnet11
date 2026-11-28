using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using CleanClinic.Application.Accounts;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace CleanClinic.Api;

// Gắn lên từng action: [HasPermission(Permissions.AppointmentsManage)]. Mỗi quyền là một policy cùng tên.
public sealed class HasPermissionAttribute(string permission) : AuthorizeAttribute(permission);

// Đăng nhập xong server phát JWT, đặt trong cookie HttpOnly (JavaScript không đọc được).
// Token tự mang danh tính nên instance nào cũng kiểm được, không cần session dùng chung.
public sealed class TokenIssuer(SymmetricSecurityKey key)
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

        // RBAC: một policy cho mỗi quyền. Policy tra vai trò trong token với bảng Permissions của Application.
        var authorization = services.AddAuthorizationBuilder();
        foreach (var permission in Permissions.All)
            authorization.AddPolicy(permission, policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(context => Permissions.Allows(context.User.FindFirst("role")?.Value, permission)));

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
}
