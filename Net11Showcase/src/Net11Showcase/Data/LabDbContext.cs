using Microsoft.EntityFrameworkCore;

namespace Net11Showcase.Data;

// Dữ liệu cho hai trang /net10 và /net8. Tách khỏi AppDbContext để các demo đổi giá hàng loạt,
// xoá mềm... không đụng vào dữ liệu trang Sản phẩm.
public sealed class LabDbContext(DbContextOptions<LabDbContext> options) : DbContext(options)
{
    // Tenant của request hiện tại. EF đọc giá trị này mỗi lần chạy query (không đóng băng vào model).
    public string TenantId { get; set; } = "phong-kham-a";

    public DbSet<PriceItem> PriceItems => Set<PriceItem>();
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<Member> Members => Set<Member>();
    public DbSet<Purchase> Purchases => Set<Purchase>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        // EF Core 10 — query filter CÓ TÊN.
        // .NET 8: mỗi entity chỉ có 1 filter; phải gộp "chưa xoá && đúng tenant" vào 1 biểu thức,
        //   IgnoreQueryFilters() tắt cả hai => màn hình thùng rác đọc được dữ liệu tenant khác.
        b.Entity<Document>()
            .HasQueryFilter("SoftDelete", d => !d.IsDeleted)
            .HasQueryFilter("Tenant", d => d.TenantId == TenantId);
    }
}

public sealed class PriceItem { public int Id { get; set; } public string Sku { get; set; } = ""; public long Price { get; set; } }
public sealed class Document { public int Id { get; set; } public string TenantId { get; set; } = ""; public string Title { get; set; } = ""; public bool IsDeleted { get; set; } }
public sealed class Member { public int Id { get; set; } public string Name { get; set; } = ""; public string Phone { get; set; } = ""; public DateOnly JoinedOn { get; set; } }
public sealed class Purchase { public int Id { get; set; } public int MemberId { get; set; } public long Total { get; set; } public string Channel { get; set; } = ""; }

public static class LabSeed
{
    public static async Task ResetAsync(LabDbContext db)
    {
        await db.Database.EnsureDeletedAsync();
        await db.Database.EnsureCreatedAsync();

        // 5.000 mã hàng cho demo đổi giá hàng loạt + bảng giá.
        await db.Database.ExecuteSqlRawAsync(
            "WITH RECURSIVE c(x) AS (SELECT 1 UNION ALL SELECT x + 1 FROM c WHERE x < 5000) " +
            "INSERT INTO PriceItems (Sku, Price) SELECT 'SKU-' || x, 100000 + x * 10 FROM c");

        db.Documents.AddRange(
            new() { TenantId = "phong-kham-a", Title = "Hồ sơ BN Trần Văn An" },
            new() { TenantId = "phong-kham-a", Title = "Hồ sơ BN Lê Thị Bình", IsDeleted = true },
            new() { TenantId = "phong-kham-a", Title = "Phiếu xét nghiệm 0142", IsDeleted = true },
            new() { TenantId = "phong-kham-b", Title = "Hồ sơ BN Phạm Quốc Cường" },
            new() { TenantId = "phong-kham-b", Title = "Hồ sơ BN Đỗ Mai Dung", IsDeleted = true },
            new() { TenantId = "phong-kham-b", Title = "Đơn thuốc 0977", IsDeleted = true });

        Member[] members =
        [
            new() { Name = "Nguyễn Hoàng", Phone = "0901 000 111", JoinedOn = new(2026, 9, 2) },
            new() { Name = "Trần Thu Hà", Phone = "0902 000 222", JoinedOn = new(2026, 9, 15) },
            new() { Name = "Lê Minh Khôi", Phone = "0903 000 333", JoinedOn = new(2026, 10, 1) },
            new() { Name = "Phạm Ngọc Lan", Phone = "0904 000 444", JoinedOn = new(2026, 10, 20) },
            new() { Name = "Võ Đức Mạnh", Phone = "0905 000 555", JoinedOn = new(2026, 11, 5) },
        ];
        db.Members.AddRange(members);
        await db.SaveChangesAsync();

        db.Purchases.AddRange(
            new() { MemberId = members[0].Id, Total = 1_250_000, Channel = "web" },
            new() { MemberId = members[0].Id, Total = 480_000, Channel = "app" },
            new() { MemberId = members[2].Id, Total = 3_900_000, Channel = "web" },
            new() { MemberId = members[2].Id, Total = 720_000, Channel = "cửa hàng" });
        await db.SaveChangesAsync();
    }
}
