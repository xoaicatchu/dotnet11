using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Validation;
using Net11Showcase.Data;

namespace Net11Showcase.Features;

// Mọi thứ trong file này có từ .NET 9/10 (so với .NET 8). Trang /net10 gọi thẳng các endpoint này.
public static class Net10Demos
{
    // .NET 10: từ chối JSON có khoá trùng. .NET 8 không có tuỳ chọn này, luôn lấy giá trị cuối.
    private static readonly JsonSerializerOptions NoDuplicates = new(JsonSerializerDefaults.Web) { AllowDuplicateProperties = false };

    public static IServiceCollection AddNet10Demos(this IServiceCollection s)
    {
        // HybridCache (.NET 9): cache 2 tầng + gộp các request cùng hụt 1 key thành 1 lần chạy.
        s.AddHybridCache();
        return s;
    }

    public static IEndpointRouteBuilder MapNet10Demos(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/net10").WithTags(".NET 10 so với .NET 8");

        // 50 request cùng lúc hỏi 1 key chưa có trong cache. Đếm số lần query báo cáo thật sự chạy.
        g.MapGet("/cache-stampede", async (HybridCache hybrid, IMemoryCache memory, IDbContextFactory<LabDbContext> factory) =>
        {
            const int concurrent = 50;
            int memoryRuns = 0, hybridRuns = 0;
            var key = Guid.NewGuid().ToString("N");

            async Task<long> RevenueReport(CancellationToken ct = default)
            {
                await Task.Delay(150, ct);                       // báo cáo nặng: 150 ms mỗi lần chạy
                await using var db = await factory.CreateDbContextAsync(ct);
                return await db.Purchases.SumAsync(p => p.Total, ct);
            }

            var sw = Stopwatch.StartNew();
            await Task.WhenAll(Enumerable.Range(0, concurrent).Select(i =>
                memory.GetOrCreateAsync("m" + key, async entry => { Interlocked.Increment(ref memoryRuns); return await RevenueReport(); })));
            var memoryMs = sw.ElapsedMilliseconds;

            sw.Restart();
            await Task.WhenAll(Enumerable.Range(0, concurrent).Select(i =>
                hybrid.GetOrCreateAsync("h" + key, async ct => { Interlocked.Increment(ref hybridRuns); return await RevenueReport(ct); }).AsTask()));
            var hybridMs = sw.ElapsedMilliseconds;

            return TypedResults.Ok(new
            {
                concurrentRequests = concurrent,
                memoryCache_net8 = new { reportQueriesRun = memoryRuns, ms = memoryMs },
                hybridCache_net10 = new { reportQueriesRun = hybridRuns, ms = hybridMs },
            });
        });

        // Validation có sẵn cho Minimal API (.NET 10): request sai không vào tới handler.
        g.MapPost("/appointments", (AppointmentRequest req) =>
            TypedResults.Ok(new { booked = true, req.PatientName, req.Phone, req.Room }));

        // Server-Sent Events (.NET 10): trả IAsyncEnumerable là xong.
        g.MapGet("/queue/stream", (CancellationToken ct) => TypedResults.ServerSentEvents(QueueCalls(ct), eventType: "call"));

        // Task.WhenEach (.NET 9): hãng nào trả giá trước thì đẩy xuống client trước.
        g.MapGet("/shipping-quotes", (CancellationToken ct) => TypedResults.ServerSentEvents(ShippingQuotes(ct), eventType: "quote"));

        // Guid v7 (.NET 9): không đoán được như số tăng dần, nhưng vẫn xếp theo thời gian tạo.
        g.MapGet("/order-ids", async () =>
        {
            var ids = new List<Guid>();
            for (var i = 0; i < 5; i++) { ids.Add(Guid.CreateVersion7()); await Task.Delay(3); }
            return TypedResults.Ok(new
            {
                uuidV7 = ids.Select(id => new { id, createdAt = TimestampOf(id).ToOffset(TimeSpan.FromHours(7)).ToString("HH:mm:ss.fff") }),
                sortByIdEqualsSortByTime = ids.OrderBy(i => i.ToString(), StringComparer.Ordinal).SequenceEqual(ids),
                uuidV4_forComparison = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()),
            });
        });

        // LeftJoin (.NET 10 / EF Core 10). .NET 8: GroupJoin + SelectMany + DefaultIfEmpty.
        g.MapGet("/members-never-bought", async (LabDbContext db, CancellationToken ct) =>
            await db.Members
                .LeftJoin(db.Purchases, m => m.Id, p => p.MemberId,
                          (m, p) => new { m.Name, m.Phone, m.JoinedOn, PurchaseId = p == null ? (int?)null : p.Id })
                .Where(x => x.PurchaseId == null)
                .Select(x => new { x.Name, x.Phone, x.JoinedOn })
                .ToListAsync(ct));

        // Named query filters (EF Core 10): tắt riêng filter xoá mềm, filter tenant vẫn giữ.
        g.MapGet("/documents/trash", async (string tenant, LabDbContext db, CancellationToken ct) =>
        {
            db.TenantId = tenant;
            var safe = await db.Documents.IgnoreQueryFilters(["SoftDelete"])
                .Where(d => d.IsDeleted).Select(d => new { d.TenantId, d.Title }).ToListAsync(ct);
            // Cách duy nhất trên .NET 8: tắt hết filter => dính cả tenant khác.
            var leak = await db.Documents.IgnoreQueryFilters()
                .Where(d => d.IsDeleted).Select(d => new { d.TenantId, d.Title }).ToListAsync(ct);
            return TypedResults.Ok(new { loggedInAs = tenant, net10_ignoreOnlySoftDelete = safe, net8_ignoreAllFilters = leak });
        });

        // Payload có 2 khoá "amount".
        g.MapPost("/transfer", async (HttpRequest req) =>
        {
            var raw = await new StreamReader(req.Body).ReadToEndAsync();
            var lastWins = JsonSerializer.Deserialize<Transfer>(raw, JsonSerializerOptions.Web);
            try
            {
                var strict = JsonSerializer.Deserialize<Transfer>(raw, NoDuplicates);
                return Results.Ok(new { accepted = strict });
            }
            catch (JsonException ex)
            {
                return Results.BadRequest(new { rejected = true, reason = ex.Message, net8WouldHaveRead = lastWins });
            }
        });

        return app;
    }

    private static DateTimeOffset TimestampOf(Guid v7)
    {
        var b = v7.ToByteArray(bigEndian: true);
        var ms = ((long)b[0] << 40) | ((long)b[1] << 32) | ((long)b[2] << 24) | ((long)b[3] << 16) | ((long)b[4] << 8) | b[5];
        return DateTimeOffset.FromUnixTimeMilliseconds(ms);
    }

    private static async IAsyncEnumerable<QueueCall> QueueCalls([EnumeratorCancellation] CancellationToken ct)
    {
        for (var n = 101; n <= 130; n++)
        {
            yield return new QueueCall(n, $"Phòng {n % 4 + 1}", DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).ToString("HH:mm:ss"));
            await Task.Delay(1000, ct);
        }
    }

    private static async IAsyncEnumerable<ShippingQuote> ShippingQuotes([EnumeratorCancellation] CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        async Task<ShippingQuote> Ask(string carrier, int latencyMs, long fee)
        {
            await Task.Delay(latencyMs, ct);
            return new ShippingQuote(carrier, fee, sw.ElapsedMilliseconds);
        }

        Task<ShippingQuote>[] calls = [Ask("Hãng A", 1800, 29_000), Ask("Hãng B", 300, 34_000), Ask("Hãng C", 900, 31_000)];
        await foreach (var done in Task.WhenEach(calls).WithCancellation(ct))
            yield return await done;
    }
}

public sealed record QueueCall(int Number, string Room, string CalledAt);
public sealed record ShippingQuote(string Carrier, long Fee, long ArrivedAfterMs);
public sealed record Transfer(string To, long Amount);

[ValidatableType]
public sealed class AppointmentRequest
{
    [Required(ErrorMessage = "Phải nhập họ tên bệnh nhân")]
    public string PatientName { get; set; } = "";

    [Required(ErrorMessage = "Phải nhập số điện thoại")]
    [RegularExpression(@"^0\d{9}$", ErrorMessage = "Số điện thoại phải gồm 10 chữ số, bắt đầu bằng 0")]
    public string Phone { get; set; } = "";

    [Range(1, 20, ErrorMessage = "Chỉ có phòng khám số 1 đến 20")]
    public int Room { get; set; }
}
