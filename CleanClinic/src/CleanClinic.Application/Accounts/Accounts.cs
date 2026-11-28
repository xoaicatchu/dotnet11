using CleanClinic.Application.Abstractions;
using CleanClinic.Domain.Accounts;
using CleanClinic.Domain.Common;

namespace CleanClinic.Application.Accounts;

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string hash);
}

// Người đang gọi request. Api đọc từ token, Application chỉ biết interface này.
public interface ICurrentUser
{
    bool IsAdmin { get; }
    int? DoctorId { get; }
}

public sealed record UserSession(int UserId, string Username, string DisplayName, string Role, int? DoctorId);

public sealed record AuthenticateQuery(string Username, string Password) : IQuery<UserSession>;

internal sealed class AuthenticateHandler(IUserRepository users, IPasswordHasher hasher) : IQueryHandler<AuthenticateQuery, UserSession>
{
    // Một thông báo chung cho cả sai tên lẫn sai mật khẩu, để không lộ tên nào có thật.
    private static readonly Error Invalid = Error.Rule("Auth.InvalidCredentials", "Sai tên đăng nhập hoặc mật khẩu");

    public async Task<Result<UserSession>> Handle(AuthenticateQuery request, CancellationToken ct)
    {
        var user = await users.FindByUsernameAsync(request.Username, ct);
        if (user is null || !hasher.Verify(request.Password, user.PasswordHash)) return Invalid;

        return new UserSession(user.Id, user.Username, user.DisplayName, user.Role.ToString(), user.DoctorId);
    }
}
