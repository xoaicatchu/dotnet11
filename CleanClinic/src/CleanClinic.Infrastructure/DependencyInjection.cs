using CleanClinic.Application.Abstractions;
using CleanClinic.Application.Accounts;
using CleanClinic.Application.Appointments;
using CleanClinic.Domain.Accounts;
using CleanClinic.Domain.Appointments;
using CleanClinic.Domain.People;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CleanClinic.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<ClinicDbContext>(o => o.UseSqlite(connectionString));
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<ClinicDbContext>());

        services.AddScoped<IAppointmentRepository, AppointmentRepository>();
        services.AddScoped<IPatientRepository, PatientRepository>();
        services.AddScoped<IDoctorRepository, DoctorRepository>();
        services.AddScoped<IClinicReadModel, ClinicReadModel>();

        services.AddSingleton<InMemoryReminders>();
        services.AddSingleton<IReminderScheduler>(sp => sp.GetRequiredService<InMemoryReminders>());
        services.AddSingleton<IReminderReadModel>(sp => sp.GetRequiredService<InMemoryReminders>());

        services.AddScoped<IUserRepository, UserRepository>();
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();

        services.AddSingleton<InMemoryNotificationHub>();
        services.AddSingleton<INotificationPublisher>(sp => sp.GetRequiredService<InMemoryNotificationHub>());
        services.AddSingleton<INotificationStream>(sp => sp.GetRequiredService<InMemoryNotificationHub>());

        services.TryAddSingleton(TimeProvider.System);
        return services;
    }

    // Tài khoản mẫu: 1 quản trị viên + mỗi bác sĩ 1 tài khoản, chung mật khẩu lấy từ cấu hình Demo:Password.
    public static readonly string[] DemoUsernames = ["admin", "bs.minh", "bs.huong", "bs.quang"];

    public static async Task InitializeDatabaseAsync(this IServiceProvider services, string demoPassword)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ClinicDbContext>();
        await db.Database.EnsureCreatedAsync();
        if (await db.Doctors.AnyAsync()) return;

        db.Doctors.AddRange(
            new Doctor(1, "BS. Nguyễn Minh", "Nội tổng quát"),
            new Doctor(2, "BS. Trần Thu Hương", "Nhi khoa"),
            new Doctor(3, "BS. Lê Quang", "Tai mũi họng"));

        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
        db.Users.AddRange(
            new UserAccount(DemoUsernames[0], "Quản trị viên", hasher.Hash(demoPassword), Role.Admin, null),
            new UserAccount(DemoUsernames[1], "BS. Nguyễn Minh", hasher.Hash(demoPassword), Role.Doctor, 1),
            new UserAccount(DemoUsernames[2], "BS. Trần Thu Hương", hasher.Hash(demoPassword), Role.Doctor, 2),
            new UserAccount(DemoUsernames[3], "BS. Lê Quang", hasher.Hash(demoPassword), Role.Doctor, 3));
        await db.SaveChangesAsync();
    }
}
