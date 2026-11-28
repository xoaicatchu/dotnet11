using CleanClinic.Application.Abstractions;
using CleanClinic.Application.Accounts;
using CleanClinic.Domain.Appointments;
using CleanClinic.Domain.Common;
using MediatR;

namespace CleanClinic.Application.Appointments;

// ── Lịch đã đặt, cho nhân viên ───────────────────────────────────────────
public sealed record GetAppointmentsQuery(DateOnly From, int Days, int? DoctorId) : IQuery<IReadOnlyList<AppointmentDto>>;

internal sealed class GetAppointmentsHandler(IClinicReadModel read, ICurrentUser user)
    : IQueryHandler<GetAppointmentsQuery, IReadOnlyList<AppointmentDto>>
{
    public async Task<Result<IReadOnlyList<AppointmentDto>>> Handle(GetAppointmentsQuery request, CancellationToken ct)
    {
        // Quản trị viên lọc theo bác sĩ tuỳ ý. Bác sĩ luôn chỉ thấy lịch của chính mình, gửi doctorId khác cũng vô ích.
        var doctorId = user.IsAdmin ? request.DoctorId : user.DoctorId ?? -1;

        var from = new DateTimeOffset(request.From.ToDateTime(TimeOnly.MinValue), TimeSlot.ClinicOffset).UtcDateTime;
        var to = from.AddDays(Math.Clamp(request.Days, 1, 31));
        return Result.Success(await read.GetActiveAppointmentsAsync(doctorId, from, to, ct));
    }
}

// ── Thông báo tức thời ───────────────────────────────────────────────────
public sealed record NotificationDto(string Kind, int DoctorId, Guid AppointmentId, string PatientName, string DoctorName,
                                     DateTimeOffset StartsAt, string Reason);

public interface INotificationPublisher
{
    void Publish(NotificationDto notification);
}

// doctorId = null: nhận thông báo của mọi bác sĩ (quản trị viên).
public interface INotificationStream
{
    IAsyncEnumerable<NotificationDto> Subscribe(int? doctorId, CancellationToken ct);
}

internal sealed class NotifyOnScheduled(IClinicReadModel read, INotificationPublisher publisher)
    : INotificationHandler<DomainEventNotification<AppointmentScheduled>>
{
    public async Task Handle(DomainEventNotification<AppointmentScheduled> notification, CancellationToken ct)
    {
        var a = await read.GetAppointmentAsync(notification.Event.AppointmentId, ct);
        if (a is not null) publisher.Publish(new("scheduled", a.DoctorId, a.Id, a.PatientName, a.DoctorName, a.StartsAt, a.Reason));
    }
}

internal sealed class NotifyOnCancelled(IClinicReadModel read, INotificationPublisher publisher)
    : INotificationHandler<DomainEventNotification<AppointmentCancelled>>
{
    public async Task Handle(DomainEventNotification<AppointmentCancelled> notification, CancellationToken ct)
    {
        var a = await read.GetAppointmentAsync(notification.Event.AppointmentId, ct);
        if (a is not null) publisher.Publish(new("cancelled", a.DoctorId, a.Id, a.PatientName, a.DoctorName, a.StartsAt, notification.Event.Reason));
    }
}
