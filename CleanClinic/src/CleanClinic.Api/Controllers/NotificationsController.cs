using CleanClinic.Application.Accounts;
using CleanClinic.Application.Appointments;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace CleanClinic.Api.Controllers;

[Route("api/notifications")]
public sealed class NotificationsController(ISender sender, ICurrentUser current, INotificationStream stream) : ApiController(sender)
{
    // Kết nối SSE mở suốt. Bác sĩ chỉ nhận thông báo của mình, quản trị viên nhận tất cả.
    [HttpGet("stream"), HasPermission(Permissions.NotificationsReceive)]
    public IResult Stream(CancellationToken ct) =>
        TypedResults.ServerSentEvents(stream.Subscribe(current.IsAdmin ? null : current.DoctorId ?? -1, ct), eventType: "notification");
}

[Route("api/reminders")]
public sealed class RemindersController(ISender sender) : ApiController(sender)
{
    [HttpGet, HasPermission(Permissions.RemindersRead)]
    public async Task<IActionResult> List(CancellationToken ct) =>
        ToResult(await Sender.Send(new GetRemindersQuery(), ct));
}
