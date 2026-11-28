using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using CleanClinic.Application.Accounts;
using CleanClinic.Application.Abstractions;
using CleanClinic.Application.Appointments;
using CleanClinic.Domain.Appointments;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CleanClinic.Tests;

// Luật phụ thuộc giữa các lớp được kiểm bằng test: ai thêm tham chiếu sai là build đỏ.
public class ArchitectureTests
{
    private static string[] References(Type marker) =>
        marker.Assembly.GetReferencedAssemblies().Select(a => a.Name!).ToArray();

    [Fact]
    public void Domain_depends_on_nothing() =>
        Assert.DoesNotContain(References(typeof(Appointment)), name =>
            name.StartsWith("CleanClinic.") || name.StartsWith("Microsoft.EntityFrameworkCore") ||
            name.StartsWith("Microsoft.AspNetCore") || name.StartsWith("Microsoft.Extensions"));

    [Fact]
    public void Application_knows_only_domain() =>
        Assert.DoesNotContain(References(typeof(IUnitOfWork)), name =>
            name is "CleanClinic.Infrastructure" or "CleanClinic.Api" ||
            name.StartsWith("Microsoft.EntityFrameworkCore") || name.StartsWith("Microsoft.AspNetCore") || name.StartsWith("Microsoft.Data"));

    [Fact]
    public void Handlers_are_internal_and_sealed()
    {
        var handlers = typeof(IUnitOfWork).Assembly.GetTypes().Where(t => t.IsClass && !t.IsAbstract && t.GetInterfaces()
            .Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRequestHandler<,>))).ToList();

        Assert.NotEmpty(handlers);
        Assert.All(handlers, h => Assert.True(h is { IsSealed: true, IsPublic: false }, h.Name));
    }

    // Không API nào được quên khai báo ai được gọi: hoặc [HasPermission]/[Authorize], hoặc [AllowAnonymous].
    [Fact]
    public void Every_controller_action_declares_who_may_call_it()
    {
        var actions = typeof(Program).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
            .SelectMany(t => t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            .ToList();

        Assert.NotEmpty(actions);
        Assert.All(actions, a => Assert.True(
            a.IsDefined(typeof(AuthorizeAttribute), true) || a.IsDefined(typeof(AllowAnonymousAttribute), true),
            $"{a.DeclaringType!.Name}.{a.Name}"));
    }

    [Theory]
    [InlineData("Admin", Permissions.AppointmentsManage, true)]
    [InlineData("Admin", Permissions.RemindersRead, true)]
    [InlineData("Doctor", Permissions.AppointmentsRead, true)]
    [InlineData("Doctor", Permissions.NotificationsReceive, true)]
    [InlineData("Doctor", Permissions.AppointmentsManage, false)]
    [InlineData("Doctor", Permissions.RemindersRead, false)]
    [InlineData("KhongCo", Permissions.AppointmentsRead, false)]
    public void Role_permission_matrix(string role, string permission, bool allowed) =>
        Assert.Equal(allowed, Permissions.Allows(role, permission));
}

// Đi trọn đường thật: HTTP -> endpoint -> pipeline -> handler -> EF Core -> SQLite.
public class ApiTests : IClassFixture<ApiTests.Factory>
{
    public sealed class Factory : WebApplicationFactory<Program>
    {
        private readonly string _db = Path.Combine(Path.GetTempPath(), $"cleanclinic-test-{Guid.NewGuid():N}.db");
        protected override void ConfigureWebHost(IWebHostBuilder builder) =>
            builder.UseSetting("ConnectionStrings:Default", $"Data Source={_db}");
    }

    private sealed record Created(Guid Id);

    private readonly Factory _factory;
    private readonly HttpClient _anonymous;
    private readonly DateOnly _tomorrow = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7).AddDays(1));

    public ApiTests(Factory factory)
    {
        _factory = factory;
        _anonymous = factory.CreateClient();
    }

    private ScheduleAppointmentCommand Book(int doctorId, int hour, string phone = "0901234567") =>
        new("Trần Văn An", phone, doctorId, new DateTimeOffset(_tomorrow.ToDateTime(new TimeOnly(hour, 0)), TimeSpan.FromHours(7)), "Khám tổng quát");

    // Mỗi client giữ cookie riêng. Mật khẩu lấy từ cấu hình Demo:Password, không viết cứng trong test.
    private async Task<HttpClient> LoginAsync(string username, string? password = null)
    {
        var client = _factory.CreateClient();
        password ??= _factory.Services.GetRequiredService<IConfiguration>()["Demo:Password"];
        var response = await client.PostAsJsonAsync("/api/auth/login", new { username, password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return client;
    }

    private string ListUrl(int? doctorId = null) =>
        $"/api/appointments?from={_tomorrow:yyyy-MM-dd}&days=1" + (doctorId is null ? "" : $"&doctorId={doctorId}");

    [Fact]
    public async Task Public_booking_conflicts_on_double_book_and_admin_cancel_frees_the_slot()
    {
        var first = await _anonymous.PostAsJsonAsync("/api/appointments", Book(1, 9));
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var id = (await first.Content.ReadFromJsonAsync<Created>())!.Id;

        var clash = await _anonymous.PostAsJsonAsync("/api/appointments", Book(1, 9, "0907654321"));
        Assert.Equal(HttpStatusCode.Conflict, clash.StatusCode);

        // Lịch công khai chỉ có giờ và trống/kín, không lộ tên bệnh nhân.
        var raw = await _anonymous.GetStringAsync($"/api/doctors/1/schedule?day={_tomorrow:yyyy-MM-dd}");
        Assert.DoesNotContain("Trần", raw);
        var schedule = await _anonymous.GetFromJsonAsync<List<SlotDto>>($"/api/doctors/1/schedule?day={_tomorrow:yyyy-MM-dd}");
        Assert.Equal(18, schedule!.Count);
        Assert.False(schedule.Single(s => s.StartsAt is { Hour: 9, Minute: 0 }).Free);

        var admin = await LoginAsync("admin");
        var cancel = await admin.PostAsJsonAsync($"/api/appointments/{id}/cancel", new { reason = "Bận việc" });
        Assert.Equal(HttpStatusCode.NoContent, cancel.StatusCode);

        var again = await _anonymous.PostAsJsonAsync("/api/appointments", Book(1, 9, "0907654321"));
        Assert.Equal(HttpStatusCode.Created, again.StatusCode);
    }

    [Fact]
    public async Task Staff_endpoints_need_login_and_wrong_password_is_rejected()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _anonymous.GetAsync(ListUrl())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _anonymous.GetAsync("/api/notifications/stream")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _anonymous.GetAsync("/api/auth/me")).StatusCode);

        var wrong = await _anonymous.PostAsJsonAsync("/api/auth/login", new { username = "admin", password = "sai-mat-khau" });
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
    }

    [Fact]
    public async Task Doctor_sees_only_own_appointments_and_cannot_cancel()
    {
        await _anonymous.PostAsJsonAsync("/api/appointments", Book(2, 10, "0911000002"));
        var other = await _anonymous.PostAsJsonAsync("/api/appointments", Book(3, 10, "0911000003"));
        var otherId = (await other.Content.ReadFromJsonAsync<Created>())!.Id;

        var doctor = await LoginAsync("bs.huong");

        // Cố xin lịch của bác sĩ 3 vẫn chỉ nhận lịch của mình (bác sĩ 2).
        var mine = await doctor.GetFromJsonAsync<List<AppointmentDto>>(ListUrl(3));
        Assert.NotEmpty(mine!);
        Assert.All(mine!, a => Assert.Equal(2, a.DoctorId));

        var cancel = await doctor.PostAsJsonAsync($"/api/appointments/{otherId}/cancel", new { reason = "Thử" });
        Assert.Equal(HttpStatusCode.Forbidden, cancel.StatusCode);

        var admin = await LoginAsync("admin");
        Assert.Equal(HttpStatusCode.Forbidden, (await doctor.GetAsync("/api/reminders")).StatusCode);
        var all = await admin.GetFromJsonAsync<List<AppointmentDto>>(ListUrl());
        Assert.Contains(all!, a => a.DoctorId == 2);
        Assert.Contains(all!, a => a.DoctorId == 3);
    }

    [Fact]
    public async Task New_booking_notifies_the_doctor_immediately()
    {
        var stream = _factory.Services.GetRequiredService<INotificationStream>();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await using var mine = stream.Subscribe(3, timeout.Token).GetAsyncEnumerator(timeout.Token);
        var someoneElse = stream.Subscribe(1, timeout.Token).GetAsyncEnumerator(timeout.Token);
        Assert.True(await mine.MoveNextAsync());            // ping đầu tiên: đã đăng ký xong
        Assert.True(await someoneElse.MoveNextAsync());

        var booked = await _anonymous.PostAsJsonAsync("/api/appointments", Book(3, 16, "0911000004"));
        var id = (await booked.Content.ReadFromJsonAsync<Created>())!.Id;

        Assert.True(await mine.MoveNextAsync());
        Assert.Equal("scheduled", mine.Current.Kind);
        Assert.Equal(id, mine.Current.AppointmentId);
        Assert.Equal("Trần Văn An", mine.Current.PatientName);

        // Bác sĩ 1 không nhận thông báo của bác sĩ 3.
        var nothing = someoneElse.MoveNextAsync().AsTask();
        Assert.NotSame(nothing, await Task.WhenAny(nothing, Task.Delay(300)));

        timeout.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => nothing);
    }

    [Fact]
    public async Task Bad_input_returns_400_and_admin_can_reschedule()
    {
        var bad = await _anonymous.PostAsJsonAsync("/api/appointments", Book(2, 11, "123"));
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);

        var created = await _anonymous.PostAsJsonAsync("/api/appointments", Book(1, 14, "0911222333"));
        var id = (await created.Content.ReadFromJsonAsync<Created>())!.Id;

        var admin = await LoginAsync("admin");
        var moved = await admin.PostAsJsonAsync($"/api/appointments/{id}/reschedule", new { startsAt = Book(1, 15).StartsAt });
        Assert.Equal(HttpStatusCode.NoContent, moved.StatusCode);

        var appointment = await admin.GetFromJsonAsync<AppointmentDto>($"/api/appointments/{id}");
        Assert.Equal(15, appointment!.StartsAt.Hour);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/appointments/{Guid.NewGuid()}")).StatusCode);
    }
}
