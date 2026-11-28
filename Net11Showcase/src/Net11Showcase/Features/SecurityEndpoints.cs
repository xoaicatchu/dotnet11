using Microsoft.AspNetCore.Mvc;

namespace Net11Showcase.Features;

// ★ .NET 11 — Automatic CSRF protection (Fetch Metadata: Sec-Fetch-Site / Origin)
//
// Vấn đề .NET 10:
//   - Phải AddAntiforgery() + UseAntiforgery(), form phải render hidden token,
//     SPA phải gọi endpoint lấy token rồi gắn header X-XSRF-TOKEN; cần Data Protection key ring
//     chia sẻ giữa các instance (Redis/Blob) => nhiều app chạy nhiều pod bị lỗi token "ngẫu nhiên".
// .NET 11:
//   - WebApplication.CreateBuilder tự gắn middleware. Middleware đọc header Sec-Fetch-Site
//     (fallback Origin) mà trình duyệt tự gửi, không thể giả mạo từ trang khác.
//   - Không token, không Data Protection, không state => scale ngang không lo.
// Phạm vi: chỉ endpoint có IAntiforgeryMetadata.RequiresValidation = true:
//   Minimal API bind FORM, Blazor SSR form, MVC [ValidateAntiForgeryToken].
//   Endpoint JSON thường KHÔNG bị ảnh hưởng.
// Trade-off / breaking:
//   - Cross-origin form post => 400. Kiểm tra OIDC response_mode=form_post, webhook form-encoded,
//     IdentityServer/Duende (thứ tự middleware), front-channel logout.
//   - Trình duyệt rất cũ không gửi Sec-Fetch-Site: cân nhắc giữ thêm token-based antiforgery.
public static class SecurityEndpoints
{
    public static IEndpointRouteBuilder MapSecurityDemos(this IEndpointRouteBuilder app)
    {
        // Form-bound endpoint => tự được CSRF-protect. Không có dòng nào về antiforgery!
        //   curl -X POST .../newsletter -d "email=a@b.c" -H "Sec-Fetch-Site: same-origin"  => 200
        //   curl -X POST .../newsletter -d "email=a@b.c" -H "Sec-Fetch-Site: cross-site"   => 400
        app.MapPost("/forms/newsletter", ([FromForm] string email)
            => Results.Ok(new { subscribed = email }))
           .WithTags("CSRF");

        // Webhook từ bên thứ 3 (Stripe/MoMo/VNPay gửi form-encoded, cross-site, không cookie)
        // => opt-out CÓ CHỦ ĐÍCH. Bảo vệ bằng chữ ký HMAC thay vì CSRF.
        app.MapPost("/webhooks/payment", ([FromForm] string txnRef, [FromForm] string signature)
            => Results.Ok(new { received = txnRef }))
           .DisableAntiforgery()
           .WithTags("CSRF");

        // ★ .NET 11 — [ShortCircuit] dạng attribute
        // Hữu ích: health/robots.txt bỏ qua TOÀN BỘ middleware sau routing (auth, CORS, CSRF,
        //          rate limit, logging) => rẻ nhất có thể, không bị auth chặn probe của k8s.
        // .NET 10: chỉ có .ShortCircuit() fluent cho Minimal API; MVC controller không dùng được.
        app.MapGet("/health", [ShortCircuit] () => "Healthy");

        return app;
    }
}
