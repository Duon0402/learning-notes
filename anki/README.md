# Anki — Technical

Bộ thẻ ôn tập mục 01 → 30 (theo [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core)), chủ yếu để nhắc lại kiến thức phục vụ phỏng vấn.
Kỹ năng viết / đọc code thì luyện bằng thực hành, không làm thẻ.

## Build và import

```powershell
pip install --user genanki          # một lần
python anki/build_deck.py           # sinh anki/Technical.apkg (không commit)
```

Anki → **File → Import** → chọn `anki/Technical.apkg`.

- Sau khi đổi giao diện (`templates.py`): khi import chọn **Update note types: Always**.
- Thẻ nhận diện theo **loại + câu hỏi / khái niệm**: sửa đáp án, giải thích, level, topic rồi import lại → cập nhật thẻ cũ, giữ lịch ôn. Sửa `q` / `term` → Anki coi là thẻ mới (xóa tay thẻ cũ).

Cây deck:

```
Technical
├─ 01. C# Basics            ├─ 1. Theory  ├─ 2. Q&A  └─ 3. Quiz
├─ 02. LINQ & Async
├─ 03. .NET CLI & Multi-Project
├─ 04. Git & HTTP
├─ 05. Database Fundamentals
├─ 06. EF Core Basics
├─ 07. EF Core Advanced
├─ 08. ASP.NET Core Basics
├─ 09. ORM & Web API
├─ 10. Dependency Injection
├─ 11. Caching
├─ 12. Docker
├─ 13. Clean Architecture
├─ 14. TicketHub
├─ 15. Databases
├─ 16. Logging
├─ 17. API Clients
├─ 18. Real-Time
├─ 19. Object Mapping
├─ 20. Validation
├─ 21. Task Scheduling
├─ 22. Testing
├─ 23. Microservices
├─ 24. Containerization
├─ 25. Auth OAuth
├─ 26. Service Communication
├─ 27. Data Consistency
├─ 28. Observability
├─ 29. Orchestration
└─ 30. Kafka
```

## Viết thẻ

Mỗi mục một file `cards/<mục>.toml`:

```toml
[[theory]]                     # khái niệm → giải thích
term = "CLR"
explain = """
Runtime của .NET:
- JIT biên dịch IL → mã máy
- Quản lý bộ nhớ bằng GC
"""
level = "core"                 # bắt buộc: "core" (★ Quan trọng) | "basic"
topics = ["dotnet-platform"]   # bắt buộc, slug có trong EXPECTED_TOPICS
pitfall = false                # tùy chọn: true → nhãn ⚠ Bẫy

[[qa]]                         # câu hỏi tự trả lời
q = "`IEnumerable<T>` và `IQueryable<T>` khác nhau thế nào?"
a = "..."
level = "core"
topics = ["ienumerable-iqueryable"]

[[quiz]]                       # trắc nghiệm A/B/C/D (2–5 đáp án)
q = "..."
options = ["...", "...", "...", "..."]
answer = "B"
explain = "Vì sao đúng, vì sao các phương án khác sai."
level = "basic"
topics = ["first-single"]
```

Nội dung là **Markdown rút gọn**, không viết HTML. Ký tự `<` viết thẳng, script tự escape.
- Code: `` `code` ``
- Chữ đậm: `**đậm**`
- Gạch đầu dòng: dòng bắt đầu bằng `- `; danh sách đánh số: `1. `
- Đoạn mới: cách bằng một dòng trống
- Bảng: các dòng bắt đầu bằng `|`; dòng thứ hai `|---|---|` thì dòng đầu là tiêu đề

Quy tắc:
- Thuật ngữ chuyên ngành giữ tiếng Anh (Class, Interface, Index, Transaction...). Chỉ diễn giải bằng tiếng Việt.
- Chọn loại thẻ theo cách cần nhớ: phải **tự giải thích** được → **Theory** (khái niệm) hoặc **Q&A** (so sánh, vì sao); chỉ cần **nhận ra** đúng/sai (chi tiết, bẫy, trường hợp biên) → **Quiz**. Theory luôn là `level = "core"`.
- Mỗi thẻ một ý. Một kiến thức không hỏi ở cả Q&A lẫn Quiz.
- Phương án nhiễu của quiz là hiểu lầm phổ biến. Rải đều đáp án đúng.
- Không làm thẻ dạng "đoạn code này in ra gì".

`python anki/build_deck.py` báo **lỗi** (dừng) khi:
- sai TOML;
- thiếu trường hoặc có trường lạ;
- trùng câu hỏi;
- đáp án sai.

Script in **WARN** khi lệch chất lượng:
- quy mô thẻ;
- tỉ lệ core 60–70%;
- có thẻ theory level `basic`;
- một chữ cái đáp án chiếm > 35%;
- topic chưa có thẻ.

Test của script: `python -m unittest discover -s anki/tests -v`.

## Ôn có mục tiêu

**Tools → Create Filtered Deck**:

| Mục đích | Điều kiện tìm |
|---|---|
| Một mục | `deck:"Technical::02. LINQ & Async"` |
| Chỉ phần quan trọng | `deck:"Technical" tag:level::core` |
| Chỉ các bẫy | `deck:"Technical" tag:pitfall` |
| Chỉ trắc nghiệm (ôn nhanh trước phỏng vấn) | `deck:"Technical" tag:type::quiz` |
| Một chủ đề | `tag:topic::transactions` |
