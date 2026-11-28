using System.Collections.Concurrent;
using System.Linq.Expressions;
using CleanClinic.Application.Appointments;
using CleanClinic.Domain.Appointments;
using CleanClinic.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace CleanClinic.Infrastructure;

// ── Phía ghi: repository trả aggregate đầy đủ, có tracking ────────────────
internal sealed class AppointmentRepository(ClinicDbContext db) : IAppointmentRepository
{
    public Task<Appointment?> GetAsync(Guid id, CancellationToken ct) =>
        db.Appointments.FirstOrDefaultAsync(a => a.Id == id, ct);

    public Task<bool> IsSlotTakenAsync(int doctorId, DateTime startUtc, Guid? exceptId, CancellationToken ct) =>
        db.Appointments.AnyAsync(a => a.DoctorId == doctorId && a.StartsAtUtc == startUtc
                                      && a.Status != AppointmentStatus.Cancelled
                                      && (exceptId == null || a.Id != exceptId), ct);

    public void Add(Appointment appointment) => db.Appointments.Add(appointment);
}

internal sealed class PatientRepository(ClinicDbContext db) : IPatientRepository
{
    public Task<Patient?> FindByPhoneAsync(PhoneNumber phone, CancellationToken ct) =>
        db.Patients.FirstOrDefaultAsync(p => p.Phone == phone, ct);

    public void Add(Patient patient) => db.Patients.Add(patient);
}

internal sealed class DoctorRepository(ClinicDbContext db) : IDoctorRepository
{
    public Task<bool> ExistsAsync(int id, CancellationToken ct) => db.Doctors.AnyAsync(d => d.Id == id, ct);
}

// ── Phía đọc: join thẳng ra DTO, không tracking, không dựng aggregate ─────
internal sealed class ClinicReadModel(ClinicDbContext db) : IClinicReadModel
{
    private sealed record Row(Guid Id, string PatientName, PhoneNumber Phone, int DoctorId, string DoctorName,
                              DateTime StartsAtUtc, AppointmentStatus Status, string Reason, string? CancelReason);

    public async Task<IReadOnlyList<DoctorDto>> GetDoctorsAsync(CancellationToken ct) =>
        await db.Doctors.AsNoTracking().OrderBy(d => d.Id).Select(d => new DoctorDto(d.Id, d.Name, d.Specialty)).ToListAsync(ct);

    public async Task<AppointmentDto?> GetAppointmentAsync(Guid id, CancellationToken ct) =>
        (await QueryAsync(a => a.Id == id, ct)).FirstOrDefault();

    public Task<IReadOnlyList<AppointmentDto>> GetActiveAppointmentsAsync(int? doctorId, DateTime fromUtc, DateTime toUtc, CancellationToken ct) =>
        QueryAsync(a => (doctorId == null || a.DoctorId == doctorId) && a.StartsAtUtc >= fromUtc && a.StartsAtUtc < toUtc
                        && a.Status != AppointmentStatus.Cancelled, ct);

    private async Task<IReadOnlyList<AppointmentDto>> QueryAsync(Expression<Func<Appointment, bool>> filter, CancellationToken ct)
    {
        var rows = await (
            from a in db.Appointments.AsNoTracking().Where(filter)
            join p in db.Patients.AsNoTracking() on a.PatientId equals p.Id
            join d in db.Doctors.AsNoTracking() on a.DoctorId equals d.Id
            orderby a.StartsAtUtc
            select new Row(a.Id, p.FullName, p.Phone, d.Id, d.Name, a.StartsAtUtc, a.Status, a.Reason, a.CancelReason)
        ).ToListAsync(ct);

        return rows.Select(r => new AppointmentDto(r.Id, r.PatientName, r.Phone.Value, r.DoctorId, r.DoctorName,
            new DateTimeOffset(DateTime.SpecifyKind(r.StartsAtUtc, DateTimeKind.Utc)).ToOffset(TimeSlot.ClinicOffset),
            r.Status.ToString(), r.Reason, r.CancelReason)).ToList();
    }
}

// Hàng đợi nhắc lịch giữ trong RAM cho gọn. Thật thì thay bằng bảng outbox + job gửi SMS/Zalo.
internal sealed class InMemoryReminders : IReminderScheduler, IReminderReadModel
{
    private readonly ConcurrentDictionary<Guid, ReminderDto> _items = new();

    public void Schedule(Guid appointmentId, DateTime remindAtUtc, string message) =>
        _items[appointmentId] = new ReminderDto(appointmentId,
            new DateTimeOffset(DateTime.SpecifyKind(remindAtUtc, DateTimeKind.Utc)).ToOffset(TimeSlot.ClinicOffset), message);

    public void Cancel(Guid appointmentId) => _items.TryRemove(appointmentId, out _);

    public IReadOnlyList<ReminderDto> List() => _items.Values.OrderBy(r => r.RemindAt).ToList();
}
