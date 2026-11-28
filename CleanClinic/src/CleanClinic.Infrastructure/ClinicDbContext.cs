using CleanClinic.Application.Abstractions;
using CleanClinic.Domain.Accounts;
using CleanClinic.Domain.Appointments;
using CleanClinic.Domain.Common;
using CleanClinic.Domain.People;
using MediatR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.DependencyInjection;

namespace CleanClinic.Infrastructure;

internal sealed class ClinicDbContext(DbContextOptions<ClinicDbContext> options, IServiceProvider services)
    : DbContext(options), IUnitOfWork
{
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<Patient> Patients => Set<Patient>();
    public DbSet<Doctor> Doctors => Set<Doctor>();
    public DbSet<UserAccount> Users => Set<UserAccount>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        // SQLite trả DateTime không kèm Kind; domain luôn làm việc với UTC.
        var utc = new ValueConverter<DateTime, DateTime>(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

        model.Entity<Appointment>(e =>
        {
            e.HasKey(a => a.Id);
            e.Property(a => a.Id).ValueGeneratedNever();
            e.Ignore(a => a.DomainEvents);
            e.Property(a => a.StartsAtUtc).HasConversion(utc);
            e.Property(a => a.EndsAtUtc).HasConversion(utc);
            e.Property(a => a.Reason).HasMaxLength(200);
            // Chốt chặn cuối cho hai người đặt cùng khung giờ trong cùng một mili giây. Lịch đã huỷ (3) không tính.
            e.HasIndex(a => new { a.DoctorId, a.StartsAtUtc }).IsUnique().HasFilter("\"Status\" <> 3");
        });

        model.Entity<Patient>(e =>
        {
            e.HasKey(p => p.Id);
            e.Property(p => p.Id).ValueGeneratedNever();
            e.Ignore(p => p.DomainEvents);
            e.Property(p => p.Phone).HasConversion(p => p.Value, v => PhoneNumber.Create(v).Value);
            e.HasIndex(p => p.Phone).IsUnique();
        });

        model.Entity<Doctor>(e =>
        {
            e.HasKey(d => d.Id);
            e.Property(d => d.Id).ValueGeneratedNever();
            e.Ignore(d => d.DomainEvents);
        });

        model.Entity<UserAccount>(e =>
        {
            e.HasKey(u => u.Id);
            e.Ignore(u => u.DomainEvents);
            e.HasIndex(u => u.Username).IsUnique();
        });
    }

    // Lưu trước, phát domain event sau khi đã commit.
    async Task IUnitOfWork.SaveChangesAsync(CancellationToken ct)
    {
        var aggregates = ChangeTracker.Entries<IAggregateRoot>().Select(e => e.Entity).Where(a => a.DomainEvents.Count > 0).ToList();
        var events = aggregates.SelectMany(a => a.DomainEvents).ToList();
        aggregates.ForEach(a => a.ClearDomainEvents());

        try
        {
            await base.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqliteException { SqliteErrorCode: 19 })
        {
            throw new ConflictException("Dữ liệu vừa bị người khác ghi trùng, hãy tải lại và thử lại");
        }

        // Mỗi domain event được bọc thành DomainEventNotification<T> rồi phát qua MediatR.
        var publisher = services.GetRequiredService<IPublisher>();
        foreach (var domainEvent in events)
        {
            var notificationType = typeof(DomainEventNotification<>).MakeGenericType(domainEvent.GetType());
            await publisher.Publish(Activator.CreateInstance(notificationType, domainEvent)!, ct);
        }
    }
}
