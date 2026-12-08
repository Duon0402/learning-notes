# Quy trình học chuẩn

Áp dụng cho mọi buổi trong kế hoạch **TECH**, học cùng Claude. Danh sách buổi và tiến độ theo dõi tại [tech-checklist.md](tech-checklist.md) — đây là nguồn chính (sheet TECH trong file Excel kế hoạch TOEIC không cập nhật nữa).

- **Thứ tự:** theo STT trong checklist (đã xếp theo [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core)). Thiếu thời gian thì làm mức **Bắt buộc** trước.
- **Thời điểm:** chỉ học Tech sau khi đã xong phần tiếng Anh trong ngày.
- **Một buổi xong** khi tạo ra đúng dòng **Kết quả** của buổi đó trong checklist.

Ký hiệu: 🧑 = bạn làm · 🤖 = Claude làm.

---

## A. Vòng lặp mỗi buổi

### 1. Mở buổi — 🤖
- Xác định buổi kế tiếp trong [tech-checklist.md](tech-checklist.md); chuyển dấu `⏳ đang học` và dòng **Đang học** ở phần Tiến độ sang buổi đó.
- Buổi đầu của một mục mới: tạo thư mục `src/NN_TenMuc/` (xem phần C).
- 🤖 Tạo sẵn phần khung: project, package, model, class rỗng (constructor, namespace), file chép từ mục trước, collection Postman. Chỗ bạn cần viết đánh dấu `TODO (bước N)`; phần 3 của file nháp liệt kê rõ cái gì đã tạo sẵn.

### 2. Viết README nháp trước — 🤖
**Trước khi** thực hành, viết nội dung buổi vào file nháp riêng `src/NN_TenMuc/drafts/buoi-N.md` — dễ theo dõi từng buổi, không làm README chính dài dần khi đang học. File nháp theo đúng 6 phần của README, mỗi phần ghi rõ sẽ gộp vào đâu (vd. `## 2. Bản chất (→ README mục 2.L–O)`). README chính chỉ ghi trạng thái và link tới file nháp.

| Phần | Nội dung buổi mới |
|---|---|
| 1. Mục tiêu | 1 gạch đầu dòng: buổi này giải quyết vấn đề gì |
| 2. Bản chất | Cơ chế bên dưới, bảng so sánh, sơ đồ |
| 3. Thực hành | Các bước làm + câu hỏi **đoán trước khi chạy**; đáp án thu gọn trong `<details>` |
| 4. Bẫy | Lỗi hay gặp + cách tránh |
| 5. Q&A | 2–3 câu tự kiểm tra |
| 6. Checklist | Đánh dấu buổi đang học |

Quy tắc khi viết:
- Mọi khẳng định về hành vi (kết quả chạy, thứ tự, lỗi gì) đều **chạy thử trên project nháp** trước khi ghi.
- Ghi đúng phiên bản đang dùng (.NET 10, EF Core 8...); thông tin đã lỗi thời thì ghi rõ.
- Phát hiện sai ở README cũ → sửa ngay và báo lại.

### 3. Đọc và đoán — 🧑
- Đọc phần 1–2 của buổi.
- Trả lời các câu **đoán** ở phần 3 **trước** khi chạy code — đoán sai cũng được, đó là lúc học được nhiều nhất.

### 4. Thực hành — 🧑
- Tự gõ phần cốt lõi của buổi (các `TODO`) theo các bước ở phần 3. Claude không viết phần này thay; bí thì hỏi để được gợi ý.
- Chạy, so kết quả với câu đoán, rồi mới mở `<details>`.

### 5. Review — 🤖
- Đọc thay đổi trong code, build kiểm tra 0 lỗi.
- Chỉ ra chỗ sai / thiếu so với yêu cầu, kèm lý do.
- Đặt 1–2 câu hỏi kiểm tra hiểu (không chỉ "chạy được").

### 6. Tự giải thích — 🧑
- Trả lời các câu Q&A ở phần 5 bằng **lời của mình**, không nhìn README.
- 🤖 nhận xét: đúng / thiếu / hiểu nhầm ở đâu.

### 7. Chốt buổi — 🤖
- Đối chiếu dòng **Kết quả** của buổi → đạt thì tick `[x]` trong [tech-checklist.md](tech-checklist.md), thêm link tới thư mục mục, cập nhật bảng Tiến độ.
- Tick checklist (phần 6) trong README.
- 🧑 yêu cầu commit → 🤖 commit một commit cho buổi đó: `feat: <mục> buổi N - <chủ đề>`.

---

## B. Khi xong một mục (nhiều buổi)

1. 🤖 Gộp các file `drafts/buoi-N.md` vào README chính theo vị trí ghi trong từng phần, xóa thư mục `drafts/` (lịch sử git vẫn giữ). Bỏ dòng "Trạng thái: đang học", rà lại toàn bộ cho liền mạch.
2. 🤖 Tạo bộ thẻ Anki `anki/cards/NN-<ten>.toml` theo [anki/README.md](../anki/README.md):
   - Theory chỉ cho kiến thức **core** phải tự giải thích được; chi tiết / bẫy → Quiz; so sánh / vì sao → Q&A.
   - Khai báo mục trong `anki/build_deck.py`, chạy build + test, 0 WARN.
3. 🤖 Tạo `CHEATSHEET.md` ở gốc thư mục mục — **sổ tay ôn tập của cả chủ đề** (không chỉ phần đã học trong buổi): mục lục; mỗi khái niệm có lý thuyết ngắn gọn đủ ý (1–4 dòng), cú pháp, ví dụ (SQL kèm bảng dữ liệu trước / sau), sơ đồ Mermaid khi hình giúp hiểu nhanh; bảng so sánh; bẫy hay gặp (link README); mục cuối **Câu hỏi phỏng vấn hay gặp** (10–15 câu, đáp án ngắn, link về mục liên quan). README chính link tới nó.
4. 🧑 Import `anki/Technical.apkg` vào Anki.
5. 🧑 Yêu cầu → 🤖 commit + push.

## C. Quy ước repo

| Thứ | Quy ước |
|---|---|
| Thư mục mục | `src/NN_TenMuc/` — NN tăng dần theo thứ tự học |
| Tiêu đề README | `# Mục N: <chủ đề>` + dòng `> Roadmap: ... → <chặng> · Kế hoạch TECH: buổi #a–b` |
| Project .NET | thêm vào `learning-notes.slnx` |
| File Anki | `anki/cards/NN-<ten>.toml`, cùng số NN với thư mục |
| Cheatsheet | `src/NN_<Ten>/CHEATSHEET.md` — sổ tay ôn tập: lý thuyết ngắn, cú pháp, ví dụ, sơ đồ Mermaid, câu hỏi phỏng vấn |

## D. Ôn tập

- **Hằng ngày:** ôn Anki (gộp chung lúc ôn từ vựng TOEIC).
- **Trước phỏng vấn:** filtered deck `deck:"Technical" tag:level::core` hoặc `tag:type::quiz` (xem anki/README.md).
