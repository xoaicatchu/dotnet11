using Microsoft.EntityFrameworkCore;
using Net11Showcase.Data;
using Net11Showcase.Domain;

namespace Net11Showcase.Features;

public static class ProductEndpoints
{
    public sealed record SearchRequest(string? Text, decimal? MaxPrice, string[]? Tags, int Page = 1, int PageSize = 20);

    public static RouteGroupBuilder MapProducts(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/products").WithTags("Products");

        // ── 1. Union làm kết quả service + exhaustive switch ─────────────────────────────
        g.MapGet("/{id:int}", async (int id, ProductService svc, CancellationToken ct) =>
        {
            ProductLookup result = await svc.FindAsync(id, ct);
            return result switch
            {
                ProductDto p      => Results.Ok(p),
                ProductNotFound n => Results.NotFound(new { n.Id }),
                ProductArchived a => Results.Problem(statusCode: 410, title: "Sản phẩm đã ngừng bán",
                                                     detail: $"Ngừng bán từ {a.ArchivedAt:d}"),
                // KHÔNG có `_ =>`. Nếu sau này thêm case `ProductDraft` vào union,
                // build sẽ báo CS8509 tại đây => không lọt bug "trả 500 vì quên case".
            };
        });

        // ── 2. Trả THẲNG union làm JSON body ────────────────────────────────────────────
        // STJ ghi giá trị của case đang active (không có wrapper {"value":..}).
        // OpenAPI 3.2 mô tả response là anyOf[ProductDto, ProductNotFound, ProductArchived].
        // .NET 10: phải trả `object` => OpenAPI mất schema, client generator sinh `any`.
        g.MapGet("/{id:int}/raw", async (int id, ProductService svc, CancellationToken ct)
            => await svc.FindAsync(id, ct));

        // ── 3. Union trong REQUEST body ──────────────────────────────────────────────────
        // { "product": 2, "quantity": 1 }  hoặc  { "product": "LP-002", "quantity": 1 }
        // .NET 10: phải nhận JsonElement rồi tự đoán kiểu, hoặc tách 2 field ProductId/Sku nullable.
        g.MapPost("/cart", async (AddToCartRequest req, AppDbContext db, CancellationToken ct) =>
        {
            var query = req.Product switch
            {
                int id     => db.Products.Where(p => p.Id == id),
                string sku => db.Products.Where(p => p.Sku == sku),
            };
            var product = await query.Select(p => new { p.Id, p.Name, p.Price }).FirstOrDefaultAsync(ct);
            return product is null
                ? Results.NotFound()
                : Results.Ok(new { product.Name, req.Quantity, Subtotal = product.Price * req.Quantity });
        });

        // ── 4. ★ .NET 11 — HTTP QUERY method hợp lệ trong OpenAPI 3.2 ───────────────────
        // Hữu ích: search phức tạp cần body (filter lồng nhau, mảng tag) nhưng vẫn là thao tác
        //          an toàn/idempotent, cache được – đúng ngữ nghĩa hơn POST /search.
        // .NET 10: map được QUERY nhưng OpenAPI 3.1 không có operation QUERY => tài liệu/gen client lỗi.
        // Trade-off: nhiều proxy/CDN/WAF cũ chưa hiểu QUERY – kiểm tra hạ tầng trước khi public.
        g.MapMethods("/search", ["QUERY"], async (SearchRequest req, AppDbContext db, CancellationToken ct) =>
        {
            // ★ C# 15 — collection expression arguments: truyền comparer/capacity ngay trong [...]
            // .NET 10: new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ... }
            HashSet<string> tags = [with(StringComparer.OrdinalIgnoreCase), .. req.Tags ?? []];

            var q = db.Products.Where(p => !p.IsArchived);
            if (!string.IsNullOrWhiteSpace(req.Text)) q = q.Where(p => p.Name.Contains(req.Text));
            if (req.MaxPrice is { } max) q = q.Where(p => p.Price <= max);
            // HashSet chỉ khử trùng lặp in-memory ("ultrabook" == "ULTRABOOK"); SQL vẫn so sánh phân biệt hoa thường
            // => chuẩn hoá về lowercase (dữ liệu tag lưu lowercase) trước khi đẩy xuống DB.
            foreach (var t in tags) { var tag = t.ToLowerInvariant(); q = q.Where(p => p.Tags.Contains(tag)); }

            var items = await q.OrderBy(p => p.Id)
                .Skip((req.Page - 1) * req.PageSize).Take(req.PageSize)
                .Select(p => new ProductDto(p.Id, p.Sku, p.Name, p.Price, p.Category.Name))
                .ToListAsync(ct);

            List<ProductDto> page = [with(capacity: items.Count), .. items];
            return TypedResults.Ok(page);
        });

        // ── 5. ★ .NET 11 — [Obsolete] tự thành `deprecated: true` trong OpenAPI ─────────
        // Hữu ích: đánh dấu deprecate 1 chỗ trong C#, Swagger UI/Scalar/Kiota tự gạch ngang.
        // .NET 10: phải viết IOpenApiOperationTransformer hoặc .WithOpenApi(o => { o.Deprecated = true; }).
#pragma warning disable CS0618
        g.MapGet("/legacy/{id:int}", GetLegacy);
#pragma warning restore CS0618

        // Endpoint có tham số query kiểu int: /api/products/page?page=abc => binding lỗi (demo endpoint filter .NET 11)
        g.MapGet("/page", async (int page, AppDbContext db, CancellationToken ct)
            => await db.Products.OrderBy(p => p.Id).Skip((page - 1) * 2).Take(2).Select(p => p.Name).ToListAsync(ct));

        // ── 6. EF Core 11 — MaxByAsync dịch sang SQL ─────────────────────────────────────
        // .NET 10: OrderByDescending(...).FirstOrDefaultAsync() – dài và dễ quên ORDER BY.
        g.MapGet("/most-reviewed", async (AppDbContext db, CancellationToken ct)
            => await db.Products.MaxByAsync(p => p.Reviews.Count(), ct) is { } p
                ? Results.Ok(new { p.Id, p.Name })
                : Results.NoContent());

        // ── 7. EF Core 11 — Split query không còn JOIN thừa ──────────────────────────────
        // Bật log SQL (appsettings.Development.json) để so sánh:
        //   EF 10: query thứ 2 (Reviews) vẫn INNER JOIN Categories + ORDER BY thêm khoá thừa.
        //   EF 11: bỏ cả hai. MS đo: split query nhanh hơn ~29%, single query ~22% (tuỳ schema).
        // Không cần sửa code – nâng package là có.
        g.MapGet("/with-reviews", async (AppDbContext db, CancellationToken ct)
            => await db.Products
                .Include(p => p.Category)
                .Include(p => p.Reviews)
                .AsSplitQuery()
                .Select(p => new { p.Id, p.Name, Category = p.Category.Name, Stars = p.Reviews.Select(r => r.Stars) })
                .ToListAsync(ct));

        return g;
    }

    [Obsolete("Dùng GET /api/products/{id}. Endpoint này sẽ bị xoá ở v3.")]
    private static IResult GetLegacy(int id) => Results.Redirect($"/api/products/{id}");
}

public sealed class ProductService(AppDbContext db)
{
    // Trả union: mỗi `return` tự implicit-convert sang ProductLookup.
    public async Task<ProductLookup> FindAsync(int id, CancellationToken ct)
    {
        var p = await db.Products.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new { x.Id, x.Sku, x.Name, x.Price, x.IsArchived, x.ArchivedAt, Category = x.Category.Name })
            .FirstOrDefaultAsync(ct);

        if (p is null) return new ProductNotFound(id);
        if (p.IsArchived) return new ProductArchived(p.Id, p.ArchivedAt ?? DateTimeOffset.MinValue);
        return new ProductDto(p.Id, p.Sku, p.Name, p.Price, p.Category);
    }
}
