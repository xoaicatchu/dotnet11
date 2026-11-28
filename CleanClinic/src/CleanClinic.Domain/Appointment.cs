using CleanClinic.Domain.Common;

namespace CleanClinic.Domain.Appointments;

public enum AppointmentStatus { Scheduled = 0, CheckedIn = 1, Completed = 2, Cancelled = 3 }

public sealed record AppointmentScheduled(Guid AppointmentId, Guid PatientId, int DoctorId, DateTime StartsAtUtc) : IDomainEvent;
public sealed record AppointmentRescheduled(Guid AppointmentId, DateTime StartsAtUtc) : IDomainEvent;
public sealed record AppointmentCancelled(Guid AppointmentId, string Reason) : IDomainEvent;

public static class AppointmentErrors
{
    public static readonly Error SlotNotAligned = Error.Validation("Appointment.SlotNotAligned", "Giờ khám phải chẵn 30 phút");
    public static readonly Error OutsideWorkingHours = Error.Validation("Appointment.OutsideWorkingHours", "Phòng khám nhận lịch từ 08:00 đến 17:00");
    public static readonly Error InPast = Error.Rule("Appointment.InPast", "Không đặt được lịch trong quá khứ");
    public static readonly Error SlotTaken = Error.Conflict("Appointment.SlotTaken", "Bác sĩ đã có lịch ở khung giờ này");
    public static readonly Error TooLateToCancel = Error.Rule("Appointment.TooLateToCancel", "Chỉ huỷ được trước giờ khám ít nhất 2 giờ");
    public static readonly Error CheckInWindow = Error.Rule("Appointment.CheckInWindow", "Chỉ check-in từ 30 phút trước giờ khám tới hết khung giờ");
    public static Error NotFound(Guid id) => Error.NotFound("Appointment.NotFound", $"Không có lịch hẹn {id}");
    public static Error NotScheduled(AppointmentStatus status) =>
        Error.Rule("Appointment.NotScheduled", $"Lịch đang ở trạng thái {status}, không thao tác được");
}

// Value object: một khung khám 30 phút trong giờ làm việc của phòng khám (UTC+7).
public sealed record TimeSlot
{
    public const int Minutes = 30;
    public static readonly TimeSpan ClinicOffset = TimeSpan.FromHours(7);
    public static readonly TimeOnly Opens = new(8, 0);
    public static readonly TimeOnly Closes = new(17, 0);

    private TimeSlot(DateTime startUtc) => StartUtc = startUtc;

    public DateTime StartUtc { get; }
    public DateTime EndUtc => StartUtc.AddMinutes(Minutes);

    public static Result<TimeSlot> Create(DateTimeOffset start)
    {
        var local = start.ToOffset(ClinicOffset);
        if (local.Minute % Minutes != 0 || local.Second != 0 || local.Millisecond != 0)
            return AppointmentErrors.SlotNotAligned;

        var time = TimeOnly.FromDateTime(local.DateTime);
        if (time < Opens || time >= Closes)
            return AppointmentErrors.OutsideWorkingHours;

        return new TimeSlot(start.UtcDateTime);
    }
}

// Aggregate root. Mọi thay đổi trạng thái đi qua method ở đây, luật nghiệp vụ không nằm ở handler hay controller.
public sealed class Appointment : AggregateRoot<Guid>
{
    private static readonly TimeSpan CancelNotice = TimeSpan.FromHours(2);
    private static readonly TimeSpan CheckInOpensBefore = TimeSpan.FromMinutes(30);

    private Appointment() { }

    public Guid PatientId { get; private set; }
    public int DoctorId { get; private set; }
    public DateTime StartsAtUtc { get; private set; }
    public DateTime EndsAtUtc { get; private set; }
    public string Reason { get; private set; } = "";
    public AppointmentStatus Status { get; private set; }
    public string? CancelReason { get; private set; }

    public static Result<Appointment> Schedule(Guid patientId, int doctorId, TimeSlot slot, string reason, DateTimeOffset now)
    {
        if (slot.StartUtc <= now.UtcDateTime) return AppointmentErrors.InPast;

        var appointment = new Appointment
        {
            Id = Guid.CreateVersion7(),
            PatientId = patientId,
            DoctorId = doctorId,
            StartsAtUtc = slot.StartUtc,
            EndsAtUtc = slot.EndUtc,
            Reason = reason.Trim(),
            Status = AppointmentStatus.Scheduled,
        };
        appointment.Raise(new AppointmentScheduled(appointment.Id, patientId, doctorId, slot.StartUtc));
        return appointment;
    }

    public Result Reschedule(TimeSlot slot, DateTimeOffset now)
    {
        if (Status != AppointmentStatus.Scheduled) return AppointmentErrors.NotScheduled(Status);
        if (slot.StartUtc <= now.UtcDateTime) return AppointmentErrors.InPast;

        StartsAtUtc = slot.StartUtc;
        EndsAtUtc = slot.EndUtc;
        Raise(new AppointmentRescheduled(Id, StartsAtUtc));
        return Result.Success();
    }

    public Result Cancel(string reason, DateTimeOffset now)
    {
        if (Status != AppointmentStatus.Scheduled) return AppointmentErrors.NotScheduled(Status);
        if (StartsAtUtc - now.UtcDateTime < CancelNotice) return AppointmentErrors.TooLateToCancel;

        Status = AppointmentStatus.Cancelled;
        CancelReason = reason.Trim();
        Raise(new AppointmentCancelled(Id, CancelReason));
        return Result.Success();
    }

    public Result CheckIn(DateTimeOffset now)
    {
        if (Status != AppointmentStatus.Scheduled) return AppointmentErrors.NotScheduled(Status);
        var at = now.UtcDateTime;
        if (at < StartsAtUtc - CheckInOpensBefore || at >= EndsAtUtc) return AppointmentErrors.CheckInWindow;

        Status = AppointmentStatus.CheckedIn;
        return Result.Success();
    }
}

public interface IAppointmentRepository
{
    Task<Appointment?> GetAsync(Guid id, CancellationToken ct);
    Task<bool> IsSlotTakenAsync(int doctorId, DateTime startUtc, Guid? exceptId, CancellationToken ct);
    void Add(Appointment appointment);
}
