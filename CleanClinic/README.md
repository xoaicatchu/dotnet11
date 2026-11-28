# CleanClinic

Mẫu Clean Architecture + CQRS trên .NET 11. Nghiệp vụ: đặt, dời, huỷ, check-in lịch khám.

## Cấu trúc

```
src/
  CleanClinic.Domain          Không phụ thuộc gì. Aggregate, value object, domain event, Result/Error, interface repository.
  CleanClinic.Application     Chỉ biết Domain. Command, query, handler, validator, pipeline, interface ra hạ tầng.
  CleanClinic.Infrastructure  Chỉ biết Application. EF Core + SQLite, repository, read model, phát domain event.
  CleanClinic.Api             Composition root. Minimal API, đổi Result thành HTTP, trang demo.
tests/
  CleanClinic.Tests           Domain, handler (repository giả), luật phụ thuộc giữa các lớp, API thật trên SQLite.
```

Phụ thuộc chỉ đi vào trong: `Api -> Infrastructure -> Application -> Domain`. `ArchitectureTests` kiểm điều này, thêm tham chiếu sai là test đỏ.

## CQRS ở đây nghĩa là gì

| | Command | Query |
|---|---|---|
| Ví dụ | `ScheduleAppointmentCommand` | `GetDoctorScheduleQuery` |
| Đường đi | handler -> repository -> aggregate -> Unit of Work | handler -> `IClinicReadModel` -> DTO |
| Dữ liệu | tải aggregate, có tracking | join thẳng ra DTO, không tracking |
| Lưu | `UnitOfWorkBehavior` lưu một lần khi thành công | không lưu |

Một database, hai mô hình đọc/ghi tách ở mức code. Chưa tách database đọc riêng.

## Pipeline của mỗi request

`LoggingBehavior -> ValidationBehavior -> UnitOfWorkBehavior -> Handler`

- Validator chỉ kiểm hình thức (rỗng, quá dài). Luật nghiệp vụ nằm trong `Appointment`, `TimeSlot`, `PhoneNumber`.
- Lỗi nghiệp vụ trả bằng `Result`, không ném exception. `Endpoints.ToProblem` đổi `ErrorType` thành 400/404/409/422.
- Domain event phát sau khi commit; `ReminderOn*` xếp nhắc lịch mà handler đặt lịch không biết.

## Các quyết định và cái giá

| Quyết định | Được | Mất |
|---|---|---|
| Mediator tự viết (`Pipeline.cs`) thay MediatR | Không dính giấy phép thương mại của MediatR, khoảng 30 dòng | Không có notification, stream như MediatR |
| Application không tham chiếu EF Core | Đổi ORM hoặc DB không đụng nghiệp vụ, test handler không cần DB | Thêm lớp repository và read model |
| Domain event phát sau commit, trong process | Đơn giản | App chết giữa commit và phát event thì mất event. Cần chắc chắn thì thêm outbox |
| Nhắc lịch giữ trong RAM | Gọn để minh hoạ | Mất khi restart |
| Kiểm trùng khung giờ ở handler + index unique | Báo lỗi đẹp ở trường hợp thường, DB chặn trường hợp đua nhau | Trường hợp đua trả 409 chung chung |
| Command record dùng luôn làm body HTTP | Ít lớp trung gian | Đổi command là đổi API contract |

## Đăng nhập, phân quyền, thông báo tức thời

| Ai | Làm được gì |
|---|---|
| Không đăng nhập (bệnh nhân) | Xem giờ trống/kín (không thấy tên ai), tự đặt lịch |
| Bác sĩ | Xem lịch đã đặt của chính mình, nhận thông báo lịch mới của mình |
| Quản trị viên | Xem lịch mọi bác sĩ, check-in, huỷ, dời, nhận mọi thông báo |

- Đăng nhập: `AuthenticateQuery` kiểm mật khẩu (PBKDF2-SHA256, salt riêng). Api phát JWT đặt trong cookie HttpOnly, hạn 8 giờ.
- Khoá ký JWT: cấu hình `Auth:SigningKey` (biến môi trường `Auth__SigningKey`). Để trống thì app tự sinh khoá ngẫu nhiên, ai cũng phải đăng nhập lại sau mỗi lần khởi động.
- "Bác sĩ chỉ thấy lịch của mình" nằm trong `GetAppointmentsHandler` qua `ICurrentUser`, không nằm ở giao diện.
- Thông báo: `AppointmentScheduled` -> `NotifyOnScheduled` -> `INotificationPublisher` -> kết nối SSE `/api/notifications/stream` đang mở của bác sĩ đó.
- Tài khoản mẫu: `admin`, `bs.minh`, `bs.huong`, `bs.quang`, mật khẩu ở `Demo:Password` trong `appsettings.json`. Trang đăng nhập hiện sẵn khi `Demo:ShowAccounts` bật.

| Quyết định | Được | Mất |
|---|---|---|
| SSE thay SignalR | Một chiều là đủ, không cần thư viện phía client, tự nối lại | Không gửi ngược lên qua cùng kết nối |
| Hub thông báo trong RAM | Không cần Redis | Chạy nhiều instance thì người đặt và bác sĩ có thể rơi vào hai instance khác nhau, mất thông báo. Khi đó cần Redis pub/sub |
| JWT trong cookie thay session | Instance nào cũng kiểm được | Không thu hồi được token trước hạn nếu không thêm danh sách chặn |
| Bệnh nhân đặt lịch không cần đăng nhập | Đúng thực tế đặt lịch online | Cần thêm chống spam (captcha, giới hạn theo số điện thoại) trước khi mở công khai |

## Chạy

```
dotnet test
dotnet run --project src/CleanClinic.Api
```

`Dockerfile.vercel` chạy `dotnet test` trước `dotnet publish`: test đỏ thì không deploy được.
