# Mục 11: Caching — IMemoryCache, Distributed Cache, Redis

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → Caching · Kế hoạch TECH: buổi #29–30, #32–33

> **Trạng thái:** đang học. Buổi 29 (IMemoryCache) xong — nháp [drafts/buoi-29.md](drafts/buoi-29.md). Buổi 30 (Distributed Cache) xong — nháp [drafts/buoi-30.md](drafts/buoi-30.md), project [DistributedCacheDemo/](DistributedCacheDemo/) cổng **5112**. Các file nháp sẽ gộp vào README này khi xong mục.
>
> Project: [CachingApi/](CachingApi/) — API Todo chép từ `TodoApi` mục 10 (Controller → Service → Repository, Scrutor), đổi tên để không trùng project trong solution, cổng **5111**.

---

## 6. Các buổi trong mục

- [x] **Buổi 29:** IMemoryCache — cache 1 endpoint đọc nhiều *(🟡 Nên học · xong — nháp: [drafts/buoi-29.md](drafts/buoi-29.md))*
- [x] **Buổi 30:** Distributed Cache — khái niệm và khi nào cần trong hệ nhiều instance *(⭐ 🔴 · xong — nháp: [drafts/buoi-30.md](drafts/buoi-30.md))*
- [ ] **Buổi 32:** Cài Redis bằng Docker và kết nối `IDistributedCache`
- [ ] **Buổi 33:** Áp dụng Redis cho endpoint danh sách và xử lý cache invalidation khi update
