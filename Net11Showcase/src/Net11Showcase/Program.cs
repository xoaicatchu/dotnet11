using System.IO.Compression;
using System.Security.Claims;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.EntityFrameworkCore;
using Net11Showcase.Components;
using Net11Showcase.Data;
using Net11Showcase.Features;
using Net11Showcase.Hubs;
using Net11Showcase.Infrastructure;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

// ⚠ .NET 11 mặc định đã gắn sẵn CSRF middleware (Fetch Metadata) khi dùng CreateBuilder.
var builder = WebApplication.CreateBuilder(args);
var services = builder.Services;

// ───────────────────────── Data ─────────────────────────
var conn = builder.Configuration.GetConnectionString("Default") ?? "Data Source=net11showcase.db";
// Factory cho async validator chạy song song; AddDbContextFactory cũng đăng ký AppDbContext scoped cho handler.
services.AddDbContextFactory<AppDbContext>(o => o.UseSqlite(conn));
services.AddScoped<ProductService>();

// Dữ liệu + dịch vụ cho trang /net10 và /net8 (file DB riêng theo process, tạo lại mỗi lần khởi động).
var labDb = Path.Combine(Path.GetTempPath(), $"net-lab-{Environment.ProcessId}.db");
services.AddDbContextFactory<LabDbContext>(o => o.UseSqlite($"Data Source={labDb}"));
services.AddNet8Demos();
services.AddNet10Demos();

// ───────────────────────── Validation + Localization ─────────────────────────
// ★ .NET 11: AddValidation() tự bật localization khi có IStringLocalizerFactory (AddLocalization).
//   Validation chạy cả attribute async (UniqueEmail) trước khi vào handler.
// Không đặt ResourcesPath: marker ValidationMessages nằm ở namespace Net11Showcase.Resources nên
// base name = "Net11Showcase.Resources.ValidationMessages" khớp đúng resx nhúng (Resources/ValidationMessages.vi.resx).
// (Đặt ResourcesPath="Resources" sẽ thành "...Resources.Resources.ValidationMessages" => không tìm thấy, trả nguyên key.)
services.AddLocalization();
// ValidationOptions.LocalizerProvider (Func<Type, IStringLocalizerFactory, IStringLocalizer>):
// mặc định tra resource theo type của model; ở đây gom mọi message về 1 file dùng chung.
services.AddValidation(o => o.LocalizerProvider = (_, factory) => factory.Create(typeof(Net11Showcase.Resources.ValidationMessages)));
services.AddRequestLocalization(o =>
{
    // ★ C# 15 collection expression: mảng culture gọn
    string[] cultures = ["vi", "en"];
    o.SetDefaultCulture("vi").AddSupportedCultures(cultures).AddSupportedUICultures(cultures);
});

// ───────────────────────── JSON ─────────────────────────
// Union ProductRef(int, string): mặc định Web cho phép đọc số từ chuỗi ("42" -> int) nên chuỗi JSON
// khớp cả 2 case => STJ từ chối vì mơ hồ. Strict: số phải là JSON number, chuỗi chỉ vào case string.
// Trade-off: client nào đang gửi số dạng chuỗi ("quantity":"2") sẽ nhận 400 – đúng chuẩn hơn nhưng là breaking.
services.ConfigureHttpJsonOptions(o => o.SerializerOptions.NumberHandling = JsonNumberHandling.Strict);

// ───────────────────────── OpenAPI 3.2 ─────────────────────────
// ★ .NET 11: mặc định OpenApi3_2 (SSE itemSchema, QUERY, deprecated từ [Obsolete], union => anyOf,
//   FileResult => string/binary, nhiều Produces cùng status được giữ).
// Trade-off: gateway/client generator cũ chưa đọc 3.2 => pin lại 3.1:
//   services.AddOpenApi(o => o.OpenApiVersion = Microsoft.OpenApi.OpenApiSpecVersion.OpenApi3_1);
// Breaking: transformer tuỳ biến viết cho Microsoft.OpenApi 2.x phải sửa sang 3.x.
services.AddOpenApi();

// ───────────────────────── OpenTelemetry ─────────────────────────
// ★ .NET 11: hosting tự gắn semantic-convention attributes (http.request.method, http.route,
//   http.response.status_code, url.path, server.address...) vào Activity của request.
// .NET 10: bắt buộc package OpenTelemetry.Instrumentation.AspNetCore + AddAspNetCoreInstrumentation().
// Lưu ý: nếu còn giữ package instrumentation cũ => kiểm tra tag trùng; http.route của conventional
//   route giờ là giá trị đã resolve; metric http.server.request.duration có thêm error.type cho 5xx.
services.AddOpenTelemetry()
    .ConfigureResource(r => r.AddService("net11-showcase"))
    .WithTracing(t => t
        .AddSource("Microsoft.AspNetCore")        // thay cho AddAspNetCoreInstrumentation()
        .AddConsoleExporter()
        .AddOtlpExporter());                      // OTEL_EXPORTER_OTLP_ENDPOINT, vd Aspire Dashboard

// ───────────────────────── Compression: Zstandard ─────────────────────────
// ★ .NET 11: Zstandard provider có sẵn trong response compression + request decompression.
// Hữu ích: tỉ lệ nén ~ Brotli nhưng nhanh hơn nhiều ở level thấp => giảm CPU cho JSON API lớn;
//          client nội bộ (service-to-service, mobile app tự viết) gửi body nén zstd được.
// .NET 10: chỉ Brotli/Gzip; muốn zstd phải tự viết ICompressionProvider + package native.
// Breaking: middleware giờ LUÔN thêm `Vary: Accept-Encoding` => kiểm tra cache hit ratio CDN.
services.AddResponseCompression(o =>
{
    o.EnableForHttps = true;
    // MIME mặc định không có application/jsonl => thêm vào để export JSON Lines cũng được nén.
    o.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(["application/jsonl"]);
});
services.AddRequestDecompression();
services.Configure<ZstandardCompressionProviderOptions>(o =>
    o.CompressionOptions = new ZstandardCompressionOptions { Quality = 6 });

// ───────────────────────── Rate limiting ─────────────────────────
// ★ .NET 11: FixedWindow trả Retry-After CHÍNH XÁC tới ranh giới window kế tiếp (client back-off đúng).
// ⚠ BREAKING: middleware ConcurrencyLimiter (Microsoft.AspNetCore.ConcurrencyLimiter) đã bị XOÁ
//   => chuyển sang AddConcurrencyLimiter trong AddRateLimiter như dưới.
services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.OnRejected = (ctx, _) =>
    {
        if (ctx.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retry))
            ctx.HttpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(retry.TotalSeconds)).ToString();
        return ValueTask.CompletedTask;
    };
    o.AddFixedWindowLimiter("api", w => { w.PermitLimit = 600; w.Window = TimeSpan.FromMinutes(1); });
    o.AddConcurrencyLimiter("export", c => { c.PermitLimit = 2; c.QueueLimit = 0; });
});

// ───────────────────────── Auth + SignalR ─────────────────────────
// Token dev: dotnet user-jwts create --name an --valid-for 5m
services.AddAuthentication().AddJwtBearer(o =>
{
    // SignalR WebSocket gửi token qua query ?access_token=
    o.Events = new() { OnMessageReceived = ctx =>
    {
        var token = ctx.Request.Query["access_token"];
        if (!string.IsNullOrEmpty(token) && ctx.HttpContext.Request.Path.StartsWithSegments("/hubs"))
            ctx.Token = token;
        return Task.CompletedTask;
    }};
});
services.AddAuthorization();
services.AddSignalR();

// CORS cho SPA khác origin. Với CSRF .NET 11: origin được CORS cho phép + AllowCredentials
// thì request cross-origin có cookie vẫn qua; origin lạ => 400.
services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins(builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? ["http://localhost:5173"])
    .AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

// ───────────────────────── Blazor static SSR ─────────────────────────
services.AddRazorComponents();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    await SeedData.EnsureSeededAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    await LabSeed.ResetAsync(scope.ServiceProvider.GetRequiredService<LabDbContext>());
}

app.UseExceptionHandler();               // .NET 8: IExceptionHandler + ProblemDetails (xem Net8Endpoints.cs)
app.UseRequestLocalization();
app.UseRequestDecompression();
app.UseResponseCompression();
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.UseRequestTimeouts();                // .NET 8
app.UseOutputCache();                    // .NET 7
// ✂ .NET 10 cần: app.UseAntiforgery();  — .NET 11 KHÔNG cần (CSRF tự động).

app.MapOpenApi();                         // /openapi/v1.json (3.2)
app.MapStaticAssets();

var api = app.MapGroup("")
    .AddEndpointFilter<StandardBadRequestFilter>()   // ★ .NET 11: filter chạy cả khi binding lỗi
    .RequireRateLimiting("api");

api.MapProducts();
api.MapUsers();
api.MapOrders();
app.MapSecurityDemos();
app.MapNet8Demos();
app.MapNet10Demos();

// Export dùng concurrency limiter riêng
app.MapGet("/api/admin/export-guard", () => Results.Ok("ok")).RequireRateLimiting("export");

// ★ .NET 11 — SignalR authentication refresh
app.MapHub<OrderHub>("/hubs/orders", o =>
{
    o.CloseOnAuthenticationExpiration = true;   // token hết hạn mà không refresh => đóng (an toàn)
    o.EnableAuthenticationRefresh = true;       // nhưng cho phép client refresh token trên cùng kết nối
    // Chặn "đổi người" giữa chừng: identity mới phải cùng user với identity cũ.
    o.OnAuthenticationRefresh = ctx => Task.FromResult(
        ctx.PreviousUser.FindFirstValue(ClaimTypes.NameIdentifier) ==
        ctx.NewUser.FindFirstValue(ClaimTypes.NameIdentifier));
});

app.MapRazorComponents<App>();            // static SSR: /catalog, /contact

app.Run();

public partial class Program;              // cho WebApplicationFactory trong integration test
