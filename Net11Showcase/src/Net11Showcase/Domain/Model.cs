using System.Text.Json.Serialization;

namespace Net11Showcase.Domain;

// ───────────────────────────── Entities (EF Core 11) ─────────────────────────────

public sealed class Category
{
    public int Id { get; set; }
    public required string Name { get; set; }
}

public sealed class Product
{
    public int Id { get; set; }
    public required string Sku { get; set; }
    public required string Name { get; set; }
    public decimal Price { get; set; }
    public bool IsArchived { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }

    public int CategoryId { get; set; }
    public Category Category { get; set; } = null!;   // to-one: EF 11 bỏ JOIN thừa khi split query

    public List<string> Tags { get; set; } = [];      // primitive collection
    public List<Review> Reviews { get; set; } = [];   // to-many
}

public sealed class Review
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public int Stars { get; set; }
    public string? Comment { get; set; }
}

public sealed class Customer
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string Email { get; set; }
}

public sealed class Order
{
    public int Id { get; set; }
    public int? CustomerId { get; set; }              // nullable => có đơn "mồ côi" để demo FULL JOIN
    public DateTimeOffset CreatedAt { get; set; }
    public decimal Total { get; set; }

    // Complex collection lưu dạng JSON column (ToJson) – xem AppDbContext.
    public List<OrderLine> Lines { get; set; } = [];
}

public sealed class OrderLine
{
    public required string Sku { get; set; }
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
}

// ───────────────────────────── DTO ─────────────────────────────

public sealed record ProductDto(int Id, string Sku, string Name, decimal Price, string Category);
public sealed record ProductNotFound(int Id);
public sealed record ProductArchived(int Id, DateTimeOffset ArchivedAt);

// ★ .NET 11 / C# 15 — Union types
// Hữu ích: kiểu "Result" chuẩn ngôn ngữ, không cần OneOf/base class giả.
//          - Implicit conversion: `ProductLookup r = dto;` / `r = new ProductNotFound(id);`
//          - switch exhaustive: thêm case mới mà quên xử lý => compiler cảnh báo CS8509.
//          - System.Text.Json + Minimal API + OpenAPI hiểu union (OpenAPI sinh `anyOf`).
// .NET 10: abstract record + `_ => ...` default arm bắt buộc; thêm case mới compiler im lặng.
// Trade-off: union từ keyword là struct giữ `object` => value-type case bị boxing.
//            Hot path cần custom union theo non-boxing pattern.
public union ProductLookup(ProductDto, ProductNotFound, ProductArchived);

// Union trong REQUEST body: client gửi id (number) HOẶC sku (string).
// Number vs string phân biệt được bằng shape JSON => không cần [JsonUnion] classifier.
// Lưu ý: union CHỈ bind được từ JSON body; route/query/header/form thì không.
public union ProductRef(int, string);

// ⚠ Đã kiểm chứng khi chạy thật (.NET 11.0.0): Minimal API dùng JsonSerializerDefaults.Web
//   => NumberHandling = AllowReadingFromString => case `int` cũng nhận JSON string
//   => "LP-001" bị STJ báo "JSON value type 'String' is ambiguous for union type ProductRef" (400).
//   [JsonNumberHandling(Strict)] trên property KHÔNG có tác dụng với union (đã thử).
// Fix: NumberHandling = Strict cho JSON của API (Program.cs). Cách khác: custom type classifier cho union.
public sealed record AddToCartRequest(ProductRef Product, int Quantity);

// ★ .NET 11 / C# 15 — Closed hierarchy + STJ suy luận polymorphism
// Hữu ích: `closed` => chỉ kế thừa được trong assembly này => switch exhaustive
//          + `InferClosedTypePolymorphism` => STJ tự sinh $type cho mọi derived type.
// .NET 10: phải liệt kê thủ công từng [JsonDerivedType(typeof(X), "X")]; quên 1 dòng => runtime lỗi.
// Trade-off: 2 derived type trùng simple name => discriminator va chạm; phải opt-in thuộc tính.
[JsonPolymorphic(InferClosedTypePolymorphism = true)]
public closed record OrderEvent(int OrderId, DateTimeOffset At);
public sealed record OrderPlaced(int OrderId, DateTimeOffset At, decimal Total) : OrderEvent(OrderId, At);
public sealed record OrderShipped(int OrderId, DateTimeOffset At, string Carrier) : OrderEvent(OrderId, At);
public sealed record OrderCancelled(int OrderId, DateTimeOffset At, string Reason) : OrderEvent(OrderId, At);

public static class OrderEventText
{
    // Không có `_ =>`: hierarchy closed nên compiler biết đã phủ đủ.
    public static string Describe(OrderEvent e) => e switch
    {
        OrderPlaced p    => $"Đơn #{p.OrderId} đã đặt, tổng {p.Total:N0}đ",
        OrderShipped s   => $"Đơn #{s.OrderId} đã giao cho {s.Carrier}",
        OrderCancelled c => $"Đơn #{c.OrderId} bị huỷ: {c.Reason}",
    };
}
