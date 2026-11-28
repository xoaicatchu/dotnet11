using CleanClinic.Application.Accounts;
using CleanClinic.Application.Appointments;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CleanClinic.Api.Controllers;

public sealed record ScheduleAppointmentRequest(string? PatientName, string? Phone, int DoctorId, DateTimeOffset StartsAt, string? Reason);
public sealed record RescheduleAppointmentRequest(DateTimeOffset StartsAt);
public sealed record CancelAppointmentRequest(string? Reason);

[Route("api/appointments")]
public sealed class AppointmentsController(ISender sender) : ApiController(sender)
{
    // Bệnh nhân tự đặt lịch, không cần đăng nhập.
    [HttpPost, AllowAnonymous]
    public async Task<IActionResult> Schedule(ScheduleAppointmentRequest body, CancellationToken ct)
    {
        var result = await Sender.Send(new ScheduleAppointmentCommand(
            body.PatientName ?? "", body.Phone ?? "", body.DoctorId, body.StartsAt, body.Reason ?? ""), ct);

        return result.IsSuccess
            ? Created($"/api/appointments/{result.Value}", new { id = result.Value })
            : ToProblem(result.Error!);
    }

    // Bác sĩ có quyền này nhưng handler chỉ trả lịch của chính họ.
    [HttpGet, HasPermission(Permissions.AppointmentsRead)]
    public async Task<IActionResult> List([FromQuery] DateOnly from, [FromQuery] int days = 7, [FromQuery] int? doctorId = null, CancellationToken ct = default) =>
        ToResult(await Sender.Send(new GetAppointmentsQuery(from, days, doctorId), ct));

    [HttpGet("{id:guid}"), HasPermission(Permissions.AppointmentsManage)]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct) =>
        ToResult(await Sender.Send(new GetAppointmentQuery(id), ct));

    [HttpPost("{id:guid}/reschedule"), HasPermission(Permissions.AppointmentsManage)]
    public async Task<IActionResult> Reschedule(Guid id, RescheduleAppointmentRequest body, CancellationToken ct) =>
        ToResult(await Sender.Send(new RescheduleAppointmentCommand(id, body.StartsAt), ct));

    [HttpPost("{id:guid}/cancel"), HasPermission(Permissions.AppointmentsManage)]
    public async Task<IActionResult> Cancel(Guid id, CancelAppointmentRequest body, CancellationToken ct) =>
        ToResult(await Sender.Send(new CancelAppointmentCommand(id, body.Reason ?? ""), ct));

    [HttpPost("{id:guid}/check-in"), HasPermission(Permissions.AppointmentsManage)]
    public async Task<IActionResult> CheckIn(Guid id, CancellationToken ct) =>
        ToResult(await Sender.Send(new CheckInAppointmentCommand(id), ct));
}
