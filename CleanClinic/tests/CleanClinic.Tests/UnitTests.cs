using CleanClinic.Application.Abstractions;
using CleanClinic.Application.Appointments;
using CleanClinic.Domain.Appointments;
using CleanClinic.Domain.Common;
using CleanClinic.Domain.People;
using Microsoft.Extensions.DependencyInjection;

namespace CleanClinic.Tests;

internal sealed class FakeClock(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now.ToUniversalTime();
}

internal static class At
{
    public static readonly TimeSpan Vn = TimeSpan.FromHours(7);
    public static DateTimeOffset Local(int hour, int minute = 0, int day = 10) => new(2027, 3, day, hour, minute, 0, Vn);
}

public class DomainTests
{
    private static Appointment Booked(DateTimeOffset start, DateTimeOffset now) =>
        Appointment.Schedule(Guid.NewGuid(), 1, TimeSlot.Create(start).Value, "Khám tổng quát", now).Value;

    [Theory]
    [InlineData(9, 15, "Appointment.SlotNotAligned")]
    [InlineData(7, 30, "Appointment.OutsideWorkingHours")]
    [InlineData(17, 0, "Appointment.OutsideWorkingHours")]
    public void TimeSlot_rejects_bad_times(int hour, int minute, string code) =>
        Assert.Equal(code, TimeSlot.Create(At.Local(hour, minute)).Error!.Code);

    [Fact]
    public void TimeSlot_accepts_last_slot_of_day() => Assert.True(TimeSlot.Create(At.Local(16, 30)).IsSuccess);

    [Fact]
    public void Cannot_schedule_in_the_past()
    {
        var result = Appointment.Schedule(Guid.NewGuid(), 1, TimeSlot.Create(At.Local(9)).Value, "Khám", At.Local(10));
        Assert.Equal(AppointmentErrors.InPast, result.Error);
    }

    [Fact]
    public void Schedule_raises_event()
    {
        var appointment = Booked(At.Local(9), At.Local(8, day: 9));
        Assert.IsType<AppointmentScheduled>(Assert.Single(appointment.DomainEvents));
    }

    [Fact]
    public void Cancel_needs_two_hours_notice()
    {
        var appointment = Booked(At.Local(9), At.Local(8, day: 9));
        Assert.Equal(AppointmentErrors.TooLateToCancel, appointment.Cancel("Bận", At.Local(8)).Error);
        Assert.True(appointment.Cancel("Bận", At.Local(6, 59)).IsSuccess);
        Assert.Equal(AppointmentStatus.Cancelled, appointment.Status);
    }

    [Fact]
    public void Cancelled_appointment_cannot_check_in()
    {
        var appointment = Booked(At.Local(9), At.Local(8, day: 9));
        appointment.Cancel("Bận", At.Local(6));
        Assert.Equal("Appointment.NotScheduled", appointment.CheckIn(At.Local(8, 45)).Error!.Code);
    }

    [Fact]
    public void CheckIn_opens_30_minutes_before()
    {
        var appointment = Booked(At.Local(9), At.Local(8, day: 9));
        Assert.Equal(AppointmentErrors.CheckInWindow, appointment.CheckIn(At.Local(8, 29)).Error);
        Assert.True(appointment.CheckIn(At.Local(8, 30)).IsSuccess);
    }

    [Theory]
    [InlineData("0901 234 567", true)]
    [InlineData("12345", false)]
    [InlineData("1901234567", false)]
    public void Phone_number_validation(string input, bool ok) => Assert.Equal(ok, PhoneNumber.Create(input).IsSuccess);
}

// Handler chạy với repository giả: không DB, không web server.
public class HandlerTests
{
    private sealed class Fakes : IAppointmentRepository, IPatientRepository, IDoctorRepository, IUnitOfWork, IReminderScheduler
    {
        public List<Appointment> Appointments { get; } = [];
        public List<Patient> Patients { get; } = [];
        public int Saves { get; private set; }

        public Task<Appointment?> GetAsync(Guid id, CancellationToken ct) => Task.FromResult(Appointments.FirstOrDefault(a => a.Id == id));
        public Task<bool> IsSlotTakenAsync(int doctorId, DateTime startUtc, Guid? exceptId, CancellationToken ct) =>
            Task.FromResult(Appointments.Any(a => a.DoctorId == doctorId && a.StartsAtUtc == startUtc && a.Status != AppointmentStatus.Cancelled && a.Id != exceptId));
        public void Add(Appointment appointment) => Appointments.Add(appointment);
        public Task<Patient?> FindByPhoneAsync(PhoneNumber phone, CancellationToken ct) => Task.FromResult(Patients.FirstOrDefault(p => p.Phone == phone));
        public void Add(Patient patient) => Patients.Add(patient);
        public Task<bool> ExistsAsync(int id, CancellationToken ct) => Task.FromResult(id is >= 1 and <= 3);
        public Task SaveChangesAsync(CancellationToken ct) { Saves++; return Task.CompletedTask; }
        public void Schedule(Guid appointmentId, DateTime remindAtUtc, string message) { }
        public void Cancel(Guid appointmentId) { }
    }

    private static (ISender Sender, Fakes Fakes) Build()
    {
        var fakes = new Fakes();
        var services = new ServiceCollection().AddLogging().AddApplication();
        services.AddSingleton<IAppointmentRepository>(fakes).AddSingleton<IPatientRepository>(fakes)
            .AddSingleton<IDoctorRepository>(fakes).AddSingleton<IUnitOfWork>(fakes).AddSingleton<IReminderScheduler>(fakes)
            .AddSingleton<TimeProvider>(new FakeClock(At.Local(8, day: 9)));
        return (services.BuildServiceProvider().CreateScope().ServiceProvider.GetRequiredService<ISender>(), fakes);
    }

    private static ScheduleAppointmentCommand Valid(string phone = "0901234567") =>
        new("Trần Văn An", phone, 1, At.Local(9), "Khám tổng quát");

    [Fact]
    public async Task Schedule_saves_once_and_reuses_patient_by_phone()
    {
        var (sender, fakes) = Build();

        var first = await sender.Send(Valid());
        var second = await sender.Send(Valid() with { StartsAt = At.Local(9, 30) });

        Assert.True(first.IsSuccess && second.IsSuccess);
        Assert.Equal(2, fakes.Appointments.Count);
        Assert.Single(fakes.Patients);
        Assert.Equal(2, fakes.Saves);
    }

    [Fact]
    public async Task Taken_slot_returns_conflict_and_does_not_save()
    {
        var (sender, fakes) = Build();
        await sender.Send(Valid());

        var result = await sender.Send(Valid("0907654321"));

        Assert.Equal(ErrorType.Conflict, result.Error!.Type);
        Assert.Equal(1, fakes.Saves);
    }

    [Fact]
    public async Task Validation_stops_before_handler()
    {
        var (sender, fakes) = Build();

        var result = await sender.Send(Valid() with { PatientName = " ", Reason = "" });

        Assert.Equal(ErrorType.Validation, result.Error!.Type);
        Assert.Equal(new[] { "patientName", "reason" }, result.Error.Fields!.Keys.Order().ToArray());
        Assert.Empty(fakes.Appointments);
        Assert.Equal(0, fakes.Saves);
    }

    [Fact]
    public async Task Unknown_doctor_is_not_found()
    {
        var (sender, _) = Build();
        var result = await sender.Send(Valid() with { DoctorId = 99 });
        Assert.Equal(ErrorType.NotFound, result.Error!.Type);
    }
}
