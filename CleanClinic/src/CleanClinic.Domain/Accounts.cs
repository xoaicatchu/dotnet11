using CleanClinic.Domain.Common;

namespace CleanClinic.Domain.Accounts;

public enum Role { Admin, Doctor }

// Tài khoản đăng nhập của nhân viên. Bác sĩ gắn với một DoctorId, quản trị viên thì không.
public sealed class UserAccount : AggregateRoot<int>
{
    private UserAccount() { }

    public UserAccount(string username, string displayName, string passwordHash, Role role, int? doctorId)
    {
        Username = username.Trim().ToLowerInvariant();
        DisplayName = displayName;
        PasswordHash = passwordHash;
        Role = role;
        DoctorId = doctorId;
    }

    public string Username { get; private set; } = "";
    public string DisplayName { get; private set; } = "";
    public string PasswordHash { get; private set; } = "";
    public Role Role { get; private set; }
    public int? DoctorId { get; private set; }
}

public interface IUserRepository
{
    Task<UserAccount?> FindByUsernameAsync(string username, CancellationToken ct);
}
