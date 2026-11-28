using CleanClinic.Application.Appointments;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CleanClinic.Api.Controllers;

// Công khai: danh sách bác sĩ và giờ trống/kín để bệnh nhân chọn.
[Route("api/doctors")]
public sealed class DoctorsController(ISender sender) : ApiController(sender)
{
    [HttpGet, AllowAnonymous]
    public async Task<IActionResult> List(CancellationToken ct) =>
        ToResult(await Sender.Send(new GetDoctorsQuery(), ct));

    [HttpGet("{id:int}/schedule"), AllowAnonymous]
    public async Task<IActionResult> Schedule(int id, [FromQuery] DateOnly day, CancellationToken ct) =>
        ToResult(await Sender.Send(new GetDoctorScheduleQuery(id, day), ct));
}
