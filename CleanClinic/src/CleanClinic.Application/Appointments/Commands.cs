using CleanClinic.Application.Abstractions;
using CleanClinic.Domain.Appointments;
using CleanClinic.Domain.Common;
using CleanClinic.Domain.People;

namespace CleanClinic.Application.Appointments;

// ── Đặt lịch ─────────────────────────────────────────────────────────────
public sealed record ScheduleAppointmentCommand(string PatientName, string Phone, int DoctorId, DateTimeOffset StartsAt, string Reason)
    : ICommand<Guid>;

internal sealed class ScheduleAppointmentValidator : IValidator<ScheduleAppointmentCommand>
{
    public IEnumerable<(string Field, string Message)> Validate(ScheduleAppointmentCommand request)
    {
        if (string.IsNullOrWhiteSpace(request.PatientName)) yield return ("patientName", "Phải nhập họ tên bệnh nhân");
        if (string.IsNullOrWhiteSpace(request.Reason)) yield return ("reason", "Phải nhập lý do khám");
        else if (request.Reason.Length > 200) yield return ("reason", "Lý do khám tối đa 200 ký tự");
    }
}

internal sealed class ScheduleAppointmentHandler(
    IAppointmentRepository appointments, IPatientRepository patients, IDoctorRepository doctors, TimeProvider clock)
    : ICommandHandler<ScheduleAppointmentCommand, Guid>
{
    public async Task<Result<Guid>> Handle(ScheduleAppointmentCommand request, CancellationToken ct)
    {
        var phone = PhoneNumber.Create(request.Phone);
        if (phone.IsFailure) return phone.Error!;

        var slot = TimeSlot.Create(request.StartsAt);
        if (slot.IsFailure) return slot.Error!;

        if (!await doctors.ExistsAsync(request.DoctorId, ct)) return DoctorErrors.NotFound(request.DoctorId);
        if (await appointments.IsSlotTakenAsync(request.DoctorId, slot.Value.StartUtc, null, ct)) return AppointmentErrors.SlotTaken;

        // Lễ tân đặt theo số điện thoại: khách cũ thì dùng lại hồ sơ, khách mới thì tạo.
        var patient = await patients.FindByPhoneAsync(phone.Value, ct);
        if (patient is null)
        {
            patient = Patient.Register(request.PatientName, phone.Value);
            patients.Add(patient);
        }

        var appointment = Appointment.Schedule(patient.Id, request.DoctorId, slot.Value, request.Reason, clock.GetUtcNow());
        if (appointment.IsFailure) return appointment.Error!;

        appointments.Add(appointment.Value);
        return appointment.Value.Id;
    }
}

// ── Dời lịch ─────────────────────────────────────────────────────────────
public sealed record RescheduleAppointmentCommand(Guid Id, DateTimeOffset StartsAt) : ICommand;

internal sealed class RescheduleAppointmentHandler(IAppointmentRepository appointments, TimeProvider clock)
    : ICommandHandler<RescheduleAppointmentCommand>
{
    public async Task<Result> Handle(RescheduleAppointmentCommand request, CancellationToken ct)
    {
        var slot = TimeSlot.Create(request.StartsAt);
        if (slot.IsFailure) return slot.Error!;

        var appointment = await appointments.GetAsync(request.Id, ct);
        if (appointment is null) return AppointmentErrors.NotFound(request.Id);

        if (await appointments.IsSlotTakenAsync(appointment.DoctorId, slot.Value.StartUtc, appointment.Id, ct))
            return AppointmentErrors.SlotTaken;

        return appointment.Reschedule(slot.Value, clock.GetUtcNow());
    }
}

// ── Huỷ lịch ─────────────────────────────────────────────────────────────
public sealed record CancelAppointmentCommand(Guid Id, string Reason) : ICommand;

internal sealed class CancelAppointmentValidator : IValidator<CancelAppointmentCommand>
{
    public IEnumerable<(string Field, string Message)> Validate(CancelAppointmentCommand request)
    {
        if (string.IsNullOrWhiteSpace(request.Reason)) yield return ("reason", "Phải ghi lý do huỷ");
    }
}

internal sealed class CancelAppointmentHandler(IAppointmentRepository appointments, TimeProvider clock)
    : ICommandHandler<CancelAppointmentCommand>
{
    public async Task<Result> Handle(CancelAppointmentCommand request, CancellationToken ct)
    {
        var appointment = await appointments.GetAsync(request.Id, ct);
        if (appointment is null) return AppointmentErrors.NotFound(request.Id);
        return appointment.Cancel(request.Reason, clock.GetUtcNow());
    }
}

// ── Check-in ─────────────────────────────────────────────────────────────
public sealed record CheckInAppointmentCommand(Guid Id) : ICommand;

internal sealed class CheckInAppointmentHandler(IAppointmentRepository appointments, TimeProvider clock)
    : ICommandHandler<CheckInAppointmentCommand>
{
    public async Task<Result> Handle(CheckInAppointmentCommand request, CancellationToken ct)
    {
        var appointment = await appointments.GetAsync(request.Id, ct);
        if (appointment is null) return AppointmentErrors.NotFound(request.Id);
        return appointment.CheckIn(clock.GetUtcNow());
    }
}
