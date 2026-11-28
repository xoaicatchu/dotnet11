using CleanClinic.Domain.Accounts;

namespace CleanClinic.Application.Accounts;

// RBAC: mỗi API đòi một quyền, mỗi vai trò có một tập quyền. Thêm vai trò hay đổi quyền chỉ sửa bảng dưới đây.
public static class Permissions
{
    public const string AppointmentsRead = "appointments.read";
    public const string AppointmentsManage = "appointments.manage";
    public const string NotificationsReceive = "notifications.receive";
    public const string RemindersRead = "reminders.read";

    public static readonly IReadOnlyList<string> All = [AppointmentsRead, AppointmentsManage, NotificationsReceive, RemindersRead];

    private static readonly Dictionary<Role, string[]> ByRole = new()
    {
        [Role.Admin] = [AppointmentsRead, AppointmentsManage, NotificationsReceive, RemindersRead],
        [Role.Doctor] = [AppointmentsRead, NotificationsReceive],
    };

    public static IReadOnlyList<string> For(string? role) => Enum.TryParse<Role>(role, out var parsed) ? ByRole[parsed] : [];

    public static bool Allows(string? role, string permission) => For(role).Contains(permission);
}
