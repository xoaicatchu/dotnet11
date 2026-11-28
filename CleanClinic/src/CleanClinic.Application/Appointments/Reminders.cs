using CleanClinic.Application.Abstractions;
using CleanClinic.Domain.Appointments;
using MediatR;

namespace CleanClinic.Application.Appointments;

// Việc phụ sau khi đặt/dời/huỷ lịch chạy bằng notification của MediatR, handler chính không biết tới nhắc lịch.
public interface IReminderScheduler
{
    void Schedule(Guid appointmentId, DateTime remindAtUtc, string message);
    void Cancel(Guid appointmentId);
}

internal sealed class ReminderOnScheduled(IReminderScheduler reminders)
    : INotificationHandler<DomainEventNotification<AppointmentScheduled>>
{
    public Task Handle(DomainEventNotification<AppointmentScheduled> notification, CancellationToken ct)
    {
        var e = notification.Event;
        reminders.Schedule(e.AppointmentId, e.StartsAtUtc.AddHours(-24), "Nhắc lịch khám ngày mai");
        return Task.CompletedTask;
    }
}

internal sealed class ReminderOnRescheduled(IReminderScheduler reminders)
    : INotificationHandler<DomainEventNotification<AppointmentRescheduled>>
{
    public Task Handle(DomainEventNotification<AppointmentRescheduled> notification, CancellationToken ct)
    {
        var e = notification.Event;
        reminders.Schedule(e.AppointmentId, e.StartsAtUtc.AddHours(-24), "Nhắc lịch khám ngày mai (lịch đã dời)");
        return Task.CompletedTask;
    }
}

internal sealed class ReminderOnCancelled(IReminderScheduler reminders)
    : INotificationHandler<DomainEventNotification<AppointmentCancelled>>
{
    public Task Handle(DomainEventNotification<AppointmentCancelled> notification, CancellationToken ct)
    {
        reminders.Cancel(notification.Event.AppointmentId);
        return Task.CompletedTask;
    }
}
