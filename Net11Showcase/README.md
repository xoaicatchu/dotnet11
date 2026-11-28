# Net11Showcase — Thuyết minh: .NET 11 hơn .NET 10 ở đâu (góc nhìn web dev)

Một app ASP.NET Core 11 duy nhất gồm **Minimal API + Blazor static SSR + SignalR + EF Core 11 (SQLite)**. Mỗi tính năng mới có comment `★ .NET 11` trong code, ghi 3 ý: **hữu ích ở đâu**, **.NET 10 phải làm thế nào**, và **trade-off**.

> **Đã build và test thật** (28/11/2026) bằng .NET SDK 11.0.100 trên Windows (máy gacon) và Linux (Vercel Sandbox): build **0 lỗi, 0 cảnh báo**; **23/23 integration test xanh** (`tests/`); smoke test gọi thật từng endpoint (`smoke.ps1`). Chạy: `build.cmd` (build + test + smoke), `run.cmd` (mở web ở http://localhost:5080/catalog).

---

## 1. Chạy thử

```bash
# Yêu cầu: .NET SDK 11.0.100+, CPU x86-64-v2 (bắt buộc từ .NET 11)
cd src/Net11Showcase
dotnet run                       # http://localhost:5080  (SQLite tự seed)
```

| Mở | Để xem |
|---|---|
| `http://localhost:5080/catalog` | CacheView, TempData flash |
| `http://localhost:5080/contact` | Client validation static SSR, CSRF tự động |
| `http://localhost:5080/openapi/v1.json` | OpenAPI 3.2: `anyOf`, `QUERY`, `deprecated`, SSE `itemSchema` |
| `requests.http` | 16 request test từng tính năng (VS / Rider / VS Code REST Client) |
| `scripts/hub-client.cs` | SignalR auth refresh + cancel invocation (file-based app) |

---

## 2. Bảng tổng hợp: tính năng → file → điểm hơn .NET 10

Xếp theo mức impact với web dev (cao → thấp).

| # | Tính năng .NET 11 | File | Hơn .NET 10 ở điểm nào | Impact |
|---|---|---|---|---|
| 1 | **Union types** (C# 15) + JSON/Minimal API/OpenAPI | `Domain/Model.cs`, `Features/ProductEndpoints.cs` | Result type có sẵn trong ngôn ngữ, switch exhaustive (CS8509), dùng được trong request/response JSON, OpenAPI sinh `anyOf` | Cao |
| 2 | **Async validation** | `Features/UserEndpoints.cs` | Rule cần DB/API chạy trong pipeline, không sync-over-async, không nhét vào handler | Cao |
| 3 | **CSRF tự động** (Fetch Metadata) | `Features/SecurityEndpoints.cs`, `Program.cs`, `Contact.razor` | Bỏ `AddAntiforgery`/`UseAntiforgery`, token, Data Protection key ring | Cao |
| 4 | **OpenAPI 3.2** (SSE, QUERY, `[Obsolete]`) | `ProductEndpoints.cs`, `OrderEndpoints.cs` | Tài liệu đúng cho SSE, QUERY, deprecated mà không cần transformer | Cao |
| 5 | **OpenTelemetry native** | `Program.cs` | Bỏ package `Instrumentation.AspNetCore`; span có semantic conventions sẵn | Cao |
| 6 | **EF Core 11**: bỏ JOIN thừa, `FullJoin`, `MaxByAsync`, `ExcludeForeignKeyFromMigrations` | `ProductEndpoints.cs`, `UserEndpoints.cs`, `AppDbContext.cs` | SQL gọn hơn (MS đo nhanh hơn 22–29%), LINQ có FULL JOIN | Cao |
| 7 | **Validation localization** + `[ValidatableType]` GA | `UserEndpoints.cs`, `Resources/` | Message đa ngôn ngữ built-in, bỏ `#pragma ASP0029` | TB–Cao |
| 8 | **SignalR auth refresh + cancel invocation** | `Hubs/OrderHub.cs`, `Program.cs`, `scripts/hub-client.cs` | Không bị ngắt kết nối khi token hết hạn; huỷ được invoke thường | TB–Cao |
| 9 | **Blazor**: `CacheView`, TempData, client validation static SSR | `Components/Pages/*.razor` | Cache một phần trang; PRG flash message; validate không cần round-trip | TB–Cao |
| 10 | **Closed hierarchy** + STJ suy luận `$type` | `Domain/Model.cs`, `OrderEndpoints.cs` | Không còn liệt kê `[JsonDerivedType]` cho từng type | TB |
| 11 | **Endpoint filter chạy khi binding lỗi** | `Infrastructure/WebExtensions.cs` | Chuẩn hoá body lỗi 400 ở một chỗ | TB |
| 12 | **`[ShortCircuit]` attribute** | `SecurityEndpoints.cs` | Health probe bỏ qua toàn bộ middleware; dùng được cho cả MVC | TB |
| 13 | **Zstandard** compression/decompression | `Program.cs` | Có sẵn provider zstd | TB |
| 14 | **JSON Lines** streaming | `OrderEndpoints.cs` | Export lớn mà RAM phẳng, chuẩn JSONL | TB |
| 15 | **Runtime Async** (opt-in) | `Net11Showcase.csproj` | Giảm allocation async, stack trace gọn | TB (tự có một phần) |
| 16 | **Rate limiter**: `Retry-After` chính xác; ConcurrencyLimiter cũ bị xoá | `Program.cs` | Client back-off đúng | Thấp–TB |
| 17 | **Collection expression `with(...)`**, **extension indexer**, **labeled break** | nhiều file, `scripts/common.cs` | Ít boilerplate | Thấp |
| 18 | **SDK**: `#:include`, `dotnet run -e` | `scripts/` | Script nhiều file không cần `.csproj` | Thấp (DX) |

---

## 3. Thuyết minh chi tiết

### 3.1 Union types — `public union ProductLookup(ProductDto, ProductNotFound, ProductArchived);`

**Vấn đề ở .NET 10.** Service muốn trả "thành công / không thấy / đã ngừng bán" thì có 3 cách, cách nào cũng có nhược điểm:
- `abstract record` + kế thừa: hierarchy mở nên `switch` bắt buộc có `_ => 500`. Thêm case mới mà quên xử lý thì compiler không báo, và lỗi chỉ lộ ra ở production.
- Thư viện OneOf: thêm dependency, STJ/OpenAPI không hiểu nên phải viết converter.
- Ném exception để điều khiển luồng: chậm và khó đọc.

**.NET 11.**
```csharp
ProductLookup r = await svc.FindAsync(id, ct);   // implicit conversion từ mỗi case
return r switch
{
    ProductDto p      => Results.Ok(p),
    ProductNotFound n => Results.NotFound(new { n.Id }),
    ProductArchived a => Results.Problem(statusCode: 410),
};                                               // không cần `_ =>`
```
- Endpoint `/raw` trả thẳng union. STJ ghi giá trị của case đang active, OpenAPI sinh `anyOf`, nên client generator (Kiota/NSwag) sinh đúng kiểu.
- `AddToCartRequest(ProductRef Product, ...)` với `union ProductRef(int, string)`: client gửi `2` hoặc `"LP-001"` đều được.

**Trade-off.** Union chỉ bind được từ JSON body (route/query/form thì không). Nếu các case có cùng shape JSON (đều là object) thì phải dùng `[JsonUnion]` classifier mới deserialize được. Value type bị boxing. SignalR chỉ hỗ trợ union với JSON protocol.

### 3.2 Async validation — `UniqueEmailAttribute : AsyncValidationAttribute`

**.NET 10.** Kiểm tra email trùng phải viết trong handler:
```csharp
if (await users.EmailExistsAsync(req.Email, ct))
    return Results.ValidationProblem(new() { ["Email"] = ["..."] });
```
Kết quả là logic validate bị chia ra hai nơi: attribute lo các rule sync, handler lo các rule async, và format lỗi có thể lệch nhau. Nếu cố đưa vào attribute thì phải `.Result`, dẫn tới nguy cơ thread-pool starvation khi tải cao.

**.NET 11.** `IsValidAsync(value, context, cancellationToken)` chạy trong `AddValidation()` trước khi vào handler, trả 400 `ValidationProblem` với cùng format như các lỗi `[Required]`. Handler chỉ còn nghiệp vụ.

**Trade-off (quan trọng).** Các validator async có thể chạy **song song**. Vì vậy trong project này `UniqueEmailAttribute` tạo `DbContext` riêng qua `IDbContextFactory`. Inject `AppDbContext` scoped vào đó sẽ gặp lỗi *"A second operation was started on this context"*. Phần override `IsValid` sync phải throw để attribute không bị bỏ qua âm thầm.

### 3.3 CSRF tự động

**.NET 10.** Phải có `AddAntiforgery()` + `UseAntiforgery()`, form phải render token, SPA phải gọi endpoint lấy token rồi gắn vào header. Khi chạy nhiều pod thì Data Protection key ring phải dùng chung (Redis/Blob), nếu không sẽ gặp lỗi *"antiforgery token could not be decrypted"* lúc có lúc không.

**.NET 11.** Middleware được gắn sẵn và đọc header `Sec-Fetch-Site` (fallback sang `Origin`) do trình duyệt tự gửi. Không cần token, không cần state, scale ngang thoải mái. Project này **không gọi `UseAntiforgery()`** mà form Blazor `/contact` và `/forms/newsletter` vẫn được bảo vệ. Request #13 và #14 trong `requests.http` cho thấy cùng một request: `same-origin` trả 200, còn `cross-site` trả 400.

**Trade-off / breaking.**
- Cross-origin form post giờ trả 400. Cần rà lại OIDC `form_post`, webhook form-encoded (ví dụ VNPay/MoMo IPN), IdentityServer/Duende, và front-channel logout.
- Với webhook thì `DisableAntiforgery()` có chủ đích và xác thực bằng HMAC.
- Với trình duyệt quá cũ, hoặc khi compliance bắt buộc dùng token, có thể chạy song song cả hai cơ chế.

### 3.4 OpenAPI 3.2

| Trường hợp | .NET 10 (3.1) | .NET 11 (3.2) |
|---|---|---|
| SSE `/api/orders/events` | `text/event-stream: string` | `itemSchema` = `OrderEvent` |
| `QUERY /api/products/search` | Không có operation QUERY | Operation hợp lệ |
| `[Obsolete]` `/legacy/{id}` | Phải tự viết transformer | `deprecated: true` tự động |
| Union response | `object`/`{}` | `anyOf` |

**Trade-off.** Gateway (Azure APIM, Kong) và client generator cũ có thể chưa đọc được 3.2. Khi đó pin lại bằng `o.OpenApiVersion = OpenApiSpecVersion.OpenApi3_1`. Các transformer tự viết cho Microsoft.OpenApi 2.x phải sửa sang 3.x.

### 3.5 OpenTelemetry native

```csharp
// .NET 10
.WithTracing(t => t.AddAspNetCoreInstrumentation().AddOtlpExporter());
// .NET 11
.WithTracing(t => t.AddSource("Microsoft.AspNetCore").AddOtlpExporter());
```
Bớt được một package phải theo dõi version. Các attribute `http.route`, `http.response.status_code`… đã chuẩn semantic conventions ngay từ framework. Khi nâng cấp, cần kiểm tra tag bị trùng nếu vẫn giữ package cũ, và các dashboard đang query theo `http.route`.

### 3.6 EF Core 11

| API | .NET 10 | .NET 11 |
|---|---|---|
| `Include(to-one) + Include(collection) + AsSplitQuery()` | Query con vẫn `INNER JOIN` bảng to-one và `ORDER BY` thêm khoá thừa | Bỏ cả hai. MS đo nhanh hơn 29% (split) và 22% (single) |
| `FullJoin(...)` | `LeftJoin` + `RightJoin` + `Union`, hoặc raw SQL | Dịch thành `FULL JOIN` (`/api/users/reconciliation`) |
| `MaxByAsync(p => p.Reviews.Count())` | `OrderByDescending().FirstOrDefaultAsync()` | Một lời gọi |
| `ExcludeForeignKeyFromMigrations()` | Sửa tay migration | Giữ quan hệ trong model nhưng không tạo FK trong DB |

Bật log `Microsoft.EntityFrameworkCore.Database.Command` (đã bật sẵn trong `appsettings.Development.json`) để xem SQL. **Lưu ý:** EF Core 11 **bắt buộc** runtime .NET 11.

### 3.7 SignalR auth refresh + cancel

**.NET 10.** Token 10 phút mà bật `CloseOnAuthenticationExpiration` thì cứ 10 phút client lại bị ngắt, reconnect, mất group và mất message đang gửi. Nếu không bật thì kết nối sống tiếp với token đã bị thu hồi.

**.NET 11.** Bật cả `CloseOnAuthenticationExpiration` lẫn `EnableAuthenticationRefresh`: client refresh token trên chính kết nối đang mở, còn `OnAuthenticationRefresh` chặn trường hợp "đổi người" giữa chừng. Ngoài ra, `cts.Cancel()` phía client giờ **dừng được hub method `BuildReport` trên server**. Ở .NET 10, server vẫn chạy cho tới hết.

### 3.8 Blazor static SSR

- **`<CacheView VaryByQuery="category">`**: cache markup của `ProductList`. Khi cache hit thì component không khởi tạo và không query DB, trong khi flash message ngoài CacheView vẫn động. `OutputCache` của .NET 10 chỉ cache được cả trang. **Không** đặt nội dung theo từng user bên trong CacheView.
- **`[SupplyParameterFromTempData]`**: `/contact` gán flash message rồi redirect, `/catalog` đọc ra (pattern PRG). Ở .NET 10 phải truyền qua query string hoặc tự xử lý cookie.
- **Client validation**: chỉ cần `<DataAnnotationsValidator />` là trình duyệt validate trước khi submit, không mất một vòng round-trip.

### 3.9 Các tính năng nhỏ nhưng dùng hằng ngày

- **Closed hierarchy** (`closed record OrderEvent`): `[JsonPolymorphic(InferClosedTypePolymorphism = true)]` tự sinh `$type`. Ở .NET 10, quên một `[JsonDerivedType]` là mất field khi serialize.
- **Endpoint filter khi binding lỗi** (`StandardBadRequestFilter`): JSON hỏng vẫn trả ProblemDetails có `errorCode`, `traceId`, `tenant`. Ở .NET 10 filter không được gọi trong trường hợp này.
- **`[ShortCircuit]`**: `/health` bỏ qua auth/CORS/CSRF/rate limit.
- **Zstandard**: `Accept-Encoding: zstd`. Luôn có thêm `Vary: Accept-Encoding`, cần kiểm tra CDN.
- **JSON Lines**: `/api/orders/export.jsonl` stream thẳng từ `AsAsyncEnumerable()`.
- **Rate limiter**: dùng `AddConcurrencyLimiter` vì middleware ConcurrencyLimiter cũ **đã bị xoá**.
- **C# 15**: `[with(StringComparer.OrdinalIgnoreCase), ..tags]`, `Request.Headers[HeaderKey.TenantId]` (extension indexer), `break outer;`.
- **SDK**: `scripts/hub-client.cs` dùng `#:package` + `#:include common.cs`, chạy bằng `dotnet run hub-client.cs -e TOKEN=...`.

---

## 4. Cố ý KHÔNG đưa vào (còn experimental trong .NET 11)

| Tính năng | Lý do |
|---|---|
| EF Core `VectorSearch()` / vector index | Experimental cả phía SQL Server lẫn EF API |
| Blazor AI components | Package prerelease |
| Device Bound Session Credentials | Experimental, cần trình duyệt hỗ trợ |
| Blazor auto-pause circuit | Cần Interactive Server, package opt-in riêng; app này dùng static SSR |
| C# memory safety | Cần `LangVersion=preview` |

---

## 5. Breaking changes đã gặp hoặc cần lưu ý trong project này

1. **CPU x86-64-v2** là bắt buộc. Kiểm tra VM và build agent cũ.
2. **decimal ↔ double làm tròn đúng**: project dùng `HaveConversion<double>()` cho SQLite. Với code tiền tệ thật, **không** convert qua double.
3. **CSRF**: cross-origin form post trả 400 (đã minh hoạ).
4. **OpenAPI 3.2 + Microsoft.OpenApi 3.x**: transformer cũ phải sửa.
5. **ConcurrencyLimiter middleware bị xoá**: đã chuyển sang `AddRateLimiter`.
6. **Kestrel strict HTTP**: HTTP/2/3 reject các header `Connection`/`Keep-Alive`/`Transfer-Encoding`… Kiểm tra proxy phía trước.
7. **Response compression luôn có `Vary`**: kiểm tra cache hit ratio của CDN.
8. **Passkey**: `PasskeySignInAsync` giờ kiểm tra lockout/confirm email (không dùng trong demo, nhưng cần nhớ khi nâng cấp).

---

## 6. Có nên lên .NET 11 không?

.NET 11 là STS nhưng **hết hỗ trợ cùng ngày với .NET 10 LTS (14/11/2028)**, nên lên .NET 11 không làm mất thời gian được hỗ trợ. Cái giá là thêm một lần xử lý breaking changes trước khi lên .NET 12 LTS (11/2027).

- **Nên lên:** dự án mới; API có nhiều kiểu "Result"; nhiều validation cần I/O; SPA hoặc Blazor SSR đang vất vả với antiforgery token; app SignalR dùng JWT ngắn hạn.
- **Ở lại .NET 10:** API contract có nhiều consumer bên ngoài phụ thuộc OpenAPI 3.1, hạ tầng CPU cũ, SQL Server ≤ 2019 chưa sẵn sàng kiểm tra lại.

---

## 7. Những gì chạy thật mới phát hiện (đã sửa)

| Vấn đề | Nguyên nhân thật | Cách sửa |
|---|---|---|
| `POST /cart` với `"product":"LP-001"` trả 400 | Minimal API dùng `JsonSerializerDefaults.Web` (`AllowReadingFromString`) nên case `int` cũng nhận chuỗi; STJ báo *"JSON value type 'String' is ambiguous for union type ProductRef"*. `[JsonNumberHandling(Strict)]` trên property không có tác dụng với union | `ConfigureHttpJsonOptions(o => o.SerializerOptions.NumberHandling = Strict)` (trade-off: client gửi số dạng chuỗi sẽ bị 400) |
| Message validation ra key (`"Length"`, `"EmailTaken"`) | `ResourcesPath="Resources"` làm base name thành `...Resources.Resources.ValidationMessages` | Bỏ `ResourcesPath`; `AddValidation(o => o.LocalizerProvider = (_, f) => f.Create(typeof(ValidationMessages)))`; attribute async tự localize bằng `IStringLocalizer<ValidationMessages>` |
| `QUERY /search` với tag `"ULTRABOOK"` trả rỗng | `HashSet` không phân biệt hoa thường chỉ tác động in-memory, SQL vẫn so sánh phân biệt | Chuẩn hoá tag về lowercase trước khi đưa xuống DB |
| Export `.jsonl` không được nén zstd | `application/jsonl` không có trong MIME mặc định của response compression | `o.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(["application/jsonl"])` |
| Endpoint filter không bắt lỗi **JSON body** hỏng | Trên 11.0.0, filter chạy khi binding **query/route** lỗi (`?page=abc`), còn JSON body hỏng thì framework trả 400 trước khi filter chạy | Ghi rõ phạm vi; test `Query_binding_error_goes_through_endpoint_filter` |
| Form `/contact` submit không nhận dữ liệu | Tên field post (`Model.Name`) phải khớp tên property `[SupplyParameterFromForm]` | Property bind form đặt tên `Model`, khởi tạo trong `OnInitialized` (tránh BL0008) |
| Windows: `An Application Control policy has blocked this file` | Smart App Control chặn DLL tự build không ký | Tắt SAC (quyết định của chủ máy) |

### Đã xác nhận đúng như tài liệu
OpenAPI ra `3.2.0`, có operation `query`, `deprecated: true` cho `[Obsolete]`, union `ProductLookup` → `anyOf`, SSE có `itemSchema` + `$type` discriminator; CSRF: cùng request `same-origin` → 200, `cross-site` → 400, webhook `DisableAntiforgery` → 200; zstd `Content-Encoding: zstd`; `CacheView` giữ nguyên giờ render khi F5; TempData flash sau PRG; EF Core 11 `FullJoin`, `MaxByAsync` dịch được trên SQLite.

Sources: tài liệu Microsoft Learn "What's new in ASP.NET Core 11 / .NET 11 / C# 15 / EF Core 11", "Breaking changes in .NET 11", và blog *Announcing .NET 11* (devblogs.microsoft.com).

## 8. Trang /net10 và /net8

Hai trang so sánh theo tình huống, mỗi thẻ có nút gọi endpoint thật trong chính app này.

| Trang | So sánh | Endpoint | Mã nguồn |
|---|---|---|---|
| `/net10` | .NET 10 với .NET 8 (gồm .NET 9) | `/api/net10/*` | `Features/Net10Endpoints.cs` |
| `/net8` | .NET 8 với .NET 6 (gồm .NET 7) | `/api/net8/*` | `Features/Net8Endpoints.cs` |

- Dữ liệu riêng: `Data/LabDbContext.cs`, file SQLite trong thư mục temp, tạo lại mỗi lần app khởi động.
- Component dùng chung: `Components/Shared/` (`VersionPage`, `ScenarioCard`, `RevenueReport`).
- `Program.cs` thêm `UseExceptionHandler`, `UseRequestTimeouts`, `UseOutputCache` cho toàn app.
- Chưa có test tự động cho các endpoint mới; đã kiểm bằng cách gọi từng endpoint trên bản deploy.
