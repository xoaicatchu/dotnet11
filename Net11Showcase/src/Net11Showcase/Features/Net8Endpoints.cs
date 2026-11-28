using System.Diagnostics;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.EntityFrameworkCore;
using Net11Showcase.Data;

namespace Net11Showcase.Features;

// Mọi thứ trong file này có từ .NET 7/8 (so với .NET 6). Trang /net8 gọi thẳng các endpoint này.
public static class Net8Demos
{
    public static IServiceCollection AddNet8Demos(this IServiceCollection s)
    {
        // Rate limiting (.NET 7). .NET 6: package AspNetCoreRateLimit hoặc chặn ở nginx.
        // Giới hạn theo IP: 3 lần / 30 giây cho endpoint gửi OTP.
        s.AddRateLimiter(o => o.AddPolicy("otp", ctx =>
        {
            var ip = ctx.Request.Headers["X-Forwarded-For"].FirstOrDefault()?.Split(',')[0].Trim()
                     ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            return RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 3, Window = TimeSpan.FromSeconds(30), QueueLimit = 0,
            });
        }));

        // Output cache (.NET 7): cache phía server, xoá theo tag.
        // .NET 6: ResponseCaching chỉ làm theo header Cache-Control của client, không xoá chủ động được.
        s.AddOutputCache();

        // Request timeout (.NET 8). .NET 6: tự tạo CancellationTokenSource.CancelAfter ở từng handler.
        s.AddRequestTimeouts(o => o.AddPolicy("partner", new RequestTimeoutPolicy
        {
            Timeout = TimeSpan.FromSeconds(2),
            TimeoutStatusCode = StatusCodes.Status504GatewayTimeout,
            WriteTimeoutResponse = ctx => ctx.Response.WriteAsJsonAsync(new
            {
                error = "Đối tác hoá đơn điện tử không trả lời trong 2 giây",
                action = "Đơn vẫn được lưu, hoá đơn sẽ phát hành lại sau",
            }),
        }));

        // IExceptionHandler (.NET 8) + ProblemDetails (.NET 7): một chỗ quyết định lỗi trả ra thế nào.
        s.AddProblemDetails();
        s.AddExceptionHandler<BusinessExceptionHandler>();

        // Keyed services (.NET 8). .NET 6: tự viết factory + switch, thêm cổng mới là sửa factory.
        s.AddKeyedSingleton<IPaymentGateway, CardGateway>("the");
        s.AddKeyedSingleton<IPaymentGateway, WalletGateway>("vi");

        // TimeProvider (.NET 8). .NET 6: DateTime.Now rải khắp code, muốn test phải tự bọc IClock.
        s.AddSingleton(TimeProvider.System);
        s.AddSingleton<VoucherService>();
        return s;
    }

    public static IEndpointRouteBuilder MapNet8Demos(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/net8").WithTags(".NET 8 so với .NET 6");

        g.MapPost("/otp", (OtpRequest req) => TypedResults.Ok(new { sent = true, to = req.Phone }))
            .RequireRateLimiting("otp");

        // Bảng giá: 20 giây đầu chỉ query 1 lần, các request sau lấy từ cache (header Age tăng dần).
        g.MapGet("/price-board", async (LabDbContext db, CancellationToken ct) => new
        {
            generatedAt = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).ToString("HH:mm:ss.fff"),
            items = await db.PriceItems.CountAsync(ct),
            averagePrice = (long)await db.PriceItems.AverageAsync(p => p.Price, ct),
        }).CacheOutput(p => p.Expire(TimeSpan.FromSeconds(20)).Tag("prices"));

        // Đổi giá 5.000 mã bằng hai cách, đo thật trên cùng dữ liệu.
        g.MapPost("/bulk-price", async (LabDbContext db, IOutputCacheStore cache, CancellationToken ct) =>
        {
            // Cách .NET 6: kéo hết về RAM, sửa từng entity, SaveChanges sinh 1 UPDATE cho mỗi dòng.
            var sw = Stopwatch.StartNew();
            var items = await db.PriceItems.ToListAsync(ct);
            foreach (var i in items) i.Price += 1000;
            await db.SaveChangesAsync(ct);
            var oldMs = sw.ElapsedMilliseconds;
            db.ChangeTracker.Clear();

            // EF Core 7+: một câu UPDATE chạy trong DB, không tải entity nào.
            sw.Restart();
            var rows = await db.PriceItems.ExecuteUpdateAsync(u => u.SetProperty(p => p.Price, p => p.Price - 500), ct);
            var newMs = sw.ElapsedMilliseconds;

            // Giá đã đổi => xoá cache bảng giá theo tag, request kế tiếp thấy giá mới ngay.
            await cache.EvictByTagAsync("prices", ct);

            return TypedResults.Ok(new
            {
                rows,
                loadThenSaveChanges = new { ms = oldMs, sqlStatements = items.Count + 1, entitiesInMemory = items.Count },
                executeUpdate = new { ms = newMs, sqlStatements = 1, entitiesInMemory = 0 },
                cache = "Đã xoá cache tag 'prices'",
            });
        });

        g.MapPost("/pay", (PayRequest req) => req.Amount > 50_000_000
            ? throw new BusinessException("LIMIT_EXCEEDED", "Vượt hạn mức 50.000.000đ mỗi giao dịch", StatusCodes.Status402PaymentRequired)
            : TypedResults.Ok(new { paid = req.Amount }));

        // Lỗi không lường trước: message chứa thông tin nội bộ. Client chỉ nhận ProblemDetails 500 + traceId.
        g.MapGet("/crash", IResult () =>
            throw new InvalidOperationException("Login failed for user 'sa' on Server=10.0.0.5;Database=Billing"));

        g.MapGet("/partner-invoice", async (CancellationToken ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30), ct);   // đối tác treo 30 giây
            return TypedResults.Ok(new { invoice = "issued" });
        }).WithRequestTimeout("partner");

        g.MapGet("/voucher", (VoucherService live) => TypedResults.Ok(new
        {
            voucher = "TET2027, hết hạn 23:59:59 ngày 31/12/2026 (giờ Việt Nam)",
            serverClock = live.Check(),
            testAt_23_59_59 = new VoucherService(new FixedClock(VoucherService.Expires)).Check(),
            testAt_00_00_00 = new VoucherService(new FixedClock(VoucherService.Expires.AddSeconds(1))).Check(),
        }));

        g.MapGet("/checkout/{method}", (string method, long amount, IServiceProvider sp) =>
            sp.GetKeyedService<IPaymentGateway>(method) is { } gw
                ? Results.Ok(new { gateway = gw.Name, amount, fee = gw.Fee(amount), customerPays = amount + gw.Fee(amount) })
                : Results.BadRequest(new { error = $"Chưa hỗ trợ phương thức '{method}'" }));

        return app;
    }
}

public sealed record OtpRequest(string Phone);
public sealed record PayRequest(long Amount);

public sealed class BusinessException(string code, string message, int status) : Exception(message)
{
    public string Code => code;
    public int Status => status;
}

// Lỗi nghiệp vụ => status + mã lỗi do mình định nghĩa. Lỗi khác => trả false, framework trả 500 chung.
public sealed class BusinessExceptionHandler(IProblemDetailsService problems) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext ctx, Exception ex, CancellationToken ct)
    {
        if (ex is not BusinessException b) return false;
        ctx.Response.StatusCode = b.Status;
        return await problems.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = ctx,
            ProblemDetails = new ProblemDetails
            {
                Status = b.Status, Title = b.Message,
                Extensions = { ["errorCode"] = b.Code },
            },
        });
    }
}

public interface IPaymentGateway { string Name { get; } long Fee(long amount); }
public sealed class CardGateway : IPaymentGateway { public string Name => "Thẻ nội địa"; public long Fee(long amount) => amount * 11 / 1000 + 2000; }
public sealed class WalletGateway : IPaymentGateway { public string Name => "Ví điện tử"; public long Fee(long amount) => amount * 8 / 1000; }

public sealed record VoucherCheck(string Now, bool Valid, string Message);

public sealed class VoucherService(TimeProvider clock)
{
    public static readonly DateTimeOffset Expires = new(2026, 12, 31, 23, 59, 59, TimeSpan.FromHours(7));

    public VoucherCheck Check()
    {
        var now = clock.GetUtcNow().ToOffset(TimeSpan.FromHours(7));
        return new(now.ToString("dd/MM/yyyy HH:mm:ss"), now <= Expires, now <= Expires ? "Áp dụng được" : "Voucher đã hết hạn");
    }
}

public sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now.ToUniversalTime();
}
