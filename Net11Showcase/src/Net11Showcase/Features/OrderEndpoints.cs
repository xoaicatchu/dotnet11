using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Net11Showcase.Data;
using Net11Showcase.Domain;

namespace Net11Showcase.Features;

public static class OrderEndpoints
{
    public static RouteGroupBuilder MapOrders(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/orders").WithTags("Orders");

        // ── ★ .NET 11 — OpenAPI 3.2 mô tả SSE bằng `itemSchema` ─────────────────────────
        // TypedResults.ServerSentEvents đã có từ .NET 10, nhưng OpenAPI 3.1 chỉ thấy
        // `text/event-stream` kiểu string => client không biết mỗi event có shape gì.
        // .NET 11: document ghi itemSchema = OrderEvent (kèm oneOf các derived type nhờ closed hierarchy).
        g.MapGet("/events", (CancellationToken ct)
            => TypedResults.ServerSentEvents(StreamEvents(ct), eventType: "order"));

        // ── Closed hierarchy serialize ra $type tự động ──────────────────────────────────
        // Kết quả: [{"$type":"OrderPlaced","OrderId":1,...},{"$type":"OrderShipped",...}]
        // .NET 10: thiếu [JsonDerivedType] => serialize theo base type, MẤT field Carrier/Reason.
        g.MapGet("/{id:int}/timeline", (int id) =>
        {
            var now = DateTimeOffset.UtcNow;
            List<OrderEvent> timeline =
            [
                new OrderPlaced(id, now.AddHours(-5), 42_000_000m),
                new OrderShipped(id, now.AddHours(-1), "GHN"),
            ];
            return TypedResults.Ok(timeline.Select(e => new { Event = e, Text = OrderEventText.Describe(e) }));
        });

        // ── ★ .NET 11 — JSON Lines streaming (SerializeAsyncEnumerable, topLevelValues) ───
        // Hữu ích: export hàng trăm nghìn đơn mà RAM phẳng: đọc từ DB tới đâu ghi ra socket tới đó,
        //          mỗi dòng 1 JSON object => client đọc từng dòng (jq, Spark, BigQuery load đều hiểu).
        // .NET 10: serialize IAsyncEnumerable ra 1 mảng JSON lớn `[...]` (client phải parse cả mảng),
        //          muốn JSONL phải tự vòng lặp Serialize + WriteAsync("\n") + Flush.
        g.MapGet("/export.jsonl", async (HttpResponse res, AppDbContext db, CancellationToken ct) =>
        {
            res.ContentType = "application/jsonl";
            var rows = db.Orders.AsNoTracking()
                .OrderBy(o => o.Id)
                .Select(o => new { o.Id, o.CustomerId, o.CreatedAt, o.Total, o.Lines })
                .AsAsyncEnumerable();

            await JsonSerializer.SerializeAsyncEnumerable(res.Body, rows, topLevelValues: true, cancellationToken: ct);
        });

        return g;
    }

    private static async IAsyncEnumerable<OrderEvent> StreamEvents([EnumeratorCancellation] CancellationToken ct)
    {
        var id = 1000;
        while (!ct.IsCancellationRequested)
        {
            id++;
            yield return new OrderPlaced(id, DateTimeOffset.UtcNow, Random.Shared.Next(1, 50) * 1_000_000m);
            await Task.Delay(TimeSpan.FromSeconds(2), ct);
            yield return Random.Shared.Next(4) == 0
                ? new OrderCancelled(id, DateTimeOffset.UtcNow, "Khách đổi ý")
                : new OrderShipped(id, DateTimeOffset.UtcNow, "GHTK");
            await Task.Delay(TimeSpan.FromSeconds(2), ct);
        }
    }
}
