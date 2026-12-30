# Checklist kế hoạch TECH

Danh sách buổi ôn ASP.NET Core, xếp theo [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core). Cách học từng buổi: [quy-trinh-hoc.md](quy-trinh-hoc.md). Một buổi chỉ tick khi đã tạo ra đúng **Kết quả**.

**Trọng tâm:** ⭐ Microservices và **Ứng dụng AI trong .NET** (LLM, RAG, agent — hướng AI Application Engineer) và các phần liên quan — kiến thức mới, phỏng vấn hỏi nhiều, học bằng cách làm trên project cá nhân (project Identity ở `D:\MyData\MyProjects\Identity` đóng vai trò Auth Server). Các phần khác là ôn tập nhưng vẫn học đủ quy trình.

**Nếu chậm tiến độ:** bỏ mọi buổi ⚪ Tuỳ chọn và các buổi 🟡 Nên học không có ⭐; giữ 🔴 Bắt buộc, 🟡 có ⭐ và mọi buổi PROJECT — ưu tiên những gì JD tuyển dụng đang yêu cầu.

## Tiến độ

| | Xong | Tổng |
|---|---|---|
| Tất cả | 79 | 118 |
| 🔴 Bắt buộc | 50 | 78 |
| ⭐ Trọng tâm | 32 | 48 |

**Đang học:** #112 — ⭐ Structured output + tool calling (LLM trả JSON theo kiểu C#, LLM gọi hàm tìm sự kiện TicketHub)

> **Thứ tự từ 28/12/2026:** chuỗi Ứng dụng AI (#82 → #112–#118 → #84, xen #83) học trước CI/CD #75–#78. Các buổi ôn (#74, #89–#92, #105–#107) để sát đợt phỏng vấn (trước 03/2027). Bỏ #93–#98 (DSA) để kịp tiến độ.

## Learn the Basics of C#

- [x] **#1** Ôn C# nền tảng: kiểu dữ liệu, class và struct, generics, nullable · 🔴 Bắt buộc · 60′ → [01_CSharp_Basics](../src/01_CSharp_Basics/)
  - Kết quả: Viết 5 đoạn code minh hoạ, lưu vào repo learning-notes
- [x] **#2** Ôn C#: LINQ và async await, IEnumerable và IQueryable · 🔴 Bắt buộc · 60′ → [02_Linq_Async](../src/02_Linq_Async/)
  - Kết quả: Viết console app dùng LINQ và async, push GitHub
- [x] **#3** .NET CLI (dotnet new, build, run, test, publish) và cấu trúc solution nhiều project · 🔴 Bắt buộc · 90′ → [03_DotnetCli_MultiProject](../src/03_DotnetCli_MultiProject/)
  - Kết quả: Tạo được solution 3 project: Api, Core, Tests

## General Development Skills

- [x] **#4** Git nâng cao (branch, merge, rebase, stash) và HTTP/HTTPS (method, status code, header) · 🔴 Bắt buộc · 150′ → [04_Git_Http_Protocol](../src/04_Git_Http_Protocol/)
  - Kết quả: Repo learning-notes có README, gitignore, 5 commit sạch. Dùng Postman gọi 1 API công khai

## Database Fundamentals

- [x] **#5** SQL: SELECT, WHERE, ORDER BY và các loại JOIN · 🔴 Bắt buộc · 60′ → [05_Database_Fundamentals](../src/05_Database_Fundamentals/)
  - Kết quả: 20 câu query chạy được trên DB mẫu Northwind hoặc AdventureWorks
- [x] **#6** SQL: GROUP BY, HAVING, hàm tổng hợp, subquery, CTE · 🔴 Bắt buộc · 60′ → [05_Database_Fundamentals](../src/05_Database_Fundamentals/)
  - Kết quả: 10 câu query phức tạp cho kết quả đúng
- [x] **#7** Chuẩn hoá 1NF, 2NF, 3NF và cách nhận biết thiết kế sai · 🔴 Bắt buộc · 90′ → [05_Database_Fundamentals](../src/05_Database_Fundamentals/)
  - Kết quả: Note giải thích 3 dạng chuẩn bằng ví dụ của mình
- [x] **#8** Vẽ ERD cho bài toán quản lý đơn hàng và tạo schema thật · 🔴 Bắt buộc · 150′ → [05_Database_Fundamentals](../src/05_Database_Fundamentals/)
  - Kết quả: File ERD kèm script tạo bảng chạy được
- [x] **#9** Constraint: PK, FK, UNIQUE, CHECK, DEFAULT · 🟡 Nên học · 60′ → [05_Database_Fundamentals](../src/05_Database_Fundamentals/)
  - Kết quả: Thêm đủ ràng buộc vào schema ở buổi vẽ ERD, test insert lỗi
- [x] **#10** Index: clustered và non-clustered, khi nào nên đánh index · 🟡 Nên học · 60′ → [05_Database_Fundamentals](../src/05_Database_Fundamentals/)
  - Kết quả: Note giải thích index qua execution plan thực tế
- [x] **#11** Stored Procedure: viết 3 procedure CRUD và gọi từ C# bằng ADO.NET · 🟡 Nên học · 90′ → [05_Database_Fundamentals](../src/05_Database_Fundamentals/)
  - Kết quả: 3 procedure chạy được kèm code C# gọi được
- [x] **#12** Trigger audit log khi UPDATE và bài tập tổng hợp cơ sở dữ liệu · 🟡 Nên học · 150′ → [05_Database_Fundamentals](../src/05_Database_Fundamentals/)
  - Kết quả: Trigger hoạt động đúng, có note tổng kết phần Database

## Object Relational Mapping (EF Core)

- [x] **#13** Cài EF Core, khai báo DbContext và Entity · 🔴 Bắt buộc · 60′ → [06_EFCore_Basics](../src/06_EFCore_Basics/)
  - Kết quả: DbContext kết nối được tới database thật
- [x] **#14** Code First: tạo migration đầu tiên và cập nhật database · 🔴 Bắt buộc · 60′ → [06_EFCore_Basics](../src/06_EFCore_Basics/)
  - Kết quả: Database được tạo từ code, có bảng đúng thiết kế
- [x] **#15** Cấu hình quan hệ 1-n và n-n bằng Fluent API, seed dữ liệu mẫu · 🔴 Bắt buộc · 90′ → [06_EFCore_Basics](../src/06_EFCore_Basics/)
  - Kết quả: Schema có đủ quan hệ và dữ liệu mẫu
- [x] **#16** Eager Loading với Include và ThenInclude · 🟡 Nên học · 60′ → [07_EFCore_Advanced](../src/07_EFCore_Advanced/)
  - Kết quả: Note so sánh câu SQL sinh ra khi dùng và không dùng Include
- [x] **#17** Lazy Loading, vấn đề N+1 query và Explicit Loading · 🟡 Nên học · 60′ → [07_EFCore_Advanced](../src/07_EFCore_Advanced/)
  - Kết quả: Tái hiện được lỗi N+1, ghi lại số query trước và sau
- [x] **#18** Change Tracker API, AsNoTracking và các trạng thái Entity · 🟡 Nên học · 90′ → [07_EFCore_Advanced](../src/07_EFCore_Advanced/)
  - Kết quả: Note giải thích vòng đời entity trong DbContext

## ASP.NET Core Basics

- [x] **#19** Tạo project Web API, hiểu Program.cs và pipeline khởi động · 🔴 Bắt buộc · 60′ → [08_AspNetCore_Basics](../src/08_AspNetCore_Basics/)
  - Kết quả: Project chạy được, giải thích được từng dòng trong Program.cs
- [x] **#20** Configuration: appsettings.json, IOptions, biến môi trường, User Secrets · 🔴 Bắt buộc · 60′ → [08_AspNetCore_Basics](../src/08_AspNetCore_Basics/)
  - Kết quả: Đọc được config từ 3 nguồn khác nhau
- [x] **#21** Controller và Routing: viết CRUD endpoint với dữ liệu in-memory · 🔴 Bắt buộc · 90′ → [08_AspNetCore_Basics](../src/08_AspNetCore_Basics/)
  - Kết quả: 4 endpoint CRUD test được bằng Postman
- [x] **#22** Middleware tự viết, Filters and Attributes, so sánh Minimal API với Controller · 🔴 Bắt buộc · 150′ → [08_AspNetCore_Basics](../src/08_AspNetCore_Basics/)
  - Kết quả: Mini API quản lý task hoàn chỉnh, có middleware log request

## Object Relational Mapping (EF Core)

- [x] **#23** Nối API ở phần ASP.NET Core Basics với EF Core, bỏ in-memory. Thực hành thêm và rollback migration · 🔴 Bắt buộc · 150′ → [09_Orm_WebApi](../src/09_Orm_WebApi/)
  - Kết quả: API CRUD chạy trên database thật, test đủ 4 endpoint
- [x] **#24** Dapper: viết lại vài query, đo hiệu năng so với EF Core, tối ưu 1 endpoint bị N+1 · 🟡 Nên học · 150′ → [09_Orm_WebApi](../src/09_Orm_WebApi/)
  - Kết quả: Bảng so sánh thời gian chạy giữa EF Core và Dapper

## Dependency Injection

- [x] **#25** Scoped, Transient, Singleton và lỗi captive dependency · 🔴 Bắt buộc · 60′ → [10_DependencyInjection](../src/10_DependencyInjection/)
  - Kết quả: Note kèm ví dụ code gây lỗi và cách sửa
- [x] **#26** Tách Service layer, đăng ký DI cho toàn bộ project · 🔴 Bắt buộc · 60′ → [10_DependencyInjection](../src/10_DependencyInjection/)
  - Kết quả: Controller chỉ còn gọi Service, không còn logic nghiệp vụ
- [x] **#27** Repository pattern và Unit of Work - có nên dùng cùng EF Core không · 🔴 Bắt buộc · 90′ → [10_DependencyInjection](../src/10_DependencyInjection/)
  - Kết quả: Note nêu quan điểm của mình kèm lý do
- [x] **#28** Refactor project theo Service và Repository, dùng Scrutor auto-registration · 🔴 Bắt buộc · 150′ → [10_DependencyInjection](../src/10_DependencyInjection/)
  - Kết quả: Project có cấu trúc tầng rõ ràng, phần đăng ký DI gọn

## Caching

- [x] **#29** IMemoryCache: cache 1 endpoint đọc nhiều · 🟡 Nên học · 60′ ✅ **xong** → [src/11_Caching](../src/11_Caching/)
  - Kết quả: Endpoint có cache, đo được thời gian trước và sau
- [x] **#30** ⭐ Distributed Cache: khái niệm và khi nào cần trong hệ nhiều instance · 🔴 Bắt buộc · 60′ ✅ **xong** → [src/11_Caching](../src/11_Caching/)
  - Kết quả: Note giải thích khác biệt với Memory Cache

## Containerization (cần trước khi dùng Redis)

- [x] **#31** ⭐ Docker cơ bản: image, container, volume, network · 🔴 Bắt buộc · 60′ ✅ **xong** → [src/12_Docker](../src/12_Docker/)
  - Kết quả: Chạy được 1 container SQL Server hoặc PostgreSQL

## Project cá nhân — khởi động sớm

> Học ngay sau Docker (#31) dù số thứ tự lớn hơn (thứ tự: #79 → #45 → #48 → #49): từ #32 trở đi mọi buổi ôn (Redis, logging, API, validation, background job, testing...) **làm trên project cá nhân** thay vì `TodoApi` → vừa ôn vừa có tính năng ghi vào CV. Phần Microservices (#54+) tách chính project này thành nhiều service.
>
> **Đã chốt (06/11/2026):** đề tài **TicketHub — hệ thống bán vé sự kiện**, repo GitHub **riêng** (pin lên profile, ghi vào CV); `learning-notes` chỉ giữ ghi chép từng buổi + link sang repo. Bắt đầu là modular monolith, tách dần khi học Microservices. #45 viết use case, ERD chi tiết.
>
> | Phần | Làm gì | Buổi áp dụng |
> |---|---|---|
> | Identity (project sẵn có) | Đăng nhập, cấp JWT, scope cho từng service | #49, #60–61, #66 |
> | Event / Catalog | Danh sách sự kiện, hạng vé; đọc nhiều → cache | #32–33 Redis, #38–40 REST / pagination / Swagger, #43–44 |
> | Booking | Giữ ghế có hạn, chống bán trùng khi nhiều người đặt cùng lúc; nhả ghế quá hạn | #46–47 job nền, #110 luồng đặt vé, #50–53 test, #68 Outbox |
> | Payment (giả lập) | Thanh toán thành công / lỗi → xác nhận hoặc nhả ghế | #69 Saga (compensating transaction) |
> | Notification | Gửi email / thông báo realtime khi đặt vé xong | #42 SignalR, #62 tách service đầu tiên, #64–65 RabbitMQ |
> | Gateway | Một cửa vào cho client, xác thực tập trung | #66 YARP |
> | Toàn hệ thống | Log, tracing, container, CI/CD, deploy, tính năng AI | #35–37, #57–59, #70–71, #75–78, #84–88 |
> | Kubernetes | Chạy cả hệ thống trên cluster local, scale nhiều replica → thấy vì sao cần Redis, idempotent consumer, job không chạy trùng | #73, #109 |
> | Kafka | Đẩy sự kiện đơn xác nhận sang topic cho hệ phân tích đọc lại — so với RabbitMQ đang dùng | #111 |

- [x] **#79** ⭐ Clean Architecture và Onion Architecture · 🔴 Bắt buộc · 90′ ✅ **xong** → [src/13_CleanArchitecture](../src/13_CleanArchitecture/)
  - Kết quả: Chọn kiến trúc cho TicketHub (modular monolith, mỗi module chia tầng) kèm sơ đồ; học trước #45 để dùng khi chốt cấu trúc solution
- [x] **#45** CHỐT Ý TƯỞNG PROJECT CÁ NHÂN (TicketHub): viết use case, user story, ERD, cấu trúc thư mục · 🔴 Bắt buộc · 150′ ✅ **xong** → [src/14_TicketHub](../src/14_TicketHub/) · tài liệu: `TicketHub/docs/design.md`
  - Kết quả: Tài liệu 2 trang mô tả project kèm ERD, cấu trúc solution (modular monolith) và sơ đồ tách service dự kiến
- [x] **#48** PROJECT: dựng solution, DbContext, migration, các entity chính · 🔴 Bắt buộc · 90′ ✅ **xong** → [src/14_TicketHub](../src/14_TicketHub/)
  - Kết quả: Solution chạy được, database đã tạo xong
- [x] **#49** PROJECT: CRUD chính, xác thực bằng JWT từ project Identity (`[Authorize]` cơ bản) và phân quyền theo role · 🔴 Bắt buộc · 150′ ✅ **xong** → [src/14_TicketHub](../src/14_TicketHub/)
  - Kết quả: API có đăng nhập, phân quyền và CRUD đầy đủ
- [x] **#110** ⭐ PROJECT: luồng đặt vé — tạo tồn kho khi mở bán sự kiện (Events → Booking), giữ vé có hạn (UC-05) chống bán quá khi nhiều người giữ cùng lúc, thanh toán giả lập qua FakeGateway → xác nhận hoặc nhả vé (UC-06) · 🔴 Bắt buộc · 150′ ✅ **xong** → [src/14_TicketHub](../src/14_TicketHub/)
  - Kết quả: Khách giữ vé → đơn `Pending` 10 phút; 2 người tranh vé cuối chỉ 1 người được; thanh toán thành công → `Confirmed`, lỗi → `PaymentFailed` + nhả vé; job #46 nhả đơn quá hạn thật (bỏ endpoint dev tạo đơn giả)
  - Học ngay sau #46 (thứ tự: #46 → #110 → #47). Bổ sung 16/11/2026: lộ trình ban đầu thiếu buổi làm UC-05 / UC-06 — phần cốt lõi của TicketHub

## Caching

- [x] **#32** ⭐ Cài Redis bằng Docker và kết nối IDistributedCache · 🔴 Bắt buộc · 90′ ✅ **xong** → [src/11_Caching](../src/11_Caching/)
  - Kết quả: Redis chạy được, API đọc ghi cache thành công
- [x] **#33** ⭐ Áp dụng Redis cho endpoint danh sách và xử lý cache invalidation khi update · 🔴 Bắt buộc · 150′ ✅ **xong** → [src/11_Caching](../src/11_Caching/)
  - Kết quả: Cache-aside pattern hoạt động đúng, không trả dữ liệu cũ

## Databases

- [x] **#34** Relational và NoSQL: tiêu chí lựa chọn. Đọc khái niệm Elasticsearch · 🟡 Nên học · 90′ ✅ **xong** → [src/15_Databases](../src/15_Databases/)
  - Kết quả: Note so sánh, nêu rõ tiêu chí lựa chọn

## Log Frameworks

- [x] **#35** Serilog: cấu hình structured logging ra console và file · 🟡 Nên học · 60′ ✅ **xong** → [src/16_Logging](../src/16_Logging/)
  - Kết quả: Log có định dạng JSON và ghi được ra file
- [x] **#36** ⭐ Log level, sink, enricher và correlation id cho từng request · 🟡 Nên học · 60′ ✅ **xong** → [src/16_Logging](../src/16_Logging/)
  - Kết quả: Mỗi request có id riêng xuyên suốt log
- [x] **#37** Thêm log cho toàn bộ endpoint, log exception có ngữ cảnh. Thử MongoDB đọc ghi cơ bản · 🟡 Nên học · 150′ ✅ **xong** → [src/16_Logging](../src/16_Logging/)
  - Kết quả: Project có log đầy đủ, bắt được exception kèm ngữ cảnh

## API Clients and Communication

- [x] **#38** REST best practice: versioning, status code chuẩn, idempotency · 🟡 Nên học · 60′ ✅ **xong** → [src/17_ApiClients](../src/17_ApiClients/)
  - Kết quả: Note checklist một REST API tốt
- [x] **#39** Pagination, filtering và sorting cho endpoint danh sách · 🟡 Nên học · 60′ ✅ **xong** → [src/17_ApiClients](../src/17_ApiClients/)
  - Kết quả: Endpoint hỗ trợ phân trang và lọc, test được
- [x] **#40** Swagger và OpenAPI: viết tài liệu đầy đủ cho project · 🟡 Nên học · 90′ ✅ **xong** → [src/17_ApiClients](../src/17_ApiClients/)
  - Kết quả: Swagger UI mô tả rõ mọi endpoint kèm ví dụ
- [x] **#41** ⭐ HttpClientFactory và resilience (retry, circuit breaker bằng Microsoft.Extensions.Http.Resilience — Polly v8). Đọc hiểu GraphQL và gRPC · 🟡 Nên học · 150′ ✅ **xong** → [src/17_ApiClients](../src/17_ApiClients/)
  - Kết quả: Có endpoint gọi API ngoài với retry policy. Note so sánh REST, GraphQL, gRPC

## Real-Time Communication

- [x] **#42** SignalR Core: dựng Hub thông báo realtime · 🟡 Nên học · 60′ ✅ **xong** → [src/18_RealTime](../src/18_RealTime/)
  - Kết quả: Hub chạy được, kết nối từ 1 trang HTML đơn giản

## Object Mapping

- [x] **#43** AutoMapper: cấu hình mapping giữa DTO và Entity · 🟡 Nên học · 60′ ✅ **xong** → [src/19_ObjectMapping](../src/19_ObjectMapping/)
  - Kết quả: Mapping profile hoạt động, bỏ được mapping thủ công. Note: AutoMapper từ v15 dùng license thương mại (miễn phí cho tổ chức nhỏ) → so sánh với Mapster / mapping tay

## Good-to-Know Libraries

- [x] **#44** FluentValidation: validate request model · 🟡 Nên học · 90′ ✅ **xong** → [src/20_Validation](../src/20_Validation/)
  - Kết quả: Request sai trả về lỗi rõ ràng kèm mã lỗi chuẩn

## Task Scheduling

- [x] **#46** IHostedService và BackgroundService · 🟡 Nên học · 60′ ✅ **xong** → [src/21_TaskScheduling](../src/21_TaskScheduling/)
  - Kết quả: 1 job chạy nền dọn dữ liệu hết hạn
- [x] **#47** Hangfire: cài đặt, dashboard và recurring job · 🟡 Nên học · 60′ ✅ **xong** → [src/21_TaskScheduling](../src/21_TaskScheduling/)
  - Kết quả: Dashboard chạy được, có 1 job định kỳ

## Testing

- [x] **#50** xUnit: unit test đầu tiên cho Service layer · 🔴 Bắt buộc · 60′ ✅ **xong** → [src/22_Testing](../src/22_Testing/)
  - Kết quả: Có 5 unit test chạy pass
- [x] **#51** Moq hoặc NSubstitute: mock Repository khi test · 🔴 Bắt buộc · 60′ ✅ **xong** → [src/22_Testing](../src/22_Testing/)
  - Kết quả: Test chạy được mà không cần database
- [x] **#52** WebApplicationFactory: integration test cho endpoint · 🔴 Bắt buộc · 90′ ✅ **xong** → [src/22_Testing](../src/22_Testing/)
  - Kết quả: Có 3 integration test cho endpoint chính
- [x] **#53** PROJECT: viết test cho toàn bộ endpoint chính, nâng độ bao phủ · 🔴 Bắt buộc · 150′ ✅ **xong** → [src/22_Testing](../src/22_Testing/)
  - Kết quả: Độ bao phủ test tối thiểu 50 phần trăm cho tầng Service

## Microservices — Nền tảng

- [x] **#54** ⭐ Microservices: khái niệm, ưu nhược điểm, khi nào KHÔNG nên dùng; so sánh với modular monolith · 🔴 Bắt buộc · 60′ ✅ **xong** → [src/23_Microservices](../src/23_Microservices/)
  - Kết quả: Note nêu rõ đánh đổi, tránh trả lời sáo rỗng khi phỏng vấn
- [x] **#55** ⭐ Thiết kế tách service cho project: bounded context (DDD cơ bản), database per service, ranh giới dữ liệu · 🔴 Bắt buộc · 90′ ✅ **xong** → [src/23_Microservices](../src/23_Microservices/)
  - Kết quả: Sơ đồ các service của project: mỗi service sở hữu dữ liệu nào và vì sao
- [x] **#56** ⭐ Giao tiếp đồng bộ vs bất đồng bộ. Message Broker (RabbitMQ, Kafka) và API Gateway (Ocelot, YARP) mức khái niệm · 🔴 Bắt buộc · 60′ ✅ **xong** → [src/23_Microservices](../src/23_Microservices/)
  - Kết quả: Note mô tả luồng pub-sub và vai trò của gateway

## Microservices — Containerization

- [x] **#57** ⭐ Viết Dockerfile multi-stage cho ASP.NET Core · 🔴 Bắt buộc · 60′ ✅ **xong** → [src/24_Containerization](../src/24_Containerization/)
  - Kết quả: Image build được, kích thước dưới 250MB
- [x] **#58** ⭐ docker-compose: API cùng database và Redis · 🔴 Bắt buộc · 90′ ✅ **xong** → [src/24_Containerization](../src/24_Containerization/)
  - Kết quả: Lệnh docker-compose up dựng đủ 3 service
- [x] **#59** ⭐ PROJECT: chạy toàn hệ thống bằng docker-compose, xử lý biến môi trường và secrets · 🔴 Bắt buộc · 150′ ✅ **xong** → [src/24_Containerization](../src/24_Containerization/)
  - Kết quả: Toàn bộ project chạy được chỉ bằng 1 lệnh

## Microservices — Auth (ôn project Identity)

- [x] **#60** ⭐ Ôn OAuth2 / OpenID Connect trên project Identity: Authorization Code + PKCE, Client Credentials, cấu trúc JWT, access / refresh token · 🔴 Bắt buộc · 90′ ✅ **xong** → [src/25_AuthOAuth](../src/25_AuthOAuth/)
  - Kết quả: Note sơ đồ từng flow lấy từ chính project Identity, giải thích được từng claim trong access token
- [x] **#61** ⭐ Nâng cấp xác thực của #49: AddJwtBearer chi tiết, kiểm tra audience / scope, policy-based authorization · 🔴 Bắt buộc · 90′ ✅ **xong** → [src/25_AuthOAuth](../src/25_AuthOAuth/)
  - Kết quả: Endpoint trả 401 khi thiếu token, 403 khi thiếu scope, 200 với token hợp lệ

## Microservices — Giao tiếp giữa các service

- [x] **#62** ⭐ Tách 1 service nhỏ (ví dụ Notification) khỏi dự án, 2 service gọi nhau qua HTTP · 🔴 Bắt buộc · 150′ ✅ **xong** → [src/26_ServiceCommunication](../src/26_ServiceCommunication/)
  - Kết quả: 2 service chạy bằng docker-compose, gọi nhau qua HTTP
- [x] **#63** ⭐ gRPC: định nghĩa .proto, gọi đồng bộ giữa 2 service, so sánh với REST · 🟡 Nên học · 90′ ✅ **xong** → [src/26_ServiceCommunication](../src/26_ServiceCommunication/)
  - Kết quả: 1 lời gọi gRPC chạy được giữa 2 service + note khi nào chọn gRPC
- [x] **#64** ⭐ Giao tiếp bất đồng bộ qua RabbitMQ bằng MassTransit v8 (mã nguồn mở; v9 chuyển sang license thương mại): publish event, consume event · 🔴 Bắt buộc · 150′ ✅ **xong** → [src/26_ServiceCommunication](../src/26_ServiceCommunication/)
  - Kết quả: Service A publish event, service B consume, chạy trong docker-compose
- [x] **#65** ⭐ Messaging tin cậy: retry, dead-letter queue, idempotent consumer, at-least-once delivery · 🔴 Bắt buộc · 90′ ✅ **xong** → [src/26_ServiceCommunication](../src/26_ServiceCommunication/)
  - Kết quả: Consumer lỗi được retry rồi vào DLQ; nhận trùng message không tạo dữ liệu lặp
- [x] **#66** ⭐ API Gateway bằng YARP + xác thực tập trung bằng chính Identity Server của mình (JWT, scope cho từng service) · 🔴 Bắt buộc · 150′ ✅ **xong** → [src/26_ServiceCommunication](../src/26_ServiceCommunication/)
  - Kết quả: Client gọi qua gateway, token từ Identity Server được kiểm tra ở từng service
- [x] **#67** ⭐ Resilience giữa các service: retry, circuit breaker, timeout (Microsoft.Extensions.Http.Resilience / Polly) · 🟡 Nên học · 60′ ✅ **xong** → [src/26_ServiceCommunication](../src/26_ServiceCommunication/)
  - Kết quả: Tắt 1 service thì service gọi nó trả lỗi nhanh thay vì treo, log được trạng thái circuit

## Microservices — Nhất quán dữ liệu

- [x] **#68** ⭐ Outbox pattern: lưu event cùng transaction với dữ liệu rồi mới gửi qua RabbitMQ (MassTransit Outbox) · 🔴 Bắt buộc · 90′ ✅ **xong** → [src/27_DataConsistency](../src/27_DataConsistency/)
  - Kết quả: Tắt RabbitMQ khi đang tạo dữ liệu, bật lại thì event vẫn được gửi, không mất
- [x] **#69** ⭐ Saga: choreography vs orchestration, compensating transaction (MassTransit state machine) · 🟡 Nên học · 150′ ✅ **xong** → [src/27_DataConsistency](../src/27_DataConsistency/)
  - Kết quả: 1 luồng nghiệp vụ qua 2–3 service có bước bù trừ khi lỗi + note so sánh 2 kiểu

## Microservices — Observability

- [x] **#70** ⭐ Log tập trung (Serilog + Seq) và correlation id xuyên nhiều service · 🟡 Nên học · 60′ ✅ **xong** → [src/28_Observability](../src/28_Observability/)
  - Kết quả: Tìm theo 1 correlation id thấy đủ log của 1 request qua mọi service
- [x] **#71** ⭐ OpenTelemetry: distributed tracing, metrics và health check cho từng service · 🔴 Bắt buộc · 150′ ✅ **xong** → [src/28_Observability](../src/28_Observability/)
  - Kết quả: Health check endpoint cho mỗi service + 1 trace xuyên 2 service xem được trên công cụ tracing

## Microservices — Nền tảng chạy

- [x] **#72** ⭐ .NET Aspire: chạy và quan sát hệ nhiều service khi dev (AppHost, dashboard, service discovery) · ⚪ Tuỳ chọn · 90′ ✅ **xong** → [src/29_Orchestration](../src/29_Orchestration/)
  - Kết quả: Cả hệ thống chạy bằng 1 AppHost, xem được log / trace trên dashboard
- [x] **#73** ⭐ Kubernetes cơ bản: Pod, Deployment, Service, ConfigMap / Secret; chạy 2 service trên cluster local · 🟡 Nên học · 150′ ✅ **xong** → [src/29_Orchestration](../src/29_Orchestration/)
  - Kết quả: 2 service chạy trên K8s local (kind hoặc Docker Desktop), gọi được nhau qua Service
- [x] **#109** ⭐ PROJECT: đưa TicketHub lên Kubernetes local và scale (học ngay sau #73) · 🔴 Bắt buộc · 150′ ✅ **xong** → [src/29_Orchestration](../src/29_Orchestration/)
  - Kết quả: Mỗi service một Deployment, cấu hình qua ConfigMap / Secret, readiness / liveness probe dùng health check của #71; scale Booking lên 2 replica mà đặt vé vẫn đúng (cache dùng Redis, consumer idempotent, job nhả ghế không chạy trùng). RabbitMQ / Redis / DB trong cluster dùng manifest có sẵn

## Microservices — Kafka

- [x] **#111** ⭐ Kafka thực hành: chạy Kafka (KRaft) bằng Docker, TicketHub đẩy `OrderConfirmedEvent` sang topic, consumer `analytics` riêng; offset, consumer group, partition và thứ tự, đọc lại (replay) · 🟡 Nên học · 150′ ✅ **xong** → [src/30_Kafka](../src/30_Kafka/)
  - Kết quả: Topic nhiều partition có message đơn xác nhận; group mới đọc lại từ đầu; thử số consumer vượt số partition, cùng key giữ thứ tự, lưu offset trước / sau khi xử lý; ghi lại khi nào chọn Kafka thay RabbitMQ
  - Học trước #74. Bổ sung 09/12/2026: #56 mới có Kafka ở mức khái niệm (mô phỏng trong bộ nhớ), JD hay yêu cầu Kafka

## Microservices — Chốt

- [ ] **#74** ⭐ Ôn phỏng vấn microservices: 20 câu kinh điển (tách service, giao tiếp, nhất quán dữ liệu, xử lý lỗi) + trình bày kiến trúc project trong 5 phút · 🔴 Bắt buộc · 150′
  - Kết quả: Bộ 20 câu trả lời của riêng mình + bản ghi âm trình bày kiến trúc

## CI / CD

- [ ] **#75** ⭐ GitHub Actions: workflow build tự động khi push · 🔴 Bắt buộc · 60′
  - Kết quả: Badge build hiển thị trên README
- [ ] **#76** ⭐ Thêm bước chạy unit test và báo cáo kết quả trong pipeline · 🔴 Bắt buộc · 60′
  - Kết quả: Pipeline fail khi có test fail
- [ ] **#77** ⭐ Thêm bước build và push Docker image · 🔴 Bắt buộc · 90′
  - Kết quả: Image được đẩy lên registry tự động
- [ ] **#78** ⭐ Branch protection, PR workflow, code review. Viết tài liệu CI/CD vào README · 🔴 Bắt buộc · 150′
  - Kết quả: README có sơ đồ pipeline và hướng dẫn đóng góp

## Software Design and Architecture

- [x] **#80** ⭐ Refactor project theo tầng rõ ràng hơn. SOLID với ví dụ thật trong project · 🔴 Bắt buộc · 150′ ✅ **xong** → [src/13_CleanArchitecture](../src/13_CleanArchitecture/)
  - Kết quả: Mỗi nguyên tắc SOLID có 1 ví dụ vi phạm và cách sửa lấy từ project

## Ứng dụng AI trong .NET

- [ ] **#81** Dùng AI trong công việc lập trình hằng ngày (Copilot / Claude Code): cách giao việc, cách review code AI sinh ra · 🔴 Bắt buộc · 90′
  - Kết quả: Note 'Quy trình dùng AI của tôi' + 1 ví dụ trước/sau có commit
- [x] **#82** ⭐ Gọi LLM từ ASP.NET Core bằng Microsoft.Extensions.AI (`IChatClient`): chat, streaming, User Secrets, đổi model / nhà cung cấp (Kilo Gateway, tương thích OpenAI) chỉ bằng cấu hình · 🔴 Bắt buộc · 120′ → [src/31_AiIntegration](../src/31_AiIntegration/)
  - Kết quả: Lab minimal API gọi LLM chạy được với 2 nhà cung cấp, đo token / thời gian, không commit key
- [ ] **#112** ⭐ Structured output + tool calling: LLM trả JSON theo kiểu C#, LLM gọi hàm của mình (tìm sự kiện TicketHub) · 🔴 Bắt buộc · 120′
  - Kết quả: Endpoint trợ lý TicketHub hiểu câu hỏi tự nhiên và gọi tool tìm sự kiện
- [ ] **#113** ⭐ Trợ lý chạy production: stream token qua SignalR, retry 429 bằng Polly, giới hạn token, cache · 🔴 Bắt buộc · 120′
  - Kết quả: Trợ lý trả lời dần trên giao diện, chịu được lỗi / giới hạn tốc độ của nhà cung cấp
- [ ] **#83** ⭐ RAG cơ bản: chia nhỏ tài liệu, tạo embedding qua job nền, lưu pgvector, tìm tương tự rồi đưa vào prompt · 🔴 Bắt buộc · 150′
  - Kết quả: Hỏi đáp chính sách vé / hoàn tiền trên tài liệu của TicketHub
- [ ] **#114** ⭐ RAG nâng cao: hybrid search (từ khóa + vector), trích nguồn, lọc tài liệu theo quyền người dùng · 🔴 Bắt buộc · 120′
  - Kết quả: Câu trả lời có trích dẫn, không lộ tài liệu người dùng không được xem
- [ ] **#115** ⭐ AI agent: Microsoft Agent Framework + MCP server bằng C# mở tool TicketHub; người dùng xác nhận trước hành động quan trọng · 🔴 Bắt buộc · 150′
  - Kết quả: Agent tìm và giữ vé thay người dùng, dừng chờ xác nhận trước khi thanh toán
- [ ] **#116** ⭐ Chất lượng và chi phí: bộ eval (câu hỏi chuẩn, LLM chấm), trace OpenTelemetry cho lời gọi LLM, đếm token / chi phí · 🔴 Bắt buộc · 120′
  - Kết quả: Bộ 30 câu eval chạy được, dashboard thấy token và thời gian mỗi lời gọi
- [ ] **#117** ⭐ An toàn ứng dụng LLM: prompt injection (trực tiếp và qua tài liệu RAG), lộ dữ liệu cá nhân, giới hạn quyền của tool · 🔴 Bắt buộc · 90′
  - Kết quả: Tự tấn công trợ lý của mình, ghi lại lỗ hổng và cách chặn
- [ ] **#118** ⭐ Python đủ dùng cho JD AI: FastAPI + LangChain / LangGraph, viết lại pipeline RAG của #83 · 🔴 Bắt buộc · 150′
  - Kết quả: Pipeline RAG bằng Python chạy được, so sánh với bản .NET
- [ ] **#84** ⭐ Ghép tính năng AI vào TicketHub hoàn chỉnh + README + câu chuyện kể khi phỏng vấn · 🔴 Bắt buộc · 150′
  - Kết quả: Tính năng chạy được, có trong README và CV

## Deploy và hoàn thiện Project

- [ ] **#85** Chuẩn bị deploy: connection string, cấu hình production, HTTPS · 🟡 Nên học · 60′
  - Kết quả: Cấu hình production tách biệt, không lộ secret
- [ ] **#86** Deploy project lên Azure Free Tier hoặc Railway hoặc Render · 🟡 Nên học · 60′
  - Kết quả: Project chạy được trên internet, có link công khai
- [ ] **#87** PROJECT: Viết README đầy đủ: mô tả, kiến trúc, cách chạy, ảnh chụp API docs · 🔴 Bắt buộc · 90′
  - Kết quả: README đủ để người lạ chạy được project trong 10 phút
- [ ] **#88** Quay video demo 2-3 phút, dọn code, xoá code thừa, chạy analyzer · 🟡 Nên học · 150′
  - Kết quả: Video demo và code sạch, không còn cảnh báo nghiêm trọng

## Ôn lý thuyết phỏng vấn C# và ASP.NET Core

- [ ] **#89** OOP 4 tính chất và SOLID - tự trả lời như đang phỏng vấn · 🔴 Bắt buộc · 60′
  - Kết quả: Ghi âm câu trả lời cho 8 câu hỏi, nghe lại và sửa
- [ ] **#90** C# nâng cao: value và reference type, boxing, GC, IDisposable, struct và record · 🔴 Bắt buộc · 60′
  - Kết quả: Note trả lời 10 câu hỏi thường gặp
- [ ] **#91** async await chuyên sâu: deadlock, ConfigureAwait, Task và Thread, CancellationToken · 🔴 Bắt buộc · 90′
  - Kết quả: Note kèm ví dụ code gây deadlock và cách tránh
- [ ] **#92** EF Core và ASP.NET Core: 20 câu hỏi phỏng vấn thường gặp, viết câu trả lời ra giấy · 🔴 Bắt buộc · 150′
  - Kết quả: Bộ 20 câu hỏi kèm câu trả lời của riêng mình

## General Development Skills (DSA)

- [ ] **#93** Big-O và Array, List, Dictionary, HashSet - khi nào dùng cái nào · 🟡 Nên học · 60′ · ⏭ Bỏ (28/12/2026: nhường thời gian cho chuỗi AI)
  - Kết quả: Bảng so sánh độ phức tạp các thao tác, lưu vào note
- [ ] **#94** Stack, Queue, LinkedList và ứng dụng thực tế trong backend · 🟡 Nên học · 60′ · ⏭ Bỏ (28/12/2026: nhường thời gian cho chuỗi AI)
  - Kết quả: Code minh hoạ 1 bài toán dùng Stack và 1 bài dùng Queue
- [ ] **#95** Đệ quy, sắp xếp, tìm kiếm nhị phân · 🟡 Nên học · 90′ · ⏭ Bỏ (28/12/2026: nhường thời gian cho chuỗi AI)
  - Kết quả: Tự cài đặt binary search và 1 thuật toán sắp xếp
- [ ] **#96** Giải 8 bài LeetCode Easy bằng C# · 🟡 Nên học · 150′ · ⏭ Bỏ (28/12/2026: nhường thời gian cho chuỗi AI)
  - Kết quả: 8 bài đã giải kèm note cách tư duy, push GitHub

## DSA nâng cao và System Design cơ bản

- [ ] **#97** LeetCode: 3 bài Medium dạng Two Pointers và Sliding Window · ⚪ Tuỳ chọn · 60′ · ⏭ Bỏ (28/12/2026: nhường thời gian cho chuỗi AI)
  - Kết quả: 3 bài giải được kèm note cách tư duy
- [ ] **#98** LeetCode: 3 bài Medium dạng HashMap và String · ⚪ Tuỳ chọn · 60′ · ⏭ Bỏ (28/12/2026: nhường thời gian cho chuỗi AI)
  - Kết quả: 3 bài giải được
- [ ] **#99** ⭐ System Design cơ bản: load balancer, caching layer, CDN, database indexing · ⚪ Tuỳ chọn · 90′
  - Kết quả: Note giải thích từng thành phần bằng lời của mình
- [ ] **#100** ⭐ Thiết kế thử 1 hệ thống nhỏ (URL shortener — đặt vé đã có ở TicketHub) và tự trình bày · ⚪ Tuỳ chọn · 150′
  - Kết quả: Bản vẽ kiến trúc kèm 5 phút tự thuyết trình có ghi âm

## CV, LinkedIn, GitHub profile

- [ ] **#101** Viết CV tiếng Việt 1 trang, nhấn mạnh project và kỹ năng ASP.NET Core · 🔴 Bắt buộc · 60′
  - Kết quả: CV bản nháp 1 trang
- [ ] **#102** Tối ưu LinkedIn: headline, summary, skills, experience · 🔴 Bắt buộc · 60′
  - Kết quả: Hồ sơ LinkedIn hoàn chỉnh, có ảnh và banner
- [ ] **#103** Dọn GitHub: pin project chính, viết profile README, dọn repo cũ · 🔴 Bắt buộc · 90′
  - Kết quả: GitHub profile trông chuyên nghiệp
- [ ] **#104** Làm portfolio 1 trang. Nhờ 1-2 người quen hoặc mentor review CV · 🔴 Bắt buộc · 150′
  - Kết quả: Portfolio có link và CV đã chỉnh theo góp ý

## Mock phỏng vấn kỹ thuật

- [ ] **#105** Tự luyện trả lời 20 câu hỏi kỹ thuật, quay video xem lại · 🔴 Bắt buộc · 60′
  - Kết quả: Video 20 phút, tự chấm ra 3 điểm cần sửa
- [ ] **#106** Luyện kể về project theo cấu trúc STAR · 🔴 Bắt buộc · 60′
  - Kết quả: Bản kể 3 phút trôi chảy, có ghi âm
- [ ] **#107** Mock phỏng vấn kỹ thuật với bạn bè hoặc mentor · 🔴 Bắt buộc · 90′
  - Kết quả: Ghi nhận góp ý và sửa ngay 3 điểm yếu nhất
- [ ] **#108** Lập danh sách 15-20 công ty mục tiêu, lưu JD, tuỳ chỉnh CV theo 3 JD mẫu · 🔴 Bắt buộc · 150′
  - Kết quả: File theo dõi ứng tuyển và 3 bản CV tuỳ chỉnh
