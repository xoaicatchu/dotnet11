using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Threading.Channels;
using CleanClinic.Application.Accounts;
using CleanClinic.Application.Appointments;
using CleanClinic.Domain.Accounts;
using Microsoft.EntityFrameworkCore;

namespace CleanClinic.Infrastructure;

internal sealed class UserRepository(ClinicDbContext db) : IUserRepository
{
    public Task<UserAccount?> FindByUsernameAsync(string username, CancellationToken ct)
    {
        var name = username.Trim().ToLowerInvariant();
        return db.Users.FirstOrDefaultAsync(u => u.Username == name, ct);
    }
}

// PBKDF2-SHA256, salt riêng từng tài khoản. Lưu dạng "salt.hash" (base64).
internal sealed class Pbkdf2PasswordHasher : IPasswordHasher
{
    private const int Iterations = 100_000;

    public string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        return $"{Convert.ToBase64String(salt)}.{Convert.ToBase64String(Derive(password, salt))}";
    }

    public bool Verify(string password, string hash)
    {
        var parts = hash.Split('.');
        return parts.Length == 2 && CryptographicOperations.FixedTimeEquals(
            Derive(password, Convert.FromBase64String(parts[0])), Convert.FromBase64String(parts[1]));
    }

    private static byte[] Derive(string password, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, 32);
}

// Phát thông báo tới các kết nối SSE đang mở, trong RAM của một process.
// Chạy nhiều instance thì thay bằng Redis pub/sub hoặc SignalR có backplane.
internal sealed class InMemoryNotificationHub : INotificationPublisher, INotificationStream, IDisposable
{
    private sealed record Subscriber(int? DoctorId, ChannelWriter<NotificationDto> Writer);

    private readonly ConcurrentDictionary<Guid, Subscriber> _subscribers = new();
    private readonly Timer _heartbeat;

    // Ping 20 giây một lần để proxy không cắt kết nối im lặng.
    public InMemoryNotificationHub() =>
        _heartbeat = new Timer(_ => Send(null, Ping()), null, TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(20));

    public void Publish(NotificationDto notification) => Send(notification.DoctorId, notification);

    public async IAsyncEnumerable<NotificationDto> Subscribe(int? doctorId, [EnumeratorCancellation] CancellationToken ct)
    {
        var id = Guid.NewGuid();
        var channel = Channel.CreateBounded<NotificationDto>(new BoundedChannelOptions(100) { FullMode = BoundedChannelFullMode.DropOldest });
        _subscribers[id] = new Subscriber(doctorId, channel.Writer);
        try
        {
            yield return Ping();
            await foreach (var notification in channel.Reader.ReadAllAsync(ct))
                yield return notification;
        }
        finally
        {
            _subscribers.TryRemove(id, out _);
        }
    }

    public void Dispose() => _heartbeat.Dispose();

    private void Send(int? doctorId, NotificationDto notification)
    {
        foreach (var subscriber in _subscribers.Values)
            if (doctorId is null || subscriber.DoctorId is null || subscriber.DoctorId == doctorId)
                subscriber.Writer.TryWrite(notification);
    }

    private static NotificationDto Ping() => new("ping", 0, Guid.Empty, "", "", DateTimeOffset.UtcNow, "");
}
