# learning-notes — Ghi chép học .NET backend

Repo ghi chép theo kế hoạch **TECH**: ôn và học ASP.NET Core theo [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core). Trọng tâm là **microservices**, học bằng cách làm trên project cá nhân. Mỗi buổi gồm lý thuyết, thực hành có **đoán trước khi chạy** kèm số đo thật, bẫy hay gặp và câu hỏi tự kiểm tra.

- **Tiến độ và danh sách 111 buổi:** [docs/tech-checklist.md](docs/tech-checklist.md) (nguồn chính, có dòng **Đang học**)
- **Quy trình một buổi:** [docs/quy-trinh-hoc.md](docs/quy-trinh-hoc.md)
- **Thẻ ôn tập Anki:** [anki/](anki/)
- **Phiên bản:** .NET 10 (SDK 10.0.x), C# 14; PostgreSQL 18, Redis, RabbitMQ, Kafka chạy bằng Docker

---

## Ba repo dùng trong quá trình học

| Repo | Vai trò | Học ở mục |
|---|---|---|
| **learning-notes** (repo này) | Ghi chép từng mục, lab nhỏ cho từng khái niệm, cheatsheet, Anki | Tất cả |
| [**TicketHub**](https://github.com/Duon0402/TicketHub) (`D:\MyData\MyProjects\TicketHub`) | Project chính: hệ thống bán vé sự kiện. Bắt đầu là modular monolith (Events / Booking / Payment), sau tách Notification thành service riêng, đi qua RabbitMQ, outbox, Kafka, Docker, Kubernetes | 11, 13, 14, 16–30 |
| [**Identity**](https://github.com/Duon0402/Identity) (`D:\MyData\MyProjects\Identity`) | Auth Server OpenIddict (OAuth2 / OpenID Connect) chạy local `https://localhost:7026`; TicketHub kiểm JWT do nó cấp | 14, 25 |

```mermaid
flowchart LR
    LN["learning-notes<br/>lý thuyết + lab nhỏ"] -->|"áp dụng ở buổi project"| TH["TicketHub<br/>project chính"]
    ID["Identity<br/>OpenIddict, :7026"] -->|"cấp JWT"| TH
    LN -->|"mục 25 ôn phía cấp token"| ID
```

---

## Cách dùng tài liệu

| Muốn | Mở |
|---|---|
| Học lại một chủ đề từ đầu (vì sao, cơ chế, thực hành, bẫy) | `src/NN_*/README.md` |
| Tra nhanh cú pháp, lệnh, sơ đồ, câu hỏi phỏng vấn | `src/NN_*/CHEATSHEET.md` |
| Ôn hằng ngày | Bộ thẻ `anki/Technical.apkg` (build: `python anki/build_deck.py`) |
| Xem code thật đã làm | Lab trong `src/NN_*/` hoặc repo TicketHub |

### Tìm kiếm

README là file Markdown nên không có ô tìm kiếm riêng. Cách tìm nhanh:

| Ở đâu | Cách |
|---|---|
| VS Code | `Ctrl+Shift+F` — tìm trong cả repo; ô *files to include* gõ `**/CHEATSHEET.md` để chỉ tìm trong cheatsheet |
| GitHub | Mở repo, bấm phím `/` rồi gõ từ khóa (tìm trong mọi file `.md` và code) |
| Trong một file | `Ctrl+F`; mỗi cheatsheet có **Mục lục** và mục **Tra nhanh** ở đầu |
| Terminal | `Select-String -Path src\*\CHEATSHEET.md -Pattern "consumer group"` |

README mỗi mục có 6 phần cố định: **1. Mục tiêu · 2. Bản chất (Under the Hood) · 3. Thực hành (Code & Verify) · 4. Bẫy · 5. Câu hỏi tự kiểm tra · 6. Các buổi trong mục**. Ở phần 3, mỗi bước có câu **Đoán** và kết quả đo thật trong khối `<details>`.

---

## Mục lục các mục

| Mục | Chủ đề | Buổi | Tài liệu |
|---|---|---|---|
| 01 | C# nền tảng: kiểu dữ liệu, class / struct, generics, nullable | #1 | [README](src/01_CSharp_Basics/README.md) · [Cheatsheet](src/01_CSharp_Basics/CHEATSHEET.md) |
| 02 | LINQ và async / await, `IEnumerable` vs `IQueryable` | #2 | [README](src/02_Linq_Async/README.md) · [Cheatsheet](src/02_Linq_Async/CHEATSHEET.md) |
| 03 | .NET CLI, solution nhiều project | #3 | [README](src/03_DotnetCli_MultiProject/README.md) · [Cheatsheet](src/03_DotnetCli_MultiProject/CHEATSHEET.md) |
| 04 | Git nâng cao, HTTP / HTTPS | #4 | [README](src/04_Git_Http_Protocol/README.md) · [Cheatsheet](src/04_Git_Http_Protocol/CHEATSHEET.md) |
| 05 | SQL, chuẩn hóa, ERD, constraint, index, stored procedure, trigger | #5–12 | [README](src/05_Database_Fundamentals/README.md) · [Cheatsheet](src/05_Database_Fundamentals/CHEATSHEET.md) |
| 06 | EF Core nền tảng: DbContext, Code First, migration, quan hệ | #13–15 | [README](src/06_EFCore_Basics/README.md) · [Cheatsheet](src/06_EFCore_Basics/CHEATSHEET.md) |
| 07 | EF Core nâng cao: loading, N+1, Change Tracker | #16–18 | [README](src/07_EFCore_Advanced/README.md) · [Cheatsheet](src/07_EFCore_Advanced/CHEATSHEET.md) |
| 08 | ASP.NET Core: `Program.cs`, configuration, middleware, routing | #19–22 | [README](src/08_AspNetCore_Basics/README.md) · [Cheatsheet](src/08_AspNetCore_Basics/CHEATSHEET.md) |
| 09 | Web API trên EF Core, migration, Dapper | #23–24 | [README](src/09_Orm_WebApi/README.md) · [Cheatsheet](src/09_Orm_WebApi/CHEATSHEET.md) |
| 10 | Dependency Injection: lifetime, service, repository | #25–28 | [README](src/10_DependencyInjection/README.md) · [Cheatsheet](src/10_DependencyInjection/CHEATSHEET.md) |
| 11 | Caching: `IMemoryCache`, distributed cache, Redis | #29, 30, 32, 33 | [README](src/11_Caching/README.md) · [Cheatsheet](src/11_Caching/CHEATSHEET.md) |
| 12 | Docker cơ bản: image, container, volume, network | #31 | [README](src/12_Docker/README.md) · [Cheatsheet](src/12_Docker/CHEATSHEET.md) |
| 13 | Clean Architecture, modular monolith, SOLID trên TicketHub | #79, 80 | [README](src/13_CleanArchitecture/README.md) · [Cheatsheet](src/13_CleanArchitecture/CHEATSHEET.md) |
| 14 | Project TicketHub: thiết kế, dựng solution, JWT, luồng đặt vé | #45, 48, 49, 110 | [README](src/14_TicketHub/README.md) · [Cheatsheet](src/14_TicketHub/CHEATSHEET.md) |
| 15 | Relational và NoSQL, Elasticsearch | #34 | [README](src/15_Databases/README.md) · [Cheatsheet](src/15_Databases/CHEATSHEET.md) |
| 16 | Logging: Serilog, structured logging, correlation id | #35–37 | [README](src/16_Logging/README.md) · [Cheatsheet](src/16_Logging/CHEATSHEET.md) |
| 17 | REST, pagination, OpenAPI, `HttpClientFactory`, resilience | #38–41 | [README](src/17_ApiClients/README.md) · [Cheatsheet](src/17_ApiClients/CHEATSHEET.md) |
| 18 | Real-time: SignalR | #42 | [README](src/18_RealTime/README.md) · [Cheatsheet](src/18_RealTime/CHEATSHEET.md) |
| 19 | Object mapping: AutoMapper, Mapster, Mapperly, viết tay | #43 | [README](src/19_ObjectMapping/README.md) · [Cheatsheet](src/19_ObjectMapping/CHEATSHEET.md) |
| 20 | Validation: FluentValidation | #44 | [README](src/20_Validation/README.md) · [Cheatsheet](src/20_Validation/CHEATSHEET.md) |
| 21 | Task scheduling: `BackgroundService`, Hangfire | #46–47 | [README](src/21_TaskScheduling/README.md) · [Cheatsheet](src/21_TaskScheduling/CHEATSHEET.md) |
| 22 | Testing: xUnit, mock, integration test, Testcontainers | #50–53 | [README](src/22_Testing/README.md) · [Cheatsheet](src/22_Testing/CHEATSHEET.md) |
| 23 | Microservices nền tảng: ranh giới, giao tiếp, architecture test | #54–56 | [README](src/23_Microservices/README.md) · [Cheatsheet](src/23_Microservices/CHEATSHEET.md) |
| 24 | Containerization: Dockerfile, compose cho ASP.NET Core | #57–59 | [README](src/24_Containerization/README.md) · [Cheatsheet](src/24_Containerization/CHEATSHEET.md) |
| 25 | OAuth2 / OpenID Connect (ôn project Identity) | #60–61 | [README](src/25_AuthOAuth/README.md) · [Cheatsheet](src/25_AuthOAuth/CHEATSHEET.md) |
| 26 | Giao tiếp giữa service: REST, gRPC, RabbitMQ / MassTransit, gateway | #62–67 | [README](src/26_ServiceCommunication/README.md) · [Cheatsheet](src/26_ServiceCommunication/CHEATSHEET.md) |
| 27 | Nhất quán dữ liệu: outbox, saga, idempotency | #68–69 | [README](src/27_DataConsistency/README.md) · [Cheatsheet](src/27_DataConsistency/CHEATSHEET.md) |
| 28 | Observability: OpenTelemetry, health check | #70–71 | [README](src/28_Observability/README.md) · [Cheatsheet](src/28_Observability/CHEATSHEET.md) |
| 29 | Orchestration: .NET Aspire, Kubernetes | #72, 73, 109 | [README](src/29_Orchestration/README.md) · [Cheatsheet](src/29_Orchestration/CHEATSHEET.md) |
| 30 | Kafka: topic, partition, consumer group, offset | #111 | [README](src/30_Kafka/README.md) · [Cheatsheet](src/30_Kafka/CHEATSHEET.md) |

Số buổi không liền nhau vì thứ tự học theo checklist, có buổi bổ sung sau (vd. #109–111) và buổi học sớm (#79 trước #45). Các buổi còn lại (CI/CD, AI trong .NET, deploy, ôn phỏng vấn, CV) xem trong [checklist](docs/tech-checklist.md).

---

## Luyện tập

| Bộ luyện | Nội dung |
|---|---|
| [practice/sql](practice/sql/README.md) | PostgreSQL trong Docker, dữ liệu cửa hàng 1 triệu đơn. Tư duy giải bài, 30 bài truy vấn, 15 bài tối ưu hiệu năng, 18 câu đoán kết quả, 29 câu lý thuyết phỏng vấn |

---

## Cấu trúc repo

```
learning-notes/
├─ README.md                 ← file này
├─ learning-notes.slnx       ← solution gom các lab .NET
├─ docs/
│  ├─ tech-checklist.md      ← 111 buổi, tiến độ, Đang học
│  └─ quy-trinh-hoc.md       ← quy trình một buổi, cách đóng một mục
├─ anki/                     ← build_deck.py + cards/*.toml → Technical.apkg
├─ practice/
│  └─ sql/                   ← luyện SQL trên PostgreSQL: database mẫu 1 triệu đơn, bộ đề A–D
└─ src/
   └─ NN_TenMuc/
      ├─ README.md           ← bài học đầy đủ (6 phần)
      ├─ CHEATSHEET.md       ← sổ tay tra cứu
      └─ <Lab>/              ← project thực hành (nếu có)
```

## Chạy các lab

```powershell
dotnet build learning-notes.slnx                          # build mọi lab
dotnet run --project src/13_CleanArchitecture/ArchLab/ArchLab.Api
```

Lab nào cần hạ tầng (PostgreSQL, Redis, RabbitMQ…) ghi rõ lệnh `docker run` / `docker compose` trong phần 3 của README mục đó. Cổng của từng lab ghi ở đầu README.
