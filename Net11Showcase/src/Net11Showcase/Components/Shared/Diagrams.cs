namespace Net11Showcase.Components.Shared;

// Hình minh hoạ của từng tình huống: sơ đồ trước/sau (mỗi làn là các bước nối nhau, bước cuối là kết cục)
// và, khi tình huống có con số, một biểu đồ cột so sánh hai bản.
public sealed record Metric(string Title, double Old, double New, string OldText, string NewText);
public sealed record Flow(string[] Old, string[] New, Metric? Metric = null);

public static class Diagrams
{
    public static readonly Dictionary<string, Flow> All = new()
    {
        // .NET 10 → .NET 11
        ["Async validation"] = new(["Form đăng ký", "Mỗi controller tự kiểm tra trùng", "Mỗi nơi một kiểu lỗi"],
                                   ["Form đăng ký", "[UniqueEmail] hỏi database", "Một format lỗi"]),
        ["CSRF tự động"] = new(["Mở form ở server A", "Gửi về server B", "Khác key: token sai"],
                               ["Mở form ở server A", "Gửi về server B", "Xét Sec-Fetch-Site: qua"]),
        ["Union types"] = new(["Thêm trạng thái mới", "Compiler im lặng", "Khách gặp lỗi 500"],
                              ["Thêm trạng thái mới", "Build báo thiếu nhánh", "Sửa ngay trên máy dev"]),
        ["EF Core 11 FullJoin"] = new(["Đơn hàng + giao dịch", "2 LEFT JOIN rồi Union", "Dài, dễ sai"],
                                      ["Đơn hàng + giao dịch", "FullJoin(...)", "1 câu FULL JOIN"]),
        ["Blazor CacheView"] = new(["Nghìn lượt mở danh mục", "Mỗi lượt một query", "Database quá tải"],
                                   ["Nghìn lượt mở danh mục", "Danh sách render 1 lần", "Database nhẹ tải"]),
        ["JSON Lines streaming"] = new(["500.000 dòng", "Gom hết vào RAM", "Server hết RAM"],
                                       ["500.000 dòng", "Ghi từng dòng ra response", "RAM đứng yên"]),
        ["SignalR auth refresh"] = new(["Token hết hạn", "Kết nối bị cắt", "Màn hình nhấp nháy"],
                                       ["Token sắp hết hạn", "Làm mới trên kết nối đang mở", "Không gián đoạn"]),
        ["OpenAPI 3.2"] = new(["API có SSE, union", "File 3.1 mô tả thiếu", "Client sinh sai kiểu"],
                              ["API có SSE, union", "File 3.2 mô tả đủ", "Client sinh đúng"]),
        ["OpenTelemetry native"] = new(["Khách báo web chậm", "Chưa gắn instrumentation", "Không biết chậm ở đâu"],
                                       ["Khách báo web chậm", "Trace sẵn cho mọi request", "Thấy API nào chậm"]),

        // .NET 8 → .NET 10
        ["HybridCache"] = new(["50 request hụt cache", "50 lần query", "Database 100% CPU"],
                              ["50 request hụt cache", "Gộp theo key", "1 lần query"],
            new("Số lần query khi 50 request cùng hụt cache", 50, 1, "50 lần", "1 lần")),
        ["Validation có sẵn"] = new(["Request thiếu số điện thoại", "Vào thẳng handler", "Rác vào database"],
                                    ["Request thiếu số điện thoại", "AddValidation() chặn", "400 kèm tên trường"]),
        ["Server-Sent Events"] = new(["Server có số mới", "Tự ghép chuỗi, tự flush", "Hoặc kéo cả SignalR"],
                                     ["Server có số mới", "TypedResults.ServerSentEvents", "Trình duyệt nhận ngay"]),
        ["Task.WhenEach"] = new(["Gọi 3 hãng", "WhenAll chờ đủ cả 3", "Giá hiện sau 1,8 giây"],
                                ["Gọi 3 hãng", "Hãng nào xong hiện trước", "Giá đầu sau 0,3 giây"],
            new("Thời gian chờ tới giá đầu tiên", 1.8, 0.3, "1,8 giây", "0,3 giây")),
        ["Guid v7"] = new(["Guid.NewGuid()", "Chèn rải khắp index", "Ghi chậm dần"],
                          ["Guid.CreateVersion7()", "Mã mới nằm cuối index", "Ghi nhanh, vẫn khó đoán"]),
        ["LINQ LeftJoin"] = new(["Khách + đơn mua", "GroupJoin + SelectMany + DefaultIfEmpty", "Dễ thành INNER JOIN"],
                                ["Khách + đơn mua", "LeftJoin(...)", "1 câu LEFT JOIN"],
            new("Số toán tử LINQ phải viết cho một LEFT JOIN", 3, 1, "3 toán tử", "1 toán tử")),
        ["Query filter có tên"] = new(["Mở thùng rác", "IgnoreQueryFilters() tắt hết", "Lộ hồ sơ chi nhánh khác"],
                                      ["Mở thùng rác", "Chỉ tắt \"SoftDelete\"", "\"Tenant\" vẫn lọc"]),
        ["JSON chặn khoá trùng"] = new(["2 trường amount", "Tường lửa đọc 100 nghìn", "App đọc 99 triệu"],
                                       ["2 trường amount", "Gặp khoá trùng là lỗi", "Trả 400"]),
        ["MapStaticAssets"] = new(["Deploy app.css mới", "Tên file giữ nguyên", "Khách thấy bản cũ"],
                                  ["Deploy app.css mới", "Tên file kèm mã băm mới", "Khách nhận bản mới"]),
        ["OpenAPI có sẵn"] = new(["Cần file mô tả API", "Cài Swashbuckle / NSwag", "Thêm package phải canh"],
                                 ["Cần file mô tả API", "AddOpenApi() + MapOpenApi()", "Ra cùng framework"],
            new("Package ngoài framework phải cài", 1, 0, "1 package", "0")),

        // .NET 6 → .NET 8
        ["Rate limiting"] = new(["Bot bấm gửi OTP liên tục", "Framework không chặn", "Hoá đơn SMS tăng"],
                                ["Bot bấm gửi OTP liên tục", "Quá 3 lần / 30 giây", "Trả 429"],
            new("Tin OTP được gửi khi bấm 5 lần liên tiếp", 5, 3, "5 tin", "3 tin")),
        ["Output cache"] = new(["Nghìn lượt xem bảng giá", "Mỗi lượt một query", "Database làm việc thừa"],
                               ["Nghìn lượt xem bảng giá", "CacheOutput()", "1 query mỗi chu kỳ"],
            new("Số lần query khi gọi bảng giá 3 lần", 3, 1, "3 lần", "1 lần")),
        ["ExecuteUpdate"] = new(["Đổi giá 5.000 dòng", "Tải 5.000 entity về RAM", "5.000 câu UPDATE"],
                                ["Đổi giá 5.000 dòng", "ExecuteUpdateAsync", "1 câu UPDATE"],
            new("Số câu UPDATE khi đổi giá 5.000 dòng", 5000, 1, "5.000 câu", "1 câu")),
        ["IExceptionHandler + ProblemDetails"] = new(["Lỗi xảy ra", "Mỗi API trả một kiểu", "Lộ thông tin nội bộ"],
                                                     ["Lỗi xảy ra", "Một IExceptionHandler", "ProblemDetails + traceId"]),
        ["Request timeout"] = new(["Đối tác treo 30 giây", "Request chờ đủ 30 giây", "Dồn ứ, cả site chậm"],
                                  ["Đối tác treo 30 giây", "Policy cắt sau 2 giây", "Trả 504"],
            new("Thời gian request bị giữ khi đối tác treo", 30, 2, "30 giây", "2 giây")),
        ["TimeProvider"] = new(["Logic hạn voucher", "DateTime.Now rải rác", "Không test được đêm giao thừa"],
                               ["Logic hạn voucher", "Inject TimeProvider", "Test đặt giờ tuỳ ý"]),
        ["Keyed services"] = new(["Thẻ hay ví?", "Factory với switch", "Thêm cổng là sửa factory"],
                                 ["Thẻ hay ví?", "Lấy service theo khoá", "Thêm cổng: 1 dòng đăng ký"]),
        ["Streaming rendering"] = new(["Mở trang tổng quan", "Chờ query 2 giây", "Trang trắng 2 giây"],
                                      ["Mở trang tổng quan", "Gửi khung trang ngay", "Báo cáo tự điền sau"],
            new("Thời gian nhìn trang trắng", 2, 0, "2 giây", "gần 0")),
        ["Blazor static SSR"] = new(["Khách mở trang công khai", "Mỗi khách 1 WebSocket", "Tốn RAM server"],
                                    ["Khách mở trang công khai", "Trả HTML như web thường", "Không giữ kết nối"],
            new("Kết nối WebSocket giữ cho mỗi khách", 1, 0, "1 kết nối", "0")),
    };
}
