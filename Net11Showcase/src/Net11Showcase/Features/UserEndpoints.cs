using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Validation;
using Net11Showcase.Data;
using Net11Showcase.Domain;
using Net11Showcase.Resources;

namespace Net11Showcase.Features;

// ★ .NET 11 — Async validation (AsyncValidationAttribute)
// Vấn đề .NET 10: rule cần I/O (email đã tồn tại? mã giảm giá còn hạn?) không đặt được vào
//   DataAnnotations vì IsValid là sync => hoặc sync-over-async (.Result, nguy cơ thread-pool starvation),
//   hoặc nhét vào handler => logic validate rải rác, format lỗi không đồng nhất.
// .NET 11: IsValidAsync chạy trong pipeline validation của Minimal API (AddValidation),
//   có CancellationToken, không block thread, tự trả 400 ValidationProblem TRƯỚC khi vào handler.
// Trade-off: validator có thể chạy SONG SONG (nhiều attribute async trên cùng member, item trong
//   collection) => service inject phải thread-safe; KHÔNG dùng chung 1 DbContext giữa các validator
//   chạy song song => ở đây tạo DbContext riêng qua IDbContextFactory.
public sealed class UniqueEmailAttribute : AsyncValidationAttribute
{
    // Bắt buộc override bản sync (abstract). Throw để không bị "bỏ qua âm thầm" nếu ai gọi đường sync.
    protected override ValidationResult? IsValid(object? value, ValidationContext context)
        => throw new InvalidOperationException("UniqueEmail chỉ hỗ trợ IsValidAsync.");

    protected override async Task<ValidationResult?> IsValidAsync(
        object? value, ValidationContext context, CancellationToken cancellationToken)
    {
        if (value is not string email || email.Length == 0) return ValidationResult.Success;

        var factory = context.GetRequiredService<IDbContextFactory<AppDbContext>>();
        await using var db = await factory.CreateDbContextAsync(cancellationToken);

        var exists = await db.Customers.AnyAsync(c => c.Email == email, cancellationToken);
        if (!exists) return ValidationResult.Success;

        // Message từ IsValidAsync không đi qua localizer của attribute => tự localize bằng shared resource.
        var localizer = context.GetRequiredService<IStringLocalizer<ValidationMessages>>();
        return new ValidationResult(localizer["EmailTaken"], [context.MemberName!]);
    }
}

// ★ .NET 11 — [ValidatableType] hết experimental + localization built-in
// .NET 10: [ValidatableType] phải `#pragma warning disable ASP0029`; message lỗi tiếng Anh cứng,
//   muốn đa ngôn ngữ phải tự viết IValidationResultFormatter / map tay.
// .NET 11: AddLocalization() + AddValidation() => ErrorMessage/Display.Name được coi là KEY
//   tra trong IStringLocalizer (Resources/ValidationMessages.vi.resx). Có thể cắm factory đọc từ DB.
[ValidatableType]
public sealed class RegisterRequest
{
    [Display(Name = "FullName")]
    [Required(ErrorMessage = "Required"), StringLength(100, MinimumLength = 2, ErrorMessage = "Length")]
    public string Name { get; set; } = "";

    [Display(Name = "Email")]
    [Required(ErrorMessage = "Required"), EmailAddress(ErrorMessage = "EmailFormat"), UniqueEmail]
    public string Email { get; set; } = "";

    // Nested object cũng được validate (đệ quy) nhờ source generator của Microsoft.Extensions.Validation.
    public AddressInput? Address { get; set; }
}

public sealed class AddressInput
{
    [Display(Name = "City")]
    [Required(ErrorMessage = "Required")]
    public string City { get; set; } = "";
}

public static class UserEndpoints
{
    public static RouteGroupBuilder MapUsers(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/users").WithTags("Users");

        // Handler "sạch": tới được đây nghĩa là sync + async validation đều đã pass.
        // Gửi header Accept-Language: vi để thấy message tiếng Việt.
        g.MapPost("/", async (RegisterRequest req, AppDbContext db, CancellationToken ct) =>
        {
            var c = new Customer { Name = req.Name, Email = req.Email };
            db.Customers.Add(c);
            await db.SaveChangesAsync(ct);
            return TypedResults.Created($"/api/users/{c.Id}", new { c.Id, c.Name, c.Email });
        });

        // ★ EF Core 11 — FullJoin (FULL OUTER JOIN) trong LINQ
        // Use case web thực tế: màn hình đối soát – khách chưa có đơn + đơn không có khách (import lỗi).
        // .NET 10: LeftJoin + RightJoin + Union (2 query, dễ sai) hoặc FromSql thô.
        // Lưu ý: SQLite hỗ trợ FULL JOIN từ 3.39; SQL Server/PostgreSQL ok.
        g.MapGet("/reconciliation", async (AppDbContext db, CancellationToken ct)
            => await db.Customers
                .FullJoin(db.Orders,
                          c => (int?)c.Id, o => o.CustomerId,
                          (c, o) => new
                          {
                              Customer = c == null ? null : c.Name,
                              OrderId = o == null ? (int?)null : o.Id,
                              Status = c == null ? "Đơn mồ côi" : o == null ? "Khách chưa có đơn" : "Khớp"
                          })
                .ToListAsync(ct));

        return g;
    }
}
