using CleanClinic.Application.Abstractions;
using CleanClinic.Domain.Appointments;
using CleanClinic.Domain.Common;
using CleanClinic.Domain.People;

namespace CleanClinic.Application.Appointments;

// Phía đọc không tải aggregate, không qua repository. Infrastructure chiếu thẳng từ DB ra DTO.
public sealed record DoctorDto(int Id, string Name, string Specialty);
public sealed record AppointmentDto(Guid Id, string PatientName, string Phone, int DoctorId, string DoctorName,
                                    DateTimeOffset StartsAt, string Status, string Reason, string? CancelReason);
// Công khai cho bệnh nhân tự đặt lịch: chỉ có giờ và trống/kín, không có tên ai.
public sealed record SlotDto(DateTimeOffset StartsAt, bool Free);
public sealed record ReminderDto(Guid AppointmentId, DateTimeOffset RemindAt, string Message);

public interface IClinicReadModel
{
    Task<IReadOnlyList<DoctorDto>> GetDoctorsAsync(CancellationToken ct);
    Task<AppointmentDto?> GetAppointmentAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<AppointmentDto>> GetActiveAppointmentsAsync(int? doctorId, DateTime fromUtc, DateTime toUtc, CancellationToken ct);
}

public interface IReminderReadModel
{
    IReadOnlyList<ReminderDto> List();
}

public sealed record GetDoctorsQuery : IQuery<IReadOnlyList<DoctorDto>>;

internal sealed class GetDoctorsHandler(IClinicReadModel read) : IQueryHandler<GetDoctorsQuery, IReadOnlyList<DoctorDto>>
{
    public async Task<Result<IReadOnlyList<DoctorDto>>> Handle(GetDoctorsQuery request, CancellationToken ct) =>
        Result.Success(await read.GetDoctorsAsync(ct));
}

public sealed record GetAppointmentQuery(Guid Id) : IQuery<AppointmentDto>;

internal sealed class GetAppointmentHandler(IClinicReadModel read) : IQueryHandler<GetAppointmentQuery, AppointmentDto>
{
    public async Task<Result<AppointmentDto>> Handle(GetAppointmentQuery request, CancellationToken ct)
    {
        var appointment = await read.GetAppointmentAsync(request.Id, ct);
        if (appointment is null) return AppointmentErrors.NotFound(request.Id);
        return appointment;
    }
}

// Lịch một ngày của bác sĩ: đủ 18 khung từ 08:00 tới 17:00, mỗi khung trống hay kín.
public sealed record GetDoctorScheduleQuery(int DoctorId, DateOnly Day) : IQuery<IReadOnlyList<SlotDto>>;

internal sealed class GetDoctorScheduleHandler(IClinicReadModel read, IDoctorRepository doctors)
    : IQueryHandler<GetDoctorScheduleQuery, IReadOnlyList<SlotDto>>
{
    public async Task<Result<IReadOnlyList<SlotDto>>> Handle(GetDoctorScheduleQuery request, CancellationToken ct)
    {
        if (!await doctors.ExistsAsync(request.DoctorId, ct)) return DoctorErrors.NotFound(request.DoctorId);

        var opens = new DateTimeOffset(request.Day.ToDateTime(TimeSlot.Opens), TimeSlot.ClinicOffset);
        var closes = new DateTimeOffset(request.Day.ToDateTime(TimeSlot.Closes), TimeSlot.ClinicOffset);
        var booked = (await read.GetActiveAppointmentsAsync(request.DoctorId, opens.UtcDateTime, closes.UtcDateTime, ct))
            .Select(a => a.StartsAt.UtcDateTime).ToHashSet();

        var slots = new List<SlotDto>();
        for (var start = opens; start < closes; start = start.AddMinutes(TimeSlot.Minutes))
            slots.Add(new SlotDto(start, !booked.Contains(start.UtcDateTime)));

        return Result.Success<IReadOnlyList<SlotDto>>(slots);
    }
}

public sealed record GetRemindersQuery : IQuery<IReadOnlyList<ReminderDto>>;

internal sealed class GetRemindersHandler(IReminderReadModel reminders) : IQueryHandler<GetRemindersQuery, IReadOnlyList<ReminderDto>>
{
    public Task<Result<IReadOnlyList<ReminderDto>>> Handle(GetRemindersQuery request, CancellationToken ct) =>
        Task.FromResult(Result.Success(reminders.List()));
}
