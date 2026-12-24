# Shop Microservices V2 — .NET 10 & Clean Architecture

Bản nâng cấp của dự án ShopMicroservices: giữ nghiệp vụ sản phẩm và đơn hàng, tách các lớp thành project độc lập, bổ sung Identity (JWT), RabbitMQ và Redis. Có thêm Notifications để chứng minh luồng publish/consume thực tế, không phải gửi email thật.

## 1. Kiến trúc

```mermaid
flowchart LR
  Client --> Gateway[YARP Gateway :8080]
  Gateway --> Identity[Identity API]
  Gateway --> Catalog[Catalog API]
  Gateway --> Ordering[Ordering API]
  Gateway --> Notifications[Notifications API]
  Identity --> IdentityDB[(Identity DB)]
  Catalog --> CatalogDB[(Catalog DB)]
  Catalog --> Redis[(Redis cache)]
  Ordering -->|fresh HTTP read| Catalog
  Ordering --> OrderDB[(Ordering DB + Outbox)]
  OrderDB --> Dispatcher[Outbox Dispatcher]
  Dispatcher -->|publisher confirm| MQ[RabbitMQ topic exchange]
  MQ -->|manual ACK| Notifications
  Notifications --> NotifyDB[(Notifications DB)]
```

Mỗi service sở hữu database, không dùng chung DbContext hoặc entity liên service. Identity giữ **private key** RSA; Gateway và các API chỉ cần **public key** để xác minh token. Các service độc lập có thể triển khai riêng.

### Cấu trúc Clean Architecture (4 assembly/service)

```text
src/
├── BuildingBlocks/
│   ├── Shop.Contracts/      # integration events versioned; không có EF
│   ├── Shop.Security/       # JWT validation/policy
│   └── Shop.Messaging/      # RabbitMQ topology
├── Gateway/Gateway.Api/
└── Services/
    ├── Catalog/
    │   ├── Catalog.Domain/
    │   ├── Catalog.Application/
    │   ├── Catalog.Infrastructure/
    │   └── Catalog.Api/
    ├── Ordering/           # Domain/Application/Infrastructure/Api
    ├── Identity/           # Domain/Application/Infrastructure/Api
    └── Notifications/      # Domain/Application/Infrastructure/Api
tests/Shop.Tests/
tools/DevSetup/
scripts/
compose.yaml
ShopMicroservices.sln
```

**Dependency rule:** Domain không phụ thuộc framework hoặc project khác; Application chỉ tham chiếu Domain (và event contract thuần nếu cần); Infrastructure hiện thực các interface của Application (EF Core, Redis, JWT, HTTP, RabbitMQ); Api là adapter HTTP và composition root. Không service nào tham chiếu project nghiệp vụ của service khác.

## 2. Công nghệ và chức năng

| Thành phần | Chức năng |
|---|---|
| Identity | Đăng ký Customer, đăng nhập, profile, JWT RS256 (15 phút), password hashing chuẩn PasswordHasher của ASP.NET Core Identity |
| Catalog | CRUD sản phẩm; chỉ Admin được ghi; Redis cache-aside đọc theo ID, TTL 60 giây, invalidate sau PUT/DELETE |
| Ordering | Đọc giá mới từ Catalog, tạo/hủy đơn của đúng Customer, lưu snapshot và Outbox atomically |
| Notifications | Consume hai event đặt/hủy đơn, lưu thông báo vào DB riêng, chống trùng EventId, đọc thông báo của đúng Customer |
| Gateway | YARP route, xác minh JWT, policy Admin/Customer; API nội bộ cũng xác minh token độc lập |
| Database | PostgreSQL riêng mỗi service trong Compose, SQLite khi chạy native |
| RabbitMQ | Topic exchange, durable queue, persistent message, confirm, manual ACK, retry, DLQ |
| Redis | IDistributedCache (StackExchange.Redis), không lưu JWT hay password |

## 3. Chạy FULL STACK bằng Docker Compose

Yêu cầu .NET 10 SDK (để tạo cấu hình dev bằng tool có sẵn), Docker Engine + Compose v2 hoạt động, kết nối registry/NuGet.

Mở PowerShell tại thư mục solution:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/init-dev.ps1
docker compose config --quiet
docker compose up --build -d
docker compose ps
```

Script sinh RSA 3072-bit và mật khẩu ngẫu nhiên vào **.env**. Không tự động ghi đè file .env hiện có. Đừng commit hoặc chia sẻ file này. Không có secret thật trong source. Không copy .env.example thành .env vì file đó chỉ mô tả biến. Identity sử dụng cặp khóa đã tạo và seed Admin khi DB khởi tạo.

```powershell
Invoke-RestMethod http://localhost:8080/health/ready
Invoke-RestMethod http://localhost:8080/api/catalog/products
docker compose logs -f
```

| Dịch vụ | Địa chỉ |
|---|---|
| Gateway | http://localhost:8080 |
| RabbitMQ Management | http://localhost:15672 |
| RabbitMQ user | shop |
| RabbitMQ password | RABBIT_PASSWORD trong .env |
| Admin email | ADMIN_EMAIL trong .env |
| Admin password | ADMIN_PASSWORD trong .env |

Chỉ Gateway và trang quản trị RabbitMQ bind ra localhost. PostgreSQL, các API, RabbitMQ AMQP và Redis không publish cổng host. Đổi GATEWAY_PORT trong .env nếu cần, và điều chỉnh URL test.

```powershell
docker compose down
```

Giữ DB và RabbitMQ volumes. Chỉ dùng `docker compose down -v` khi chủ động muốn xóa toàn bộ dữ liệu demo V2 (kể cả account/admin). Đừng xóa .env nếu muốn giữ khóa và mật khẩu hiện tại.

## 4. Chạy trên Windows, KHÔNG cần Docker/WSL

Cài [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), tại thư mục solution:

```powershell
dotnet restore ShopMicroservices.sln
dotnet build ShopMicroservices.sln
dotnet test ShopMicroservices.sln
powershell -ExecutionPolicy Bypass -File scripts/init-dev.ps1
```

Mở 5 terminal và chạy mỗi dòng tại một terminal, theo thứ tự:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/run-local.ps1 -Service Identity
powershell -ExecutionPolicy Bypass -File scripts/run-local.ps1 -Service Catalog
powershell -ExecutionPolicy Bypass -File scripts/run-local.ps1 -Service Ordering
powershell -ExecutionPolicy Bypass -File scripts/run-local.ps1 -Service Notifications
powershell -ExecutionPolicy Bypass -File scripts/run-local.ps1 -Service Gateway
```

| Gateway | Catalog | Ordering | Identity | Notifications |
|---|---|---|---|---|
| 8080 | 5001 | 5002 | 5003 | 5004 |

Chế độ này dùng SQLite và distributed-memory cache thay Redis thật. RabbitMQ dispatcher/consumer tắt; Outbox vẫn lưu event nhưng Notifications **không** nhận event. Đây là fallback phát triển, không phải full stack. Nếu bạn có RabbitMQ/Redis độc lập, bật lại bằng tham số script tại terminal tương ứng:

```powershell
# Đặt biến kết nối theo instance riêng đã cài; tránh lưu mật khẩu thật trong history.
# $redisConnection = ...
# $rabbitUri = ...
powershell -ExecutionPolicy Bypass -File scripts/run-local.ps1 -Service Catalog -UseInfrastructure -RedisConnection $redisConnection
powershell -ExecutionPolicy Bypass -File scripts/run-local.ps1 -Service Ordering -UseInfrastructure -RabbitUri $rabbitUri
powershell -ExecutionPolicy Bypass -File scripts/run-local.ps1 -Service Notifications -UseInfrastructure -RabbitUri $rabbitUri
```

Dữ liệu V2 được tách biệt bản V1 (tên DB SQLite hậu tố -v2; Compose project shop-v2 và volume mới). Không tự động di chuyển DB cũ vì schema Ordering thay CustomerEmail bằng CustomerId và thêm Outbox. Dừng V1 để không conflict cổng.

## 5. API qua Gateway

| HTTP | Route | Quyền |
|---|---|---|
| POST | /api/identity/register | Public, chỉ tạo Customer |
| POST | /api/identity/login | Public, cấp JWT |
| GET | /api/identity/me | JWT |
| GET | /api/catalog/products | Public |
| GET | /api/catalog/products/{id} | Public, cache-aside; ?fresh=true bypass |
| POST | /api/catalog/products | Admin |
| PUT | /api/catalog/products/{id} | Admin |
| DELETE | /api/catalog/products/{id} | Admin |
| GET | /api/orders | Customer, chỉ của mình |
| GET | /api/orders/{id} | Customer, chỉ của mình |
| POST | /api/orders | Customer |
| POST | /api/orders/{id}/cancel | Customer, chỉ của mình |
| GET | /api/notifications | Customer, chỉ của mình |
| GET | /health/ready | Public, DB readiness của 4 API |
| GET | /openapi/{identity,catalog,ordering,notifications}.json | Public, các OpenAPI JSON riêng |

JWT không hợp lệ hoặc thiếu: HTTP 401; sai role: HTTP 403; xem đơn của tài khoản khác: HTTP 404. Token chứa sub (Account ID), role, email, iss, aud, exp, iat, jti. Service không lấy CustomerId hoặc giá từ request tạo đơn.

### Ví dụ PowerShell: đăng ký, đăng nhập, đặt đơn

```powershell
$base = "http://localhost:8080"
$cred = @{email="customer@example.com"; password="Dev-demo!123456789"} | ConvertTo-Json

Invoke-RestMethod -Method Post "$base/api/identity/register" -ContentType "application/json" -Body $cred
$login = Invoke-RestMethod -Method Post "$base/api/identity/login" -ContentType "application/json" -Body $cred
$headers = @{Authorization="Bearer $($login.accessToken)"}
Invoke-RestMethod "$base/api/identity/me" -Headers $headers

$orderBody = @{items=@(@{productId="11111111-1111-1111-1111-111111111111";quantity=2})} | ConvertTo-Json -Depth 4
$order = Invoke-RestMethod -Method Post "$base/api/orders" -Headers $headers -ContentType "application/json" -Body $orderBody
$order
Invoke-RestMethod "$base/api/notifications" -Headers $headers
Invoke-RestMethod -Method Post "$base/api/orders/$($order.id)/cancel" -Headers $headers
```

Notifications cập nhật bất đồng bộ, chờ vài giây rồi gọi lại. Đơn mẫu dùng ID bàn phím seed; tổng 1.780.000 VND nếu Catalog chưa sửa giá. File requests.http chứa đầy đủ request mẫu, kể cả đăng nhập Admin. Mật khẩu mẫu trong tài liệu chỉ dùng khi học local.

## 6. RabbitMQ, Outbox và Inbox

1. Ordering lấy giá trực tiếp từ Catalog (bypass cache), tính tổng trong domain.
2. Ghi Order + OutboxMessage trong cùng SaveChanges (transaction của EF Core).
3. BackgroundService đọc các outbox chưa publish, gửi event tới exchange shop.events (topic), routing key order.placed.v1 hoặc order.cancelled.v1. Queue notifications.orders.v1 được declare ở cả publisher và consumer.
4. Message persistent, mandatory, channel publisher confirms. Chỉ cập nhật PublishedUtc sau khi broker confirm.
5. Notifications nhận message, validate loại event, ghi Notification với EventId làm khóa chính. ACK sau commit hoặc nhận diện message trùng; message malformed được NACK không requeue vào notifications.orders.dead. Lỗi DB tạm thời requeue có delay.
6. GET /api/notifications trả các event thuộc sub của customer.

Đây là **at-least-once**, không phải exactly-once delivery. Consumer idempotent theo EventId. Nếu RabbitMQ lỗi trong lúc chạy, Outbox vẫn giữ event chưa publish và retry định kỳ; notification đến muộn. Dispatcher demo dành cho một replica; nhiều replica cần locking/claiming hoặc SKIP LOCKED và monitoring. Retry transient chưa có giới hạn tối đa, DLQ dành cho contract lỗi; production cần retry/backoff có giới hạn, alerts và replay policy. Outbox chưa có cleanup.

## 7. Redis cache-aside

- Cache theo key shop:catalog:product:v1:{guid dạng N}; TTL tuyệt đối 60 giây.
- GET theo ID: cache hit trả cache, miss truy vấn Catalog DB rồi ghi Redis.
- PUT/DELETE: ghi DB trước, xóa cache key tương ứng. GET list truy vấn DB.
- Nếu Redis không khả dụng, vẫn trả dữ liệu DB (cache best-effort). Race đọc/ghi hoặc invalidate thất bại có thể gây dữ liệu stale đến hết TTL.
- Ordering luôn gọi GET ...?fresh=true để lấy giá nguồn DB, không dùng cached price để đặt đơn. Catalog vẫn có thể đổi giá sau khi snapshot được lấy; đây không phải distributed transaction.

## 8. Kiểm thử

```powershell
dotnet test ShopMicroservices.sln
# Full stack:
powershell -ExecutionPolicy Bypass -File scripts/smoke-test.ps1 -ExpectEvents -CheckRedis
# Native fallback (không mong có RabbitMQ/Redis thực):
powershell -ExecutionPolicy Bypass -File scripts/smoke-test.ps1
```

Unit/integration test dự kiến kiểm tra domain, HTTP client contract, password hashing, chữ ký JWT, cache policy, EF SQLite outbox, ownership, database inbox deduplication. Smoke test kiểm tra login, 401/403, user A không truy cập đơn của B, giá mới và snapshot, invalidation Redis thật, publish/consume RabbitMQ qua Notifications, OpenAPI. Smoke giữ lại user, đơn đã hủy và notification, xóa sản phẩm test.

GitHub Actions workflow build/test, tạo secret dev, khởi chạy Compose và smoke full-stack. Các kiểm thử này được cung cấp nhưng **chưa chạy trong môi trường tạo dự án vì không có .NET SDK, Docker hoặc PowerShell**. Kiểm tra tĩnh XML/JSON/YAML, project refs, policies, routing, dependency direction và ZIP đã thực hiện.

## 9. Chú ý bảo mật và production

- Identity là service đăng ký/đăng nhập JWT tự xây cho demo, sử dụng PasswordHasher chuẩn (PBKDF2), không phải bộ đầy đủ ASP.NET Core Identity/OIDC. Không có refresh token, email verification, MFA, password reset, account recovery, token revocation, key rotation hay account lockout. Giới hạn request đăng ký/đăng nhập đơn giản theo IP nhìn thấy bởi Identity; phía Gateway có thể gom khách vào một IP. Production cần identity provider chuẩn OAuth2/OIDC, TLS, rate limit phân tán và quản lý secret an toàn.
- JWT RS256 hết hạn 15 phút, kiểm tra issuer/audience/signature/lifetime và role. Không gửi mật khẩu hoặc private key sang service khác. .env chỉ dùng dev; Docker privileged user vẫn có thể đọc biến môi trường container.
- Database EnsureCreated cho demo một replica. Cần EF Core migrations và chính sách backup riêng trước khi deploy.
- Không có payment, inventory reservation, email thực, request idempotency key tạo đơn, saga, distributed tracing hoặc dashboard metrics. Readiness kiểm tra DB (RabbitMQ và Redis được monitor qua log/healthcheck container).
- Package pin tại Directory.Packages.props; cập nhật bản vá, chạy dependency audit, kiểm thử trước khi production. Không tự expose cấu hình HTTP demo ra Internet.

### Tài liệu tham khảo

- JWT: https://learn.microsoft.com/aspnet/core/security/authentication/configure-jwt-bearer-authentication
- Redis: https://learn.microsoft.com/aspnet/core/performance/caching/distributed
- RabbitMQ .NET client: https://www.rabbitmq.com/client-libraries/dotnet-api-guide
- Publisher confirms: https://www.rabbitmq.com/tutorials/tutorial-seven-dotnet
