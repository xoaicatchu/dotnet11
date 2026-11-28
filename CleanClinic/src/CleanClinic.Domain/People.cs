using CleanClinic.Domain.Common;

namespace CleanClinic.Domain.People;

// Value object: số di động Việt Nam, 10 chữ số, bắt đầu bằng 0.
public sealed record PhoneNumber
{
    private PhoneNumber(string value) => Value = value;
    public string Value { get; }

    public static Result<PhoneNumber> Create(string? input)
    {
        var digits = new string((input ?? "").Where(char.IsDigit).ToArray());
        if (digits.Length != 10 || digits[0] != '0')
            return Error.Validation("Phone.Invalid", "Số điện thoại phải gồm 10 chữ số, bắt đầu bằng 0");
        return new PhoneNumber(digits);
    }
}

public sealed class Patient : AggregateRoot<Guid>
{
    private Patient() { }

    public string FullName { get; private set; } = "";
    public PhoneNumber Phone { get; private set; } = null!;

    public static Patient Register(string fullName, PhoneNumber phone) =>
        new() { Id = Guid.CreateVersion7(), FullName = fullName.Trim(), Phone = phone };
}

public sealed class Doctor : AggregateRoot<int>
{
    private Doctor() { }

    public Doctor(int id, string name, string specialty)
    {
        Id = id;
        Name = name;
        Specialty = specialty;
    }

    public string Name { get; private set; } = "";
    public string Specialty { get; private set; } = "";
}

public static class DoctorErrors
{
    public static Error NotFound(int id) => Error.NotFound("Doctor.NotFound", $"Không có bác sĩ mã {id}");
}

public interface IPatientRepository
{
    Task<Patient?> FindByPhoneAsync(PhoneNumber phone, CancellationToken ct);
    void Add(Patient patient);
}

public interface IDoctorRepository
{
    Task<bool> ExistsAsync(int id, CancellationToken ct);
}
