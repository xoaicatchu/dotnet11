namespace Net11Showcase.Infrastructure;

public readonly record struct HeaderKey(string Name)
{
    public static readonly HeaderKey TenantId = new("X-Tenant-Id");
    public static readonly HeaderKey CorrelationId = new("X-Correlation-Id");
}

// ★ C# 15 — Extension indexers (mở rộng `extension` block của C# 14 sang indexer)
// Hữu ích: header/claim/route value có kiểu mạnh: `Request.Headers[HeaderKey.TenantId]`
//          trả string? (giá trị đầu), không còn `.FirstOrDefault()` + magic string khắp nơi.
// .NET 10: chỉ có extension method/property => `headers.Get(HeaderKey.TenantId)`; không dùng cú pháp [] được.
public static class HeaderExtensions
{
    extension(IHeaderDictionary headers)
    {
        public string? this[HeaderKey key] => headers[key.Name].FirstOrDefault();
    }
}

// ★ .NET 11 — Endpoint filter chạy CẢ KHI parameter binding lỗi
// Hữu ích: chuẩn hoá body lỗi 400 (query/route/header sai kiểu, thiếu param) theo format công ty
//          (traceId, errorCode...) ở 1 chỗ.
// ĐÃ KIỂM CHỨNG trên 11.0.0: áp dụng cho binding query/route (vd ?page=abc).
//          JSON body hỏng thì framework trả 400 TRƯỚC khi filter chạy (filter không được gọi).
// .NET 10: binding lỗi => framework trả 400 rỗng/ProblemDetails mặc định, filter KHÔNG được gọi
//          => phải dùng middleware/IProblemDetailsService đoán ngược lỗi.
public sealed class StandardBadRequestFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        var http = ctx.HttpContext;
        if (http.Response.StatusCode == StatusCodes.Status400BadRequest)
        {
            return TypedResults.Problem(
                statusCode: 400,
                title: "Request không hợp lệ",
                detail: "Kiểm tra lại định dạng JSON/tham số.",
                extensions: new Dictionary<string, object?>
                {
                    ["errorCode"] = "BIND_ERROR",
                    ["traceId"] = System.Diagnostics.Activity.Current?.TraceId.ToString(),
                    ["tenant"] = http.Request.Headers[HeaderKey.TenantId], // extension indexer
                });
        }
        return await next(ctx);
    }
}
