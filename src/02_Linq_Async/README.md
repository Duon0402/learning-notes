# Mục 2: C# Nâng Cao — LINQ & Async/Await (IEnumerable vs. IQueryable)

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → Learn the Basics of C# · Kế hoạch TECH: buổi #2
>
> Tra nhanh: [CHEATSHEET.md](CHEATSHEET.md)

## 1. Mục tiêu bài học (Why & What)
- **Vấn đề giải quyết**: Làm chủ cơ chế xử lý dữ liệu với LINQ (Deferred Execution vs. Immediate Execution), hiểu rõ sự khác biệt bản chất giữa xử lý dữ liệu trong bộ nhớ (`IEnumerable`) và biên dịch truy vấn ra Database (`IQueryable`), đồng thời nắm vững cơ chế giải phóng luồng (Thread-pool starvation prevention) của `async/await` dưới tầng State Machine.
- **Vị trí trong lộ trình (aspnet-core.pdf)**: Là trọng tâm trực tiếp khi xây dựng **Web APIs, Data Access (Entity Framework Core / Dapper)** và các **Controller Actions bất đồng bộ**. Dùng sai `IQueryable` sẽ dẫn tới thảm họa kéo toàn bộ database về RAM (Client-side evaluation), còn dùng sai `async/await` (như gọi `.Result` hoặc `.Wait()`) sẽ gây Deadlock toàn bộ ứng dụng web.

---

## 2. Bản chất kỹ thuật & Cơ chế bên dưới (Under the Hood)
