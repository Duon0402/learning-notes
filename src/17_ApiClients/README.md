# Mục 17: API Clients — REST best practice, pagination, OpenAPI, HttpClientFactory và resilience

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → API Clients and Communication (REST, GraphQL, gRPC) · Kế hoạch TECH: buổi #38–41
>
> **Trạng thái:** đang học. Buổi 38 xong — nháp [drafts/buoi-38.md](drafts/buoi-38.md). Buổi 39 xong — nháp [drafts/buoi-39.md](drafts/buoi-39.md). Buổi 40 xong — nháp [drafts/buoi-40.md](drafts/buoi-40.md).
>
> Phiên bản: .NET 10, `Asp.Versioning.Http` 10.2.3 (project [RestLab/](RestLab/), cổng **5117**); buổi 40: `Microsoft.AspNetCore.OpenApi` 10.0.14, `Swashbuckle.AspNetCore.SwaggerUI` 10.3.1. Idempotency làm **trên repo [TicketHub](https://github.com/Duon0402/TicketHub)**.

---

## 6. Các buổi trong mục

- [x] **Buổi 38:** REST best practice: versioning, status code chuẩn, idempotency *(🟡 · xong — nháp: [drafts/buoi-38.md](drafts/buoi-38.md))*
- [x] **Buổi 39:** Pagination, filtering và sorting cho endpoint danh sách *(xong — nháp: [drafts/buoi-39.md](drafts/buoi-39.md))*
- [x] **Buổi 40:** Swagger và OpenAPI: viết tài liệu đầy đủ cho project *(xong — nháp: [drafts/buoi-40.md](drafts/buoi-40.md))*
- [ ] **Buổi 41:** ⭐ HttpClientFactory và resilience (retry, circuit breaker — Polly v8). Đọc hiểu GraphQL và gRPC
