# Mục 22: Testing — xUnit, mock, integration test

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → Testing (xUnit, Moq / NSubstitute, WebApplicationFactory) · Kế hoạch TECH: buổi #50–53
>
> **Trạng thái:** đang học. Buổi 50–52 xong — nháp [drafts/buoi-50.md](drafts/buoi-50.md), [drafts/buoi-51.md](drafts/buoi-51.md), [drafts/buoi-52.md](drafts/buoi-52.md).
>
> Phiên bản: .NET 10, `xunit.v3` 4.0.2, `xunit.runner.visualstudio` 4.0.1, `Microsoft.NET.Test.Sdk` 18.11.0, `Microsoft.Extensions.TimeProvider.Testing` 10.0.0; `dotnet test` chạy bằng Microsoft.Testing.Platform (`global.json`). Làm **trên repo [TicketHub](https://github.com/Duon0402/TicketHub)**: `tests/`.

---

## 6. Các buổi trong mục

- [x] **Buổi 50:** xUnit: unit test đầu tiên cho Service layer *(xong — nháp: [drafts/buoi-50.md](drafts/buoi-50.md))*
- [x] **Buổi 51:** Moq hoặc NSubstitute: mock Repository khi test *(xong — nháp: [drafts/buoi-51.md](drafts/buoi-51.md))*
- [x] **Buổi 52:** WebApplicationFactory: integration test cho endpoint *(xong — nháp: [drafts/buoi-52.md](drafts/buoi-52.md))*
- [ ] **Buổi 53:** PROJECT: viết test cho toàn bộ endpoint chính, nâng độ bao phủ
