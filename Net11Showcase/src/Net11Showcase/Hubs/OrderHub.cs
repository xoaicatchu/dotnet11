using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Net11Showcase.Domain;

namespace Net11Showcase.Hubs;

// ★ .NET 11 — SignalR authentication refresh + client cancel invocation
//
// Vấn đề .NET 10:
//   - Access token sống 5–15 phút. Bật CloseOnAuthenticationExpiration => hết hạn là server ĐÓNG
//     kết nối, client reconnect => mất group membership, mất message đang bay, UI giật.
//     Không bật => kết nối sống mãi với token đã hết hạn/bị thu hồi (lỗ hổng).
//   - InvokeAsync (không phải stream) KHÔNG huỷ được từ client: user bấm "Huỷ" nhưng server vẫn chạy.
// .NET 11:
//   - Client tự gọi endpoint /refresh gửi token mới TRÊN CÙNG kết nối; hub kiểm tra identity mới
//     (OnAuthenticationRefresh) => giữ kết nối + vẫn an toàn.
//   - CancellationToken trong hub method được trigger khi client cancel invocation.
// Cấu hình option xem Program.cs (MapHub). Client mẫu: scripts/hub-client.cs
[Authorize]
public sealed class OrderHub(ILogger<OrderHub> logger) : Hub
{
    public override async Task OnConnectedAsync()
    {
        var userId = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier) ?? Context.User?.Identity?.Name;
        await Groups.AddToGroupAsync(Context.ConnectionId, $"user:{userId}");
        await base.OnConnectedAsync();
    }

    // Closed hierarchy đi qua JsonHubProtocol: client nhận đúng $type.
    // (Union/closed chỉ hỗ trợ JSON hub protocol – MessagePack/Newtonsoft không hỗ trợ.)
    public Task<OrderEvent> Ping(int orderId)
        => Task.FromResult<OrderEvent>(new OrderShipped(orderId, DateTimeOffset.UtcNow, "GHN"));

    // Báo cáo chạy lâu – client có thể huỷ giữa chừng (mới ở .NET 11 cho invocation thường).
    public async Task<string> BuildReport(int days, CancellationToken cancellationToken)
    {
        for (var d = 1; d <= days; d++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Delay(500, cancellationToken);     // giả lập query nặng theo từng ngày
            logger.LogInformation("Report day {Day}/{Days}", d, days);
        }
        return $"Báo cáo {days} ngày xong";
    }
}
