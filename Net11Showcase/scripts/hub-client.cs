#!/usr/bin/env dotnet
#:package Microsoft.AspNetCore.SignalR.Client@11.0.0
#:include common.cs

// Chạy (SDK 11):
//   TOKEN=$(dotnet user-jwts create --project ../src/Net11Showcase --name an --valid-for 2m --output token)
//   dotnet run hub-client.cs -e HUB_URL=http://localhost:5080/hubs/orders -e TOKEN=$TOKEN
//
// ★ .NET 11 SDK — `dotnet run -e KEY=VALUE`: truyền env var trực tiếp, không cần export/launchSettings.

using Microsoft.AspNetCore.SignalR.Client;

var url = Env.Get("HUB_URL", "http://localhost:5080/hubs/orders");
var token = Env.Get("TOKEN", "");

await using var conn = new HubConnectionBuilder()
    .WithUrl(url, o => o.AccessTokenProvider = () => Task.FromResult<string?>(Env.Get("TOKEN", token)))
    // ★ .NET 11 — refresh auth TRƯỚC khi hết hạn, trên cùng kết nối (không reconnect, không mất group).
    // Thực tế: AccessTokenProvider gọi IdP/refresh-token để lấy access token mới.
    .WithAuthenticationRefresh(o => o.RefreshBeforeExpiration = TimeSpan.FromSeconds(30))
    .WithAutomaticReconnect()
    .Build();

await conn.StartAsync();
Console.WriteLine($"Connected: {conn.ConnectionId}");

var evt = await conn.InvokeAsync<System.Text.Json.JsonElement>("Ping", 42);
Console.WriteLine($"Ping => {evt}");   // {"$type":"OrderShipped",...} nhờ closed hierarchy

// ★ .NET 11 — huỷ invocation thường từ client => CancellationToken phía hub được trigger.
// .NET 10: cts.Cancel() chỉ làm client thôi chờ; server VẪN chạy hết 20 ngày báo cáo.
using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
try
{
    var report = await conn.InvokeAsync<string>("BuildReport", 20, cts.Token);
    Console.WriteLine(report);
}
catch (OperationCanceledException)
{
    Console.WriteLine("Đã huỷ BuildReport – xem log server: dừng ở ~ngày 4/20.");
}

var dup = SkuTools.FirstDuplicate([["LP-001", "PH-001"], ["lp-002", "LP-001"]]);
Console.WriteLine($"SKU trùng đầu tiên: {dup}");
