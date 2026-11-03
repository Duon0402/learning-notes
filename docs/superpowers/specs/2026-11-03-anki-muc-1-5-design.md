# Spec: Bộ thẻ Anki cho mục 1 → 5 (learning-notes)

> Ngày: 2026-11-03 · Trạng thái: chờ duyệt

## 1. Mục đích

Mục 1 → 5 của `learning-notes` đã học và thực hành xong. Cần một bộ thẻ Anki **chọn lọc kỹ** để ôn lâu dài, chia riêng theo từng mục, để:

- Nhớ chắc kiến thức cốt lõi của từng nhánh trong roadmap ASP.NET Core: https://roadmap.sh/aspnet-core (`aspnet-core.pdf` là bản in của trang này; các mục của repo được học theo trang này).
- Nhận ra các bẫy hay gặp (hay gây bug, hay bị hỏi khi phỏng vấn).

Người dùng chốt: bộ thẻ **chỉ để nhắc lại kiến thức, chủ yếu phục vụ phỏng vấn**. Ưu tiên kiểu câu hay gặp khi phỏng vấn: "X là gì", "X khác Y thế nào", "vì sao / khi nào dùng", "chuyện gì xảy ra nếu". Kỹ năng đọc / viết code thì luyện bằng thực hành code, **không** làm thẻ.

Người dùng tự lo phần cài đặt Anki (tùy chọn deck, lịch ôn, FSRS...). Phạm vi của spec là **bộ câu hỏi + cơ chế đóng gói thành `.apkg`**.

## 2. Mục tiêu / Ngoài phạm vi / Phản mục tiêu

**Mục tiêu**

- 5 bộ thẻ, mỗi bộ ứng với một mục 01 → 05, mỗi bộ có 3 loại thẻ: Theory, Q&A, Quiz (trắc nghiệm).
- Nội dung chọn theo các nhánh của roadmap PDF (bảng ở mục 4), **không** dựa vào / chép từ README có sẵn trong repo.
- Một lệnh build ra một file `.apkg` import thẳng vào Anki (desktop và điện thoại), không phải chọn note type hay ghép trường.

**Ngoài phạm vi**

- Cài đặt Anki, cấu hình deck, lịch ôn.
- Mục 06 trở đi (EF Core...) — làm sau, cùng cơ chế.
- Data Structures & Algorithms (có trong nhánh *General Development Skills* của roadmap nhưng không thuộc mục 04 của repo).
- Hình ảnh, âm thanh, thẻ cloze.
- Liên kết hay đồng bộ với repo `Knowledge` — hai bên **độc lập về nội dung**, trùng chủ đề cũng được.

**Phản mục tiêu** (làm vậy thì coi như hỏng, dù build chạy được)

- Thẻ "tra là ra" / học thuộc vô nghĩa (cú pháp lệnh hiếm dùng, số liệu không ai cần nhớ).
- Thẻ sai sự thật hoặc lỗi thời so với .NET 10 / C# 14 / SQL Server 2022 / Git 2.4x.
- Quiz có phương án nhiễu vô lý (loại trừ được ngay) hoặc đáp án đúng dồn vào một chữ cái.
- Thẻ là bản diễn đạt lại README của repo.
- Một thẻ hỏi nhiều ý, hoặc đáp án dài cả đoạn văn.

## 3. Cơ chế (tham khảo `D:\MyData\MyProjects\Knowledge\anki`)

Dùng lại **cơ chế** của `Knowledge/anki/build_deck.py` (đọc file đó để lấy template, CSS, cách kiểm tra lỗi), nhưng là bản sao độc lập trong repo này.

### 3.1 Cấu trúc thư mục

```
anki/
├─ build_deck.py          # cards/ → anki/LearningNotes.apkg
├─ README.md              # cách build / import / viết thẻ (ngắn)
└─ cards/
   ├─ 01-csharp-basics.toml
   ├─ 02-linq-async.toml
   ├─ 03-dotnet-cli.toml
   ├─ 04-git-http.toml
   └─ 05-database.toml
```

- `anki/*.apkg` thêm vào `.gitignore` (file sinh ra, không commit).
- `build_deck.py` cần `genanki` (`pip install --user genanki`).

### 3.2 Cây deck trong Anki

```
Learning Notes
├─ 01. C# Basics
│  ├─ 1. Theory
│  ├─ 2. Q&A
│  └─ 3. Quiz
├─ 02. LINQ & Async
├─ 03. .NET CLI & Multi-Project
├─ 04. Git & HTTP
└─ 05. Database Fundamentals
```

Thứ tự deck con Theory → Q&A → Quiz để khi "New card gather order = Deck" thì học nền trước, trắc nghiệm sau.

### 3.3 Định dạng file (tối ưu cho việc soạn thẻ — không theo Knowledge)

Người dùng yêu cầu chọn định dạng tối ưu, không bắt buộc giống Knowledge. Chọn **TOML + Markdown rút gọn**, mỗi mục một file `cards/<mục>.toml`:

- Python đọc sẵn bằng `tomllib`, không thêm dependency. Có ghi chú `#`, chuỗi nhiều dòng `"""…"""`, mảng.
- Người soạn **không viết HTML**. Script tự escape `<` `>` `&` rồi chuyển:
  - `` `code` `` → `<code>`
  - `**đậm**` → `<b>`
  - dòng bắt đầu `- ` → `<ul><li>`; dòng bắt đầu `1. ` → `<ol><li>`
  - đoạn cách nhau bằng dòng trống → `<p>`
  - khối ```` ``` ```` hiếm hoi → `<pre>`
- Đáp án quiz là **mảng**, nên `a || b` trong đáp án không bị tách nhầm.

```toml
[[theory]]
term = "CLR (Common Language Runtime)"
explain = """
Runtime của .NET:
- JIT biên dịch IL → mã máy
- Quản lý bộ nhớ bằng GC
"""
level = "core"              # bắt buộc: "core" | "basic"
topics = ["dotnet-runtime"] # bắt buộc ≥ 1
pitfall = false             # tùy chọn, mặc định false

[[qa]]
q = "`IEnumerable<T>` và `IQueryable<T>` khác nhau thế nào?"
a = """
- **IEnumerable:** lọc trong RAM
- **IQueryable:** dịch thành SQL, lọc ở database
"""
level = "core"
topics = ["ienumerable-iqueryable"]

[[quiz]]
q = "`First()` khi sequence rỗng sẽ…"
options = ["Trả về `null`", "Ném `InvalidOperationException`", "Trả về `default`", "Trả về sequence rỗng"]
answer = "B"
explain = "`FirstOrDefault()` mới trả `default`."
level = "core"
topics = ["first-single"]
pitfall = true
```

Tag trong Anki do script sinh: `level::core|basic`, `pitfall`, `topic::<slug>`, `section::<mục>`, `type::theory|qa|quiz`.

### 3.4 Khác biệt bắt buộc so với Knowledge

Để import cùng một bộ sưu tập Anki với deck "Lập trình" mà không đè nhau:

- Root deck `Learning Notes`.
- Note type riêng: **Learning Notes Theory / Q&A / Quiz**, với `model_id` khác hẳn của Knowledge.
- GUID thẻ sinh từ `"learning-notes|<loại>|<nội dung chính>"` (có tiền tố riêng), để thẻ cùng câu hỏi ở hai repo không bị Anki coi là một.
- Deck ID sinh ổn định từ tên deck đầy đủ (như Knowledge), để import lại giữ nguyên lịch ôn.

### 3.5 Script phải báo lỗi (dừng build) khi

- Sai cú pháp TOML; thiếu trường bắt buộc hoặc có trường lạ; `level` không phải core/basic; `topics` rỗng.
- Quiz có < 2 hoặc > 5 đáp án; chữ cái đúng nằm ngoài số đáp án.
- Trùng nội dung chính (khái niệm / câu hỏi) trong toàn bộ deck.
- File trong `cards/` chưa khai báo trong bảng `SECTIONS` của script.

Build xong in thống kê: số thẻ theo mục × loại, tỉ lệ core/basic, phân bố đáp án đúng A/B/C/D của quiz từng mục.

Các quy tắc chất lượng (quy mô mục 6, tỉ lệ core, quy tắc 35% đáp án, độ phủ `topic::`) chỉ in **cảnh báo** (WARN) trong thống kê, **không** dừng build. Người làm phải xử lý hết cảnh báo trước khi coi là xong (mục 7).

### 3.6 Giao diện thẻ

Người dùng yêu cầu thiết kế giao diện thẻ hợp lý. Lấy template / CSS của Knowledge làm điểm xuất phát, nhưng phải đạt các yêu cầu sau.

**Chung (cả 3 loại)**

- Ôn được thoải mái trên **cả điện thoại và máy tính** (Anki desktop, AnkiDroid, AnkiMobile):
  - Khung nội dung rộng tối đa khoảng 680px, căn giữa.
  - Trên điện thoại: chữ ≥ 17px, lề nhỏ lại, không cuộn ngang trừ khối code.
- **Light và dark mode** đều rõ chữ (Anki dùng class `nightMode` / `night_mode`).
- Đầu thẻ có một dòng nhãn nhỏ: tên mục (vd. `02 · LINQ & Async`), loại thẻ (Theory / Q&A / Quiz, mỗi loại một màu), mức độ (★ Quan trọng nổi bật, Cơ bản mờ), nhãn `Bẫy` nếu có tag `pitfall`.
- Thẻ **hạn chế code** (người dùng chốt): chủ yếu code inline ngắn (`<code>`) có nền phân biệt. Không cần thiết kế riêng cho khối code dài hay bảng. Nếu hiếm hoi có code nhiều dòng (tối đa khoảng 5 dòng), chỉ cần giữ đúng thụt lề.
- Có kiểu cho `<ul>` / `<ol>`, `<b>`.
- Không tải tài nguyên ngoài (web font, CDN): Anki phải hiển thị đúng khi offline.
- Mặt sau lặp lại mặt trước ở dạng thu gọn, rồi đến đường kẻ và đáp án, để không mất ngữ cảnh.

**Theory**: mặt trước chỉ có khái niệm, chữ to và căn giữa, kèm dòng gợi ý "Tự giải thích trước khi lật". Mặt sau là phần giải thích.

**Q&A**: mặt trước là câu hỏi. Mặt sau là câu trả lời trong khung nhấn màu.

**Quiz**

- Mặt trước:
  - Các đáp án hiển thị dạng nút có nhãn A/B/C/D, bấm hoặc chạm để chọn.
  - Vùng chạm đủ lớn cho điện thoại.
- Mặt sau:
  - Đáp án đúng tô xanh, kèm ký hiệu ✓.
  - Nếu chọn sai, đáp án đã chọn tô đỏ, kèm ký hiệu ✗.
  - Không chỉ dựa vào màu để phân biệt đúng / sai.
  - Có dòng "Bạn chọn B · Đúng là C", hoặc "Bạn chưa chọn" nếu lật mà không chọn.
  - Bên dưới là phần giải thích.
- Lựa chọn phải truyền được từ mặt trước sang mặt sau trên desktop, AnkiDroid và AnkiMobile (cơ chế: lưu vào cả `window` lẫn `sessionStorage`). Kiểm tra thực tế theo tiêu chí 3 ở mục 7.
- **Không** gán phím số 1–4 để chọn đáp án, vì Anki dùng các phím này để chấm điểm. Nếu cần phím tắt thì dùng phím chữ, hoặc không dùng.

## 4. Nội dung từng mục

Nguồn chủ đề là các nhánh của roadmap PDF. "Trọng tâm" là phần **phải** có thẻ; "Bỏ qua" là thứ cố ý không làm thẻ.

**Độ mịn**: mỗi gạch đầu dòng "Trọng tâm" = một `topic::` và cần **ít nhất một** thẻ. Các mục liệt kê bên trong một gạch đầu dòng (vd. từng status code, từng isolation level) **không** bắt buộc mỗi cái một thẻ: chọn những cái hay nhầm nhất, gộp phần còn lại vào một thẻ so sánh. Khoảng quy mô ở mục 6 là mức mềm (có thể lệch ±10% nếu cần để phủ đủ trọng tâm).

### 01. C# Basics — *Learn the Basics of C#: C#, .NET, StyleCop Rules*

- **Trọng tâm**
  - .NET: CLR, JIT, IL, BCL, SDK vs runtime, Target Framework, LTS vs STS.
  - Hệ kiểu: value vs reference, stack/heap (chỉ ở mức đúng, tránh huyền thoại "struct luôn ở stack"), boxing, `struct`/`readonly struct`/`record`/`record struct`.
  - Bằng nhau: `==` vs `Equals`, value equality của record, string interning.
  - Generics & constraints, variance (`in`/`out`) ở mức nhận biết.
  - Nullable value types vs nullable reference types (NRT chỉ là cảnh báo lúc compile).
  - `string` bất biến, `StringBuilder`.
  - Exception: `throw` vs `throw ex`, `finally`, `using`/`IDisposable`.
  - GC: generation, khi nào cần `Dispose` (unmanaged resource).
  - StyleCop / analyzer: vai trò, `.editorconfig`, `TreatWarningsAsErrors` (mức core thấp, ít thẻ).
  - OOP (hay bị hỏi khi phỏng vấn): 4 tính chất, abstract class vs interface, `override` vs `new`, access modifiers, `sealed`.
  - Delegate / lambda: `Func` / `Action`, `event`, closure.
  - Đặc điểm ngôn ngữ: `const` vs `readonly`, `var` vs `dynamic`, extension method.
- **Bỏ qua**: cú pháp cơ bản (vòng lặp, if), lịch sử phiên bản C#, unsafe/pointer.

### 02. LINQ & Async — *thuộc Learn the Basics of C#*

- **Trọng tâm**
  - Deferred vs immediate execution; multiple enumeration.
  - `IEnumerable<T>` vs `IQueryable<T>` (Expression Tree, chạy ở đâu).
  - `First`/`FirstOrDefault`/`Single`/`SingleOrDefault`; `Any()` vs `Count() > 0`.
  - `Select` vs `SelectMany`, `GroupBy`, `ToDictionary` lỗi khóa trùng.
  - `async`/`await`: state machine, `Task` vs `ValueTask`, không block thread khi chờ I/O.
  - Bẫy: `async void`, `.Result`/`.Wait()` gây deadlock, quên `await`, `Task.Run` cho I/O.
  - `Task.WhenAll` vs `await` tuần tự; exception trong `WhenAll`.
  - `CancellationToken`; `ConfigureAwait(false)` (khi nào còn ý nghĩa trong ASP.NET Core).
  - `IAsyncEnumerable<T>` / `await foreach` ở mức nhận biết.
- **Bỏ qua**: liệt kê hết toán tử LINQ, PLINQ, TPL Dataflow.

### 03. .NET CLI & Multi-Project — *.NET CLI*

- **Trọng tâm**
  - Vòng lệnh: `new`, `restore`, `build`, `run`, `test`, `publish`, `pack`; lệnh nào ngầm gọi lệnh nào.
  - `sln` / `.slnx`, `add reference` vs `add package`, solution folder là ảo.
  - `csproj` SDK-style: `TargetFramework(s)`, `OutputType`, `ImplicitUsings`, `Nullable`, `PackageReference` vs `ProjectReference`, `PrivateAssets`.
  - Dependency trực tiếp vs bắc cầu (transitive); `dotnet list package --vulnerable --include-transitive`.
  - `Directory.Build.props`, `Directory.Packages.props` (Central Package Management) ở mức nhận biết.
  - `global.json`, Debug vs Release, `bin/` & `obj/`.
  - `publish`: framework-dependent vs self-contained, RID.
  - `dotnet tool` (global vs local tool manifest).
- **Bỏ qua**: mọi option hiếm của từng lệnh, template tùy biến.

### 04. Git & HTTP — *General Development Skills: Git, GitHub/GitLab/BitBucket, HTTP/HTTPS*

- **Trọng tâm Git**
  - Mô hình: working tree / index / commit; commit là snapshot, branch là con trỏ, `HEAD`, detached HEAD.
  - `merge` (fast-forward vs merge commit) vs `rebase`; quy tắc không rebase nhánh đã chia sẻ.
  - `reset --soft/--mixed/--hard` vs `revert` vs `restore`; `reflog` để cứu.
  - `fetch` vs `pull`; `push --force-with-lease` vs `--force`.
  - `.gitignore` không bỏ theo dõi file đã track; `.gitattributes` & line ending.
  - `stash`, `cherry-pick`, xử lý conflict.
- **Trọng tâm GitHub/GitLab**: Pull Request vs Merge Request, fork vs branch, branch protection, squash vs merge vs rebase khi merge PR.
- **Trọng tâm HTTP/HTTPS**
  - Cấu trúc request/response, method: safe & idempotent (GET/PUT/DELETE vs POST/PATCH).
  - Status code theo nhóm và các cặp hay nhầm: 200/201/204, 301/302/307/308, 400/401/403/404/409/422, 500/502/503/504.
  - Header quan trọng: `Content-Type`, `Accept`, `Authorization`, `Cache-Control`, `ETag`/`If-None-Match`, `Location`.
  - Stateless, cookie cơ bản; CORS (preflight).
  - HTTPS/TLS: handshake ở mức khái niệm, chứng chỉ, HSTS.
  - HTTP/1.1 vs HTTP/2 vs HTTP/3 (khác biệt chính).
- **Bỏ qua**: Git internals (packfile), mọi lệnh Git ít dùng, chi tiết mật mã TLS.

### 05. Database Fundamentals — *SQL Basics, Database Design Basics, Stored Procedures, Constraints, Triggers*

- **Trọng tâm**
  - SQL Basics: thứ tự thực thi logic (`FROM → WHERE → GROUP BY → HAVING → SELECT → ORDER BY`), `WHERE` vs `HAVING`, các loại JOIN, `NULL` (`= NULL`, `COUNT(*)` vs `COUNT(col)`, `NOT IN` với NULL), `UNION` vs `UNION ALL`, window function (`ROW_NUMBER`) ở mức nhận biết.
  - Database Design: chuẩn hóa 1NF/2NF/3NF, khi nào phi chuẩn hóa, quan hệ 1-1 / 1-N / N-N (bảng trung gian), surrogate vs natural key.
  - Constraints: PK, FK (`ON DELETE` CASCADE / NO ACTION / SET NULL), UNIQUE (NULL được phép mấy lần trong SQL Server), CHECK, DEFAULT, NOT NULL.
  - Index: clustered vs non-clustered, covering index (`INCLUDE`), index cho FK, SARGable, cái giá khi ghi.
  - Transaction & ACID, isolation level và hiện tượng tương ứng (dirty / non-repeatable / phantom read), `XACT_ABORT`, `TRY/CATCH` + `@@TRANCOUNT`.
  - Stored Procedures: ưu/nhược, parameter sniffing, SQL injection (dynamic SQL vs `sp_executesql` có tham số).
  - Triggers: `AFTER` vs `INSTEAD OF`, bảng `inserted`/`deleted`, trigger chạy theo **câu lệnh** không theo dòng, vì sao nên hạn chế.
  - Bối cảnh: SQL Server (T-SQL). Câu nào khác biệt giữa các hệ quản trị thì ghi rõ "trong SQL Server".
- **Bỏ qua**: cú pháp DDL chi tiết, tuning nâng cao (execution plan chi tiết), NoSQL.

## 5. Quy tắc viết thẻ

- **Chọn lọc**: chỉ làm thẻ cho thứ (a) dùng hằng ngày, hoặc (b) hay gây bug / sai lầm, hoặc (c) cần để hiểu phần sau của roadmap. Không đạt cả ba → bỏ.
- **Ngôn ngữ**: tiếng Việt, nhưng **thuật ngữ chuyên ngành giữ nguyên tiếng Anh, không dịch** (người dùng chốt): Class (không viết "Lớp"), Interface, Value type, Reference type, Generic, Delegate, Thread, Task, Index, Transaction, Constraint, Trigger, Commit, Branch, Request / Response, Header... Dịch các từ này dễ gây khó hiểu và không khớp với cách hỏi khi phỏng vấn. Chỉ phần diễn giải là tiếng Việt.
- **Mỗi thẻ một ý**; mặt sau ngắn. Từ 2 ý trở lên → gạch đầu dòng `- `; so sánh A/B → mỗi bên một dòng `- **A:** …`.
- **Chia loại**:
  - Theory: khái niệm → định nghĩa ngắn + điểm mấu chốt.
  - Q&A: "vì sao / chuyện gì xảy ra nếu / khác nhau thế nào" — phải tự nhớ ra.
  - Quiz: chỗ dễ nhầm giữa các phương án, đáp án là sự kiện ngắn; có giải thích vì sao các phương án khác sai khi cần.
  - Một kiến thức **không** hỏi ở cả Q&A lẫn Quiz.
- **Quiz**
  - 4 đáp án là chuẩn (2–5 được phép).
  - Phương án nhiễu là **hiểu lầm phổ biến**.
  - Đáp án đúng rải đều: trong mỗi mục, không chữ cái nào chiếm quá 35% số câu quiz.
  - **Không có câu "code / SQL này cho kết quả gì"** (người dùng chốt: phần đó luyện bằng thực hành code). Code chỉ xuất hiện dạng inline ngắn: tên API, từ khóa, lệnh (`FirstOrDefault`, `git rebase`, `ON DELETE CASCADE`).
- **Chính xác**: thông tin dễ sai (giá trị mặc định, hành vi theo phiên bản) phải được kiểm tra trước khi đưa vào — chạy thử snippet nháp (không lưu vào repo) hoặc đối chiếu tài liệu chính thức. Hành vi có thể đổi theo phiên bản → ghi rõ phiên bản.
- **Độc lập với README**: viết từ kiến thức chuẩn theo roadmap, không mở README của repo làm nguồn.

## 6. Quy mô (lựa chọn của Claude — người dùng có thể chỉnh)

| Mục | Tổng thẻ (khoảng) | Theory | Q&A | Quiz |
|---|---|---|---|---|
| 01 C# Basics | 45–55 | ~15 | ~18 | ~18 |
| 02 LINQ & Async | 35–45 | ~10 | ~15 | ~15 |
| 03 .NET CLI | 25–35 | ~10 | ~10 | ~10 |
| 04 Git & HTTP | 45–55 | ~15 | ~18 | ~18 |
| 05 Database | 45–55 | ~15 | ~18 | ~18 |

- Tổng khoảng 200–245 thẻ.
- Tỉ lệ `level::core` khoảng 60–70% mỗi mục; `pitfall` gắn cho thẻ về bẫy (khoảng 20–30%).

## 7. Tiêu chí hoàn thành

1. `python anki/build_deck.py` chạy không lỗi, in thống kê đúng bảng mục 6 (trong khoảng).
2. File `anki/LearningNotes.apkg` import vào Anki desktop: thấy đúng cây deck mục 3.2 và 3 note type "Learning Notes ...".
3. Giao diện đạt mục 3.6. Kiểm tra trên Anki desktop và ít nhất một app điện thoại (AnkiDroid hoặc AnkiMobile), ở cả light lẫn dark mode, với:
   - một thẻ có code inline;
   - một câu quiz chọn đúng;
   - một câu quiz chọn sai;
   - một câu quiz lật mà không chọn.

   Người dùng tự kiểm tra trên điện thoại. Người làm phải nêu rõ những gì chưa kiểm tra được.
4. Import lại lần hai sau khi sửa giải thích một thẻ: thẻ được cập nhật, không tạo bản trùng.
5. Mọi "Trọng tâm" ở mục 4 có ít nhất một thẻ (kiểm tra bằng tag `topic::`).
6. Phân bố đáp án quiz mỗi mục đạt quy tắc 35%.
7. Build không còn dòng `WARN` nào (gồm quy mô, tỉ lệ core, phân bố đáp án, độ phủ `topic::`).

## 8. Để người làm tự quyết

- Chi tiết màu sắc, khoảng cách, cách viết template / CSS — miễn đạt yêu cầu mục 3.6.
- Danh sách `topic::` cụ thể trong từng mục.
- Thứ tự thẻ trong từng file.
- Viết thêm `anki/README.md` ngắn: cách build, import, quy tắc viết thẻ.

## 9. Các lựa chọn Claude tự quyết (người dùng chưa xác nhận)

- Quy mô thẻ ở mục 6.
- Tên root deck `Learning Notes`, tên file `cards/01-csharp-basics.toml` ...
- Bỏ Data Structures & Algorithms khỏi mục 04.
- Quy tắc chất lượng chỉ cảnh báo, không dừng build (mục 3.5).
- Độ mịn: mỗi gạch đầu dòng trọng tâm ≥ 1 thẻ; quy mô là mức mềm ±10% (mục 4).
- Mục 01 gộp StyleCop Rules; `.NET CLI` thuộc mục 03 (theo cấu trúc repo, dù roadmap đặt nó dưới *Learn the Basics of C#*).
