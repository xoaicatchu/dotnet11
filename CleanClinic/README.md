# CleanClinic

Mẫu Clean Architecture + CQRS trên .NET 11. Nghiệp vụ: đặt, dời, huỷ, check-in lịch khám.

## Nhìn bằng biểu đồ

### 1. Bốn lớp, mũi tên là "phụ thuộc vào"

```mermaid
flowchart TD
    Api["<b>Api</b><br/>Controller, kiểm quyền, HTTP"]
    App["<b>Application</b><br/>Command, query, handler MediatR"]
    Dom["<b>Domain</b><br/>Luật nghiệp vụ đặt lịch"]
    Inf["<b>Infrastructure</b><br/>EF Core, SQLite, SSE"]
    Api --> App
    Api --> Inf
    Inf --> App
    App --> Dom
```

`Domain` không biết ai. Đổi database hay đổi giao diện không đụng tới luật nghiệp vụ.

### 2. Một lần bấm "Đặt lịch" đi qua đâu

```mermaid
sequenceDiagram
    autonumber
    actor BN as Bệnh nhân
    participant C as AppointmentsController
    participant M as MediatR pipeline
    participant H as ScheduleAppointmentHandler
    participant D as Domain (Appointment)
    participant DB as SQLite
    participant N as Notification hub
    actor BS as Bác sĩ (staff.html)

    BS-)N: mở kết nối SSE, chờ sẵn
    BN->>C: POST /api/appointments
    C->>M: Send(ScheduleAppointmentCommand)
    M->>M: ghi log, FluentValidation
    alt dữ liệu sai
        M-->>C: Result lỗi Validation
        C-->>BN: 400 kèm lỗi từng trường
    else dữ liệu đúng
        M->>H: Handle
        H->>D: TimeSlot.Create, Appointment.Schedule
        alt trùng giờ hoặc sai luật
            H-->>C: Result lỗi
            C-->>BN: 409 hoặc 422
        else hợp lệ
            H-->>M: Result thành công
            M->>DB: SaveChanges (một lần)
            M->>N: phát AppointmentScheduled
            N-)BS: đẩy thông báo "Lịch mới"
            C-->>BN: 201 Created
        end
    end
```

### 3. Command và query đi hai đường khác nhau

```mermaid
flowchart LR
    Ctl["Controller"] --> Med["MediatR"]
    Med -->|"Command: đặt, dời, huỷ"| CH["Command handler"]
    Med -->|"Query: xem lịch"| QH["Query handler"]
    CH --> Repo["Repository<br/>tải aggregate"]
    Repo --> Agg["Appointment<br/>kiểm luật"]
    Agg --> UoW["Unit of Work<br/>lưu một lần"]
    QH --> RM["Read model<br/>join thẳng ra DTO"]
    UoW --> DB[("SQLite")]
    RM --> DB
```

### 4. Vai trò nào có quyền gì

```mermaid
flowchart LR
    Admin(["Quản trị viên"])
    Doctor(["Bác sĩ"])
    P1["appointments.manage<br/>huỷ, dời, check-in"]
    P2["reminders.read<br/>xem nhắc lịch"]
    P3["appointments.read<br/>xem lịch đã đặt"]
    P4["notifications.receive<br/>nhận thông báo tức thời"]
    Admin --> P1
    Admin --> P2
    Admin --> P3
    Admin --> P4
    Doctor -.->|"chỉ của mình"| P3
    Doctor -.->|"chỉ của mình"| P4
```

### 5. Vòng đời một lịch hẹn

```mermaid
stateDiagram-v2
    [*] --> Scheduled: đặt lịch
    Scheduled --> Scheduled: dời lịch
    Scheduled --> CheckedIn: check-in (từ 30 phút trước giờ khám)
    Scheduled --> Cancelled: huỷ (trước giờ khám ít nhất 2 giờ)
    CheckedIn --> [*]
    Cancelled --> [*]
```

## Cấu trúc

```
src/
  CleanClinic.Domain          Không phụ thuộc gì. Aggregate, value object, domain event, Result/Error, interface repository.
  CleanClinic.Application     Chỉ biết Domain. Command, query, handler, validator, pipeline, interface ra hạ tầng.
  CleanClinic.Infrastructure  Chỉ biết Application. EF Core + SQLite, repository, read model, phát domain event.
  CleanClinic.Api             Composition root. Controller, RBAC theo quyền, đổi Result thành HTTP, trang demo.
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

`Controller -> MediatR ISender.Send -> LoggingBehavior -> ValidationBehavior -> UnitOfWorkBehavior -> Handler`

- Mọi command/query là request của MediatR; ba behavior là `IPipelineBehavior` của MediatR.
- Validator viết bằng FluentValidation, chỉ kiểm hình thức (rỗng, quá dài). Luật nghiệp vụ nằm trong `Appointment`, `TimeSlot`, `PhoneNumber`.
- Lỗi nghiệp vụ trả bằng `Result`, không ném exception. `ApiController.ToProblem` đổi `ErrorType` thành 400/404/409/422.
- Domain event phát sau khi commit dưới dạng `DomainEventNotification<T>` qua `IPublisher` của MediatR; `ReminderOn*`, `NotifyOn*` là `INotificationHandler`.

## RBAC trên từng API

Mỗi action khai báo quyền nó đòi; `Application/Accounts/Permissions.cs` giữ bảng vai trò -> quyền.

| API | Khai báo | Quản trị viên | Bác sĩ |
|---|---|---|---|
| `GET /api/doctors`, `GET /api/doctors/{id}/schedule`, `POST /api/appointments` | `[AllowAnonymous]` | có | có |
| `POST /api/auth/login`, `/logout`, `GET /api/auth/demo-accounts` | `[AllowAnonymous]` | có | có |
| `GET /api/auth/me` | `[Authorize]` | có | có |
| `GET /api/appointments` | `[HasPermission(appointments.read)]` | mọi bác sĩ | chỉ lịch của mình |
| `GET /api/notifications/stream` | `[HasPermission(notifications.receive)]` | mọi thông báo | chỉ của mình |
| `GET /api/appointments/{id}`, `POST .../reschedule`, `.../cancel`, `.../check-in` | `[HasPermission(appointments.manage)]` | có | 403 |
| `GET /api/reminders` | `[HasPermission(reminders.read)]` | có | 403 |

Test `Every_controller_action_declares_who_may_call_it` làm build đỏ nếu có action nào quên khai báo.

## Các quyết định và cái giá

| Quyết định | Được | Mất |
|---|---|---|
| MediatR 12.5.0 (bản Apache-2.0 cuối) | Chuẩn quen thuộc, không cần license key | Không còn bản vá mới. Lên 13+ phải mua hoặc xin license key của Lucky Penny Software |
| Application không tham chiếu EF Core | Đổi ORM hoặc DB không đụng nghiệp vụ, test handler không cần DB | Thêm lớp repository và read model |
| Domain event phát sau commit, trong process | Đơn giản | App chết giữa commit và phát event thì mất event. Cần chắc chắn thì thêm outbox |
| Nhắc lịch giữ trong RAM | Gọn để minh hoạ | Mất khi restart |
| Kiểm trùng khung giờ ở handler + index unique | Báo lỗi đẹp ở trường hợp thường, DB chặn trường hợp đua nhau | Trường hợp đua trả 409 chung chung |
| Request DTO riêng ở Api, map sang command | Đổi command không đổi API contract | Thêm một record cho mỗi API có body |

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
