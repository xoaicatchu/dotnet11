using Microsoft.EntityFrameworkCore;
using Net11Showcase.Domain;

namespace Net11Showcase.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Review> Reviews => Set<Review>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Order> Orders => Set<Order>();

    protected override void ConfigureConventions(ModelConfigurationBuilder c)
    {
        // SQLite không có kiểu decimal (không so sánh/sort được) => lưu dạng double cho demo.
        // ⚠ BREAKING .NET 11: chuyển đổi double<->decimal giờ "làm tròn đúng",
        //   ví dụ (decimal)19.99d có thể ra 19.989999999999998436805981328.
        //   Code tiền tệ thật: dùng SQL Server/PostgreSQL decimal, KHÔNG convert qua double.
        c.Properties<decimal>().HaveConversion<double>();
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Product>().HasIndex(p => p.Sku).IsUnique();
        b.Entity<Customer>().HasIndex(c => c.Email).IsUnique();

        // ★ EF Core 11 — ExcludeForeignKeyFromMigrations()
        // Hữu ích: giữ navigation/relationship trong model nhưng KHÔNG tạo FK constraint trong DB
        //          (hợp với bảng ghi log/đơn import từ hệ thống khác, dữ liệu có thể "mồ côi").
        // .NET 10: muốn bỏ FK phải sửa tay migration sau mỗi lần add-migration.
        b.Entity<Order>()
            .HasOne<Customer>()
            .WithMany()
            .HasForeignKey(o => o.CustomerId)
            .ExcludeForeignKeyFromMigrations();

        // Complex collection -> JSON column. (EF 10 đã có ToJson cho complex type;
        // EF 11 mở rộng thêm cho TPT/TPC và cấu hình property bằng lambda chaining.)
        b.Entity<Order>().ComplexCollection(o => o.Lines, l => l.ToJson());

        // Trên SQL Server 2025 có thể index đường dẫn JSON (EF 11):
        //   b.Entity<Order>().HasIndex("Lines[].Sku");
        // SQLite không hỗ trợ nên để comment.
    }
}

public static class SeedData
{
    public static async Task EnsureSeededAsync(AppDbContext db, CancellationToken ct = default)
    {
        await db.Database.EnsureCreatedAsync(ct);
        if (await db.Categories.AnyAsync(ct)) return;

        var laptop = new Category { Name = "Laptop" };
        var phone = new Category { Name = "Phone" };

        db.Products.AddRange(
            new Product { Sku = "LP-001", Name = "ThinkPad X1", Price = 42_000_000m, Category = laptop, Tags = ["business", "ultrabook"],
                          Reviews = [new() { Stars = 5, Comment = "Bàn phím tuyệt" }, new() { Stars = 4 }] },
            new Product { Sku = "LP-002", Name = "MacBook Air", Price = 32_000_000m, Category = laptop, Tags = ["ultrabook"],
                          Reviews = [new() { Stars = 5 }, new() { Stars = 5 }, new() { Stars = 4 }] },
            new Product { Sku = "PH-001", Name = "Pixel 10", Price = 21_000_000m, Category = phone, Tags = ["android"] },
            new Product { Sku = "PH-OLD", Name = "Nokia 1280", Price = 300_000m, Category = phone, IsArchived = true,
                          ArchivedAt = DateTimeOffset.UtcNow.AddYears(-3) });

        var an = new Customer { Name = "Nguyễn An", Email = "an@example.com" };
        var binh = new Customer { Name = "Trần Bình", Email = "binh@example.com" };   // chưa có đơn
        db.Customers.AddRange(an, binh);
        await db.SaveChangesAsync(ct);

        db.Orders.AddRange(
            new Order { CustomerId = an.Id, CreatedAt = DateTimeOffset.UtcNow.AddDays(-2), Total = 42_000_000m,
                        Lines = [new() { Sku = "LP-001", Quantity = 1, UnitPrice = 42_000_000m }] },
            new Order { CustomerId = 999, CreatedAt = DateTimeOffset.UtcNow.AddDays(-1), Total = 21_000_000m,   // đơn mồ côi (import lỗi)
                        Lines = [new() { Sku = "PH-001", Quantity = 1, UnitPrice = 21_000_000m }] });
        await db.SaveChangesAsync(ct);
    }
}
