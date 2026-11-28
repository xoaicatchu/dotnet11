using CleanClinic.Application.Abstractions;
using CleanClinic.Domain.Appointments;

namespace CleanClinic.Application.Appointments;

// Việc phụ sau khi đặt/dời/huỷ lịch chạy bằng domain event, handler chính không biết tới nhắc lịch.
public interface IReminderScheduler
{
    void Schedule(Guid appointmentId, DateTime remindAtUtc, string message);
    void Cancel(Guid appointmentId);
}

internal sealed class ReminderOnScheduled(IReminderScheduler reminders) : IDomainEventHandler<AppointmentScheduled>
{
    public Task Handle(AppointmentScheduled e, CancellationToken ct)
    {
        reminders.Schedule(e.AppointmentId, e.StartsAtUtc.AddHours(-24), "Nhắc lịch khám ngày mai");
        return Task.CompletedTask;
    }
}

internal sealed class ReminderOnRescheduled(IReminderScheduler reminders) : IDomainEventHandler<AppointmentRescheduled>
{
    public Task Handle(AppointmentRescheduled e, CancellationToken ct)
    {
        reminders.Schedule(e.AppointmentId, e.StartsAtUtc.AddHours(-24), "Nhắc lịch khám ngày mai (lịch đã dời)");
        return Task.CompletedTask;
    }
}

internal sealed class ReminderOnCancelled(IReminderScheduler reminders) : IDomainEventHandler<AppointmentCancelled>
{
    public Task Handle(AppointmentCancelled e, CancellationToken ct)
    {
        reminders.Cancel(e.AppointmentId);
        return Task.CompletedTask;
    }
}
