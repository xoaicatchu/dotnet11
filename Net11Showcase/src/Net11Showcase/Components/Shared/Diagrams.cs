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
        ["CSRF tự động"] = new(["Mở form ở server A", "Bấm gửi, rơi vào server B", "B không đọc được mã của A"],
                               ["Mở form ở server A", "Bấm gửi, rơi vào server B", "Trình duyệt báo cùng site: cho qua"]),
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
        ["OpenTelemetry native"] = new(["Khách báo web chậm", "Chưa cài công cụ ghi vết", "Không biết chậm ở đâu"],
                                       ["Khách báo web chậm", "Mọi request đã được ghi vết", "Thấy API nào chậm"]),

        // .NET 8 → .NET 10
        ["HybridCache"] = new(["50 request hụt cache", "50 lần query", "Database 100% CPU"],
                              ["50 request hụt cache", "Gộp các request trùng nhau", "1 lần query"],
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

    // Một câu nói thẳng tính năng làm gì, không dùng thuật ngữ. Hiện ở đầu mỗi thẻ.
    public static readonly Dictionary<string, string> Plain = new()
    {
        ["Async validation"] = "Luật kiểm tra dữ liệu nay được phép hỏi database (ví dụ: email này đã có ai dùng chưa). Viết luật một lần, mọi API dùng chung.",
        ["CSRF tự động"] = "App tự chặn request giả mạo gửi từ trang web khác. Không phải viết dòng nào, không cần mã bí mật trong form.",
        ["Union types"] = "C# cho khai báo \"kết quả chỉ có thể là A, B hoặc C\". Quên xử lý một trường hợp thì không build được.",
        ["EF Core 11 FullJoin"] = "Lấy mọi dòng của cả hai bảng, khớp hay không khớp, bằng một lệnh. Trước phải ghép hai câu query.",
        ["Blazor CacheView"] = "Lưu sẵn riêng một phần của trang (ví dụ danh sách sản phẩm) để khỏi hỏi database mỗi lượt xem. Phần còn lại vẫn tính riêng cho từng người.",
        ["JSON Lines streaming"] = "Xuất file lớn kiểu đọc dòng nào gửi dòng đó, không gom hết vào bộ nhớ rồi mới gửi.",
        ["SignalR auth refresh"] = "Kết nối realtime đổi được phiên đăng nhập mới mà không phải ngắt ra nối lại.",
        ["OpenAPI 3.2"] = "File mô tả API do app tự sinh nay ghi được đủ hơn, nên code client sinh từ nó ít sai hơn.",
        ["OpenTelemetry native"] = "Mỗi request tự được ghi lại đường đi và thời gian. Bật một dòng là xem được trong công cụ giám sát.",

        ["HybridCache"] = "Bộ nhớ đệm mới: khi dữ liệu đệm hết hạn mà nhiều người hỏi cùng lúc, chỉ một lượt đi lấy lại, các lượt khác chờ dùng chung.",
        ["Validation có sẵn"] = "API tự kiểm tra dữ liệu gửi lên theo luật khai trên model và tự trả lỗi 400. Không cần cài thư viện.",
        ["Server-Sent Events"] = "Có sẵn cách để server đẩy dữ liệu xuống trình duyệt liên tục, viết bằng một dòng.",
        ["Task.WhenEach"] = "Gọi nhiều việc song song và xử lý ngay việc nào xong trước, không phải chờ đủ tất cả.",
        ["Guid v7"] = "Kiểu mã ngẫu nhiên mới có kèm thời điểm tạo, nên mã sinh sau luôn xếp sau: người ngoài khó đoán mà database vẫn ghi nhanh.",
        ["LINQ LeftJoin"] = "Viết \"lấy hết bảng trái, bảng phải có thì ghép\" bằng một lệnh thay vì ba.",
        ["Query filter có tên"] = "Các bộ lọc tự động (ẩn dòng đã xoá, chỉ lấy dữ liệu chi nhánh mình) nay tắt được từng cái, không phải tắt cả cụm.",
        ["JSON chặn khoá trùng"] = "Có tuỳ chọn từ chối JSON chứa hai trường trùng tên, chặn kiểu lừa: lớp kiểm tra đọc giá trị này, app đọc giá trị kia.",
        ["MapStaticAssets"] = "File CSS và JS tự được đổi tên theo nội dung mỗi lần build, nên trình duyệt luôn tải bản mới sau khi deploy.",
        ["OpenAPI có sẵn"] = "Framework tự sinh file mô tả API. Không cần cài Swashbuckle.",

        ["Rate limiting"] = "Có sẵn bộ giới hạn số lần gọi (ví dụ 3 lần mỗi 30 giây), gắn vào từng API. Gọi quá thì nhận lỗi 429.",
        ["Output cache"] = "Server lưu sẵn câu trả lời của một API và trả lại ngay cho các lượt gọi sau. Dữ liệu đổi thì xoá bản lưu.",
        ["ExecuteUpdate"] = "Sửa hoặc xoá hàng loạt bằng một lệnh chạy thẳng trong database, không tải từng dòng về sửa.",
        ["IExceptionHandler + ProblemDetails"] = "Một chỗ duy nhất bắt mọi lỗi và trả về cùng một khuôn dạng, không lộ chi tiết nội bộ.",
        ["Request timeout"] = "Đặt được thời gian tối đa cho từng API. Quá hạn thì framework tự cắt và trả lời người dùng.",
        ["TimeProvider"] = "Đồng hồ của app thay được bằng đồng hồ giả khi test, nên thử được mọi ngày giờ mà không phải chờ.",
        ["Keyed services"] = "Đăng ký nhiều cách làm cho cùng một việc, mỗi cách một tên. Lúc chạy lấy theo tên.",
        ["Streaming rendering"] = "Trang hiện ngay phần đã sẵn sàng, phần chậm tự điền vào sau trong cùng một lần tải.",
        ["Blazor static SSR"] = "Blazor nay xuất được trang HTML thường, không giữ kết nối riêng cho từng người xem.",
    };
}
