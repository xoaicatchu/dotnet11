using CleanClinic.Application.Abstractions;
using CleanClinic.Application.Accounts;
using CleanClinic.Application.Appointments;
using CleanClinic.Domain.Common;
using Microsoft.AspNetCore.Diagnostics;

namespace CleanClinic.Api;

// Endpoint chỉ làm 3 việc: nhận HTTP, gửi command/query, đổi Result thành HTTP. Không có logic nghiệp vụ.
public static class Endpoints
{
    public sealed record CancelBody(string Reason);
    public sealed record RescheduleBody(DateTimeOffset StartsAt);

    public static void MapClinicEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api");

        // ── Công khai: bệnh nhân xem giờ trống và tự đặt lịch ──────────────────
        api.MapGet("/doctors", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetDoctorsQuery(), ct)).ToHttp());

        api.MapGet("/doctors/{id:int}/schedule", async (int id, DateOnly day, ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetDoctorScheduleQuery(id, day), ct)).ToHttp());

        api.MapPost("/appointments", async (ScheduleAppointmentCommand command, ISender sender, CancellationToken ct) =>
        {
            var result = await sender.Send(command, ct);
            return result.IsSuccess
                ? Results.Created($"/api/appointments/{result.Value}", new { id = result.Value })
                : result.ToProblem();
        });

        // ── Đã đăng nhập (quản trị viên hoặc bác sĩ) ───────────────────────────
        var staff = api.MapGroup("").RequireAuthorization();

        staff.MapGet("/appointments", async (DateOnly from, int? days, int? doctorId, ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetAppointmentsQuery(from, days ?? 7, doctorId), ct)).ToHttp());

        // Kết nối SSE mở suốt. Bác sĩ chỉ nhận thông báo của mình, quản trị viên nhận tất cả.
        staff.MapGet("/notifications/stream", (ICurrentUser user, INotificationStream stream, CancellationToken ct) =>
            TypedResults.ServerSentEvents(stream.Subscribe(user.IsAdmin ? null : user.DoctorId ?? -1, ct), eventType: "notification"));

        // ── Chỉ quản trị viên ──────────────────────────────────────────────────
        var admin = api.MapGroup("").RequireAuthorization("Admin");

        admin.MapGet("/appointments/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetAppointmentQuery(id), ct)).ToHttp());

        admin.MapPost("/appointments/{id:guid}/reschedule", async (Guid id, RescheduleBody body, ISender sender, CancellationToken ct) =>
            (await sender.Send(new RescheduleAppointmentCommand(id, body.StartsAt), ct)).ToHttp());

        admin.MapPost("/appointments/{id:guid}/cancel", async (Guid id, CancelBody body, ISender sender, CancellationToken ct) =>
            (await sender.Send(new CancelAppointmentCommand(id, body.Reason), ct)).ToHttp());

        admin.MapPost("/appointments/{id:guid}/check-in", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new CheckInAppointmentCommand(id), ct)).ToHttp());

        admin.MapGet("/reminders", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetRemindersQuery(), ct)).ToHttp());
    }

    public static IResult ToHttp(this Result result) => result.IsSuccess ? Results.NoContent() : result.ToProblem();

    public static IResult ToHttp<T>(this Result<T> result) => result.IsSuccess ? Results.Ok(result.Value) : result.ToProblem();

    public static IResult ToProblem(this Result result)
    {
        var error = result.Error!;
        var status = error.Type switch
        {
            ErrorType.Validation => StatusCodes.Status400BadRequest,
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status422UnprocessableEntity,
        };
        return Results.Problem(title: error.Message, statusCode: status,
            extensions: new Dictionary<string, object?> { ["code"] = error.Code, ["errors"] = error.Fields });
    }
}

internal sealed class ConflictExceptionHandler(IProblemDetailsService problems) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        if (exception is not ConflictException) return false;

        context.Response.StatusCode = StatusCodes.Status409Conflict;
        return await problems.TryWriteAsync(new()
        {
            HttpContext = context,
            ProblemDetails = new() { Status = StatusCodes.Status409Conflict, Title = exception.Message, Extensions = { ["code"] = "Conflict" } },
        });
    }
}
