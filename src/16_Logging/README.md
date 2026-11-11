# Mục 16: Logging — Serilog, structured logging, correlation id

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → Log Frameworks (Serilog, NLog) · Kế hoạch TECH: buổi #35–37
>
> **Trạng thái:** đang học. Buổi 35 xong — nháp [drafts/buoi-35.md](drafts/buoi-35.md). Buổi 36 xong — nháp [drafts/buoi-36.md](drafts/buoi-36.md).
>
> Phiên bản: .NET 10, `Serilog.AspNetCore` 10.0.0 (kéo theo Serilog 4.3.0, `Serilog.Sinks.Console` 6.1.1, `Serilog.Sinks.File` 7.0.0, `Serilog.Formatting.Compact` 3.0.0, `Serilog.Settings.Configuration` 10.0.0); buổi 36: `Serilog.Sinks.Seq` 9.1.0, `Serilog.Enrichers.Environment` 3.0.1, Seq 2026.1 (`datalust/seq`). Làm **trên repo [TicketHub](https://github.com/Duon0402/TicketHub)**.

---

## 6. Các buổi trong mục

- [x] **Buổi 35:** Serilog: cấu hình structured logging ra console và file *(🟡 · xong — nháp: [drafts/buoi-35.md](drafts/buoi-35.md))*
- [x] **Buổi 36:** ⭐ Log level, sink, enricher và correlation id cho từng request *(xong — nháp: [drafts/buoi-36.md](drafts/buoi-36.md))*
- [ ] **Buổi 37:** Thêm log cho toàn bộ endpoint, log exception có ngữ cảnh. Thử MongoDB đọc ghi cơ bản
