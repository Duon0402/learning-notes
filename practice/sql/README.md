# Luyện SQL — PostgreSQL

Bộ đề luyện truy vấn hay gặp khi phỏng vấn và tối ưu hiệu năng, chạy trên một database cửa hàng online có dữ liệu giả cỡ vừa (1 triệu đơn hàng).

## 1. Chạy database

Các lệnh chạy từ thư mục gốc repo `learning-notes`.

```powershell
docker compose -f practice/sql/compose.yaml up -d     # bật (lần đầu: tải image + sinh dữ liệu khoảng 5 phút)
docker logs -f sqlpractice-pg                          # theo dõi; xong khi thấy "ready to accept connections" lần thứ hai, Ctrl+C để thoát
docker compose -f practice/sql/compose.yaml stop      # tắt, giữ dữ liệu
docker compose -f practice/sql/compose.yaml start     # bật lại
docker compose -f practice/sql/compose.yaml down -v   # xóa hẳn (chỉ volume sqlpractice-pgdata) → up -d để sinh lại từ đầu
```

- Tách hẳn khỏi TicketHub: container `sqlpractice-pg`, volume `sqlpractice-pgdata`, cổng 5433.
- Múi giờ database là `Asia/Ho_Chi_Minh`: "ngày", "tháng" trong đề tính theo giờ Việt Nam.
- Thông tin kết nối: host `localhost`, cổng `5433`, user `postgres`, database `shop`, **không mật khẩu** (chỉ mở cho máy này). Dạng URI: `postgresql://postgres@localhost:5433/shop`.

### Các cách kết nối và chạy SQL

**Cách 1 — Vào psql trong container rồi gõ (tương tác)**

```powershell
docker exec -it sqlpractice-pg psql -U postgres -d shop
```

| Phần | Nghĩa |
|---|---|
| `docker exec` | Chạy một lệnh **bên trong container đang chạy** (không tạo container mới như `docker run`) |
| `-i` | *interactive*: giữ đường nhập (stdin) mở để gõ được vào chương trình bên trong |
| `-t` | *tty*: cấp một terminal giả → có dấu nhắc, mũi tên lên / xuống xem lại lệnh cũ, màu, căn bảng. Thường viết gộp `-it`. Chạy một câu rồi thoát (cách 2, 3) thì không cần `-t`; dẫn file vào qua pipe thì cần `-i` mà không được có `-t` |
| `sqlpractice-pg` | Tên container (đặt bởi `container_name` trong `compose.yaml`); dùng id container cũng được |
| `psql` | Chương trình dòng lệnh của PostgreSQL, có sẵn trong image `postgres` |
| `-U postgres` | *user*: đăng nhập bằng user `postgres` (user quản trị mặc định của image) |
| `-d shop` | *database*: kết nối vào database `shop` (thiếu `-d` thì psql chọn database trùng tên user, tức `postgres` — database rỗng) |

Các tùy chọn psql khác hay dùng:

| Tùy chọn | Nghĩa |
|---|---|
| `-c "SQL"` | Chạy một câu rồi thoát (*command*) |
| `-f file.sql` | Chạy cả file rồi thoát (*file*); đường dẫn là đường dẫn **trong container** |
| `-h localhost -p 5433` | *host*, *port*: dùng khi psql chạy ngoài container (cách 4); trong container thì không cần vì kết nối qua socket nội bộ |
| `-A -t` (viết gộp `-At`) | Bỏ căn bảng và bỏ tiêu đề cột → in dữ liệu thô, tiện cho script |
| `-v ON_ERROR_STOP=1` | Gặp lỗi thì dừng file luôn và trả mã lỗi, thay vì chạy tiếp các câu sau |
| `-x` | Hiển thị dọc ngay từ đầu (giống gõ `\x`) |

Hiện dấu nhắc `shop=#`: gõ SQL, kết thúc bằng `;` rồi Enter (câu dài gõ nhiều dòng được, psql chờ tới `;`). Lệnh psql hay dùng:

| Lệnh | Tác dụng |
|---|---|
| `\dt` | Liệt kê bảng |
| `\d orders` | Cột, khóa, index của bảng |
| `\di` | Liệt kê index (kèm `\di+` để xem kích thước) |
| `\timing` | Bật / tắt hiện thời gian chạy mỗi câu |
| `\x` | Bật / tắt hiển thị dọc (bảng nhiều cột) |
| `\i /answers/A01.sql` | Chạy file bài làm (thư mục `answers/` được gắn vào container ở `/answers`) |
| `\e` | Mở trình soạn thảo để sửa câu vừa gõ |
| `\?` / `\h SELECT` | Trợ giúp lệnh psql / cú pháp SQL |
| `\q` | Thoát |

**Cách 2 — Chạy một câu, không vào psql**

```powershell
docker exec sqlpractice-pg psql -U postgres -d shop -c "SELECT count(*) FROM orders;"
```

Không có `-it` vì không cần gõ gì thêm: psql chạy câu trong `-c`, in kết quả rồi thoát.

**Cách 3 — Chạy cả file bài làm từ PowerShell**

```powershell
docker exec sqlpractice-pg psql -U postgres -d shop -f /answers/A01.sql
```

`/answers/A01.sql` là đường dẫn trong container: thư mục `practice/sql/answers` trên máy được gắn vào đó (dòng `./answers:/answers:ro` trong `compose.yaml`, `ro` = chỉ đọc). Chạy lệnh này từ **Git Bash** thì Git Bash tự đổi `/answers/...` thành đường dẫn Windows và báo không thấy file — thêm `MSYS_NO_PATHCONV=1 ` trước lệnh, hoặc dùng PowerShell.

Không cần gắn thư mục cũng được: đẩy nội dung file vào qua pipe (`-i` để nhận stdin):

```powershell
Get-Content practice/sql/answers/A01.sql | docker exec -i sqlpractice-pg psql -U postgres -d shop
```

**Cách 4 — psql cài trên Windows** (máy hiện chưa có; tải bộ cài ở postgresql.org/download/windows, lúc cài có thể bỏ chọn phần server, chỉ giữ "Command Line Tools"):

```powershell
psql -h localhost -p 5433 -U postgres -d shop
psql "postgresql://postgres@localhost:5433/shop" -f practice/sql/answers/A01.sql
```

**Cách 5 — Công cụ giao diện** (viết và chạy câu trong editor, xem kết quả dạng bảng, có gợi ý tên bảng / cột):

| Công cụ | Ghi chú |
|---|---|
| VS Code + extension **PostgreSQL** (Microsoft) hoặc **SQLTools** + driver PostgreSQL | Mở thẳng file `answers/A01.sql`, chọn đoạn SQL rồi chạy. Tiện nhất vì làm bài ngay trong repo |
| DBeaver Community (miễn phí) | Đa database; có xem execution plan dạng cây |
| pgAdmin 4 (miễn phí) | Công cụ chính thức của PostgreSQL; có "Explain" dạng sơ đồ |
| DataGrip (JetBrains, trả phí / free cho học tập) | Gợi ý code tốt nhất |

Kết nối bằng thông tin ở trên (host `localhost`, cổng `5433`, user `postgres`, database `shop`, để trống mật khẩu).

Extension **PostgreSQL** (Microsoft) trong VS Code — cách đang dùng:
1. Biểu tượng con voi ở thanh bên → **Add Connection** → tab **Connection String** → dán `postgresql://postgres@localhost:5433/shop`, Authentication `Password` để trống, Connection name `sqlpractice` → **Connect**.
2. Mở file `answers/A01.sql`, chọn connection `sqlpractice` ở góc trên của file.
3. Bôi đen câu SQL → **Ctrl+Shift+E** (hoặc chuột phải → Execute Query); kết quả hiện ở khung dưới. Gõ tên bảng / cột có gợi ý.

## 2. Dữ liệu

```mermaid
erDiagram
    categories ||--o{ categories : "parent_id"
    categories ||--o{ products : ""
    customers ||--o{ customers : "referred_by"
    customers ||--o{ orders : ""
    customers ||--o{ logins : ""
    employees ||--o{ employees : "manager_id"
    employees |o--o{ orders : "employee_id (có thể NULL)"
    orders ||--|{ order_items : ""
    products ||--o{ order_items : ""
    orders ||--o| payments : ""
```

| Bảng | Số dòng | Ghi chú |
|---|---|---|
| `categories` | 30 | 6 danh mục gốc, mỗi gốc 4 danh mục con; sản phẩm chỉ gắn danh mục con |
| `products` | 2.000 | Giá làm tròn 10.000đ → hay đồng hạng |
| `customers` | 100.000 | `city` có NULL; `referred_by` tự tham chiếu |
| `employees` | 60 | CEO → 5 trưởng phòng → 54 nhân viên (`manager_id`) |
| `orders` | 1.000.000 | `status`: pending / paid / shipped / cancelled / refunded; `employee_id` có NULL |
| `order_items` | ~2,5 triệu | Khóa chính `(order_id, product_id)`; `unit_price` là giá lúc mua |
| `payments` | ~750.000 | Một lần thanh toán cho mỗi đơn paid / shipped / refunded |
| `logins` | ~300.000 | 5.000 khách, quý 4/2025; có ngày đăng nhập 2 lần |

### Các cột (tra nhanh khi làm bài)

| Bảng | Cột | Ghi chú |
|---|---|---|
| `categories` | `id`, `name`, `parent_id` | `parent_id` NULL = danh mục gốc (id 1–6); danh mục con id 7–30 |
| `products` | `id`, `category_id`, `name`, `price`, `created_at` | `category_id` luôn là danh mục con; `price` là giá hiện tại |
| `customers` | `id`, `full_name`, `email`, `city`, `referred_by`, `created_at` | `email` UNIQUE (phân biệt hoa thường); `city` có thể NULL; `referred_by` → `customers.id` |
| `employees` | `id`, `full_name`, `department`, `manager_id`, `salary`, `hired_at` | `manager_id` → `employees.id`, NULL = CEO |
| `orders` | `id`, `customer_id`, `employee_id`, `status`, `shipping_city`, `created_at` | `employee_id` có thể NULL; `shipping_city` không NULL |
| `order_items` | `order_id`, `product_id`, `quantity`, `unit_price` | Khóa chính `(order_id, product_id)`; tiền một dòng = `quantity * unit_price` |
| `payments` | `id`, `order_id`, `amount`, `method`, `paid_at` | `method`: card / bank_transfer / cod / ewallet |
| `logins` | `customer_id`, `login_at` | Không có khóa chính; một khách có thể đăng nhập nhiều lần một ngày |

Đường JOIN hay dùng:

```text
customers.id ─── orders.customer_id
orders.id ────── order_items.order_id ─── order_items.product_id ─── products.id
products.category_id ─── categories.id (con) ─── categories.parent_id ─── categories.id (gốc)
orders.employee_id ─── employees.id ─── employees.manager_id ─── employees.id (quản lý)
orders.id ────── payments.order_id
customers.id ─── logins.customer_id
```

**Quy ước "doanh thu"**: tổng `quantity * unit_price` của các đơn có `status IN ('paid', 'shipped')` (đơn hủy, hoàn tiền, chưa trả không tính), trừ khi đề nói khác.

Database cố ý **chỉ có khóa chính và khóa ngoại, không có index phụ** (PostgreSQL không tự tạo index cho khóa ngoại). Phần B sẽ tự thêm.

## 3. Tư duy khi viết một câu SQL

### 3.1. Bảy bước, áp dụng cho mọi đề

1. **Chốt "mỗi dòng kết quả là một ___"** (grain): một tháng? một khách? một cặp (danh mục, sản phẩm)? Viết luôn danh sách cột cần trả. Sai grain là lỗi gốc của phần lớn câu sai.
2. **Tìm bảng và vẽ đường JOIN.** Với mỗi JOIN hỏi: quan hệ 1–1, 1–n hay n–n? JOIN sang phía "n" làm **nhân dòng** (fan-out): `orders JOIN order_items` → mỗi đơn lặp lại theo số dòng hàng, `count(*)` lúc này đếm dòng hàng chứ không phải đơn.
3. **Đặt điều kiện lọc đúng chỗ:**
   - điều kiện trên **từng dòng** → `WHERE`;
   - điều kiện trên **nhóm** (sau khi gộp) → `HAVING`;
   - điều kiện trên **kết quả window** (`rn <= 3`) → bọc CTE rồi lọc ở ngoài (window chạy sau `WHERE`);
   - điều kiện trên bảng bên phải của `LEFT JOIN` → để trong `ON`, để ở `WHERE` sẽ biến thành `INNER JOIN`.
4. **Gộp hay giữ dòng?** Cần gộp nhiều dòng thành một → `GROUP BY`. Cần giữ từng dòng nhưng thêm thông tin của nhóm (hạng, tổng nhóm, dòng trước) → window function.
5. **Viết từng bước bằng CTE**, chạy thử từng CTE với `LIMIT 10` và `count(*)` trước khi viết bước sau. Đừng viết một câu 40 dòng rồi mới chạy lần đầu.
6. **Soát trường hợp biên:**
   - NULL: `=`, `<>`, `NOT IN` với NULL đều cho "không biết" → dòng bị loại;
   - đồng hạng: `ROW_NUMBER` cắt ngẫu nhiên, `RANK` / `DENSE_RANK` giữ cả;
   - chia: số nguyên chia số nguyên bị cắt phần thập phân; mẫu số 0 → `NULLIF(x, 0)`;
   - thời gian: dùng khoảng **nửa mở** `>= đầu AND < đầu kỳ sau`, không dùng `BETWEEN` với timestamp;
   - đối tượng không có dòng nào (khách chưa mua) → cần `LEFT JOIN` / `coalesce(..., 0)` nếu đề muốn hiện cả họ.
7. **Đối chiếu kết quả:** tổng các nhóm có bằng tổng toàn bảng không? Số dòng có hợp lý không (12 tháng, 24 danh mục con)? Lấy một khách cụ thể, tính tay bằng câu đơn giản rồi so.

### 3.2. Thứ tự chạy logic của một câu SELECT

```mermaid
flowchart TD
    A["1. FROM / JOIN<br/>lấy bảng, ghép dòng"] --> B["2. WHERE<br/>lọc từng dòng"]
    B --> C["3. GROUP BY<br/>gộp dòng thành nhóm"]
    C --> D["4. HAVING<br/>lọc nhóm (dùng được aggregate)"]
    D --> E["5. Window function<br/>ROW_NUMBER, LAG, SUM OVER…<br/>trên các dòng / nhóm còn lại"]
    E --> F["6. SELECT<br/>tính biểu thức, đặt alias"]
    F --> G["7. DISTINCT<br/>bỏ dòng trùng"]
    G --> H["8. ORDER BY<br/>sắp xếp (dùng được alias)"]
    H --> I["9. LIMIT / OFFSET<br/>cắt số dòng trả về"]
```

Đây là thứ tự **logic** (ý nghĩa của câu), không phải thứ tự planner thực thi thật — planner được đổi thứ tự (ví dụ đẩy điều kiện lọc xuống sớm) miễn kết quả không đổi.

Hệ quả hay bị hỏi:
- `WHERE` không dùng được alias đặt ở `SELECT`, cũng không dùng được aggregate (`WHERE count(*) > 1` lỗi) → dùng `HAVING`.
- `WHERE` không lọc được theo window function → bọc CTE / subquery.
- `ORDER BY` dùng được alias của `SELECT` (chạy sau).
- Window function nhìn thấy dữ liệu **sau** `WHERE` / `GROUP BY`: `sum(sum(x)) OVER ()` là hợp lệ (tổng của các tổng nhóm).

### 3.3. Nhận ra bản chất bài toán → chọn công cụ

Đề phỏng vấn hay yêu cầu ở công việc thật đều diễn đạt bằng ngôn ngữ nghiệp vụ ("tình trạng mới nhất của mỗi đơn", "khách bỏ đi", "đối soát với ngân hàng"). Đừng tìm từ khóa — hãy hỏi **kết quả cần gì so với dữ liệu gốc**, câu trả lời sẽ dẫn tới công cụ.

#### Câu hỏi dẫn đường

```mermaid
flowchart TD
    Q0{"Thứ cần tìm<br/>có nằm trong dữ liệu không?"}
    Q0 -- "Không: tìm cái KHÔNG xảy ra" --> ANTI["Anti-join<br/>NOT EXISTS"]
    Q0 -- "Không: thiếu ngày / tháng trống" --> GEN["Sinh khung đủ kỳ<br/>generate_series + LEFT JOIN"]
    Q0 -- "Có" --> Q1{"Mỗi dòng kết quả<br/>là một nhóm hay một dòng gốc?"}

    Q1 -- "Một nhóm, chỉ cần số tổng hợp" --> GB["GROUP BY + aggregate<br/>(đếm có điều kiện: FILTER)"]
    Q1 -- "Một nhóm, nhưng cần nguyên<br/>dòng chi tiết đại diện" --> RANK["Đánh số trong nhóm rồi lọc<br/>ROW_NUMBER / RANK / DISTINCT ON"]
    Q1 -- "Giữ từng dòng gốc" --> Q2{"Mỗi dòng cần<br/>so với cái gì?"}

    Q2 -- "Dòng ngay trước / sau nó" --> LAG["LAG / LEAD"]
    Q2 -- "Tất cả các dòng trước nó" --> CUM["Lũy kế / cửa sổ trượt<br/>SUM / AVG OVER (ORDER BY … ROWS …)"]
    Q2 -- "Cả nhóm của nó" --> PART["Aggregate làm window<br/>avg / sum OVER (PARTITION BY …)"]
    Q2 -- "Mốc riêng của đối tượng<br/>(lần đầu, ngày đăng ký)" --> MILE["CTE tính mốc<br/>rồi JOIN lại"]

    Q1 -- "Nhóm chưa có sẵn,<br/>phải suy ra từ sự liên tục" --> GAP["Gaps and islands<br/>đánh dấu chỗ đứt + cộng dồn"]
    Q1 -- "Quan hệ nhiều cấp<br/>tự trỏ vào chính bảng" --> REC["WITH RECURSIVE"]
    Q1 -- "So hai nguồn dữ liệu" --> REC2["Đối soát<br/>FULL JOIN / EXCEPT"]
```

#### Từng dạng bài toán

| Bản chất bài toán | Gặp ở công việc thật | Cách nghĩ | Công cụ |
|---|---|---|---|
| **Tìm cái không xảy ra** | Tài khoản đăng ký chưa kích hoạt; đơn đã thanh toán nhưng chưa xuất kho; sản phẩm tồn kho không bán được 90 ngày | Là phép **trừ tập hợp**: tập A trừ những phần tử có liên kết ở tập B. Câu hỏi là "có tồn tại không", không phải "giá trị bằng bao nhiêu" | `NOT EXISTS` (đúng cả khi có NULL); `NOT IN` sai khi tập con có NULL; `EXCEPT` khi so cả bộ cột |
| **Lấp kỳ trống** | Biểu đồ doanh thu theo ngày bị nhảy cóc vì ngày nghỉ không có đơn; báo cáo phải đủ 12 tháng | Dữ liệu chỉ có những ngày **có sự kiện**. Muốn đủ kỳ thì phải tạo khung kỳ trước, rồi gắn dữ liệu vào khung | `generate_series` → `LEFT JOIN` → `coalesce(x, 0)` |
| **Tổng hợp theo nhóm** | Doanh thu theo tháng, số ticket theo trạng thái, đếm lỗi theo service | Chốt grain kết quả; cẩn thận JOIN sang bảng "nhiều" làm nhân dòng trước khi cộng | `GROUP BY`; nhiều chỉ số có điều kiện khác nhau trong một lượt: `count(*) FILTER (WHERE …)` |
| **Tỷ lệ** | Tỷ lệ chuyển đổi, tỷ lệ hủy, tỷ lệ lỗi API | Tử và mẫu phải lấy từ **cùng một tập gốc**; định nghĩa mẫu số rõ ràng (hủy / tất cả đơn hay hủy / đơn đã thanh toán?) | `FILTER`, ép `::numeric`, `NULLIF(mẫu, 0)` |
| **Chọn đại diện của mỗi nhóm** | Trạng thái **mới nhất** của mỗi đơn từ bảng lịch sử; giá **đang hiệu lực** của mỗi sản phẩm; top 3 nhân viên mỗi chi nhánh | Kết quả có một dòng mỗi nhóm, nhưng cần **nguyên dòng chi tiết** → `GROUP BY` làm mất các cột khác. Đánh số các dòng trong nhóm rồi giữ số 1..N. Xử lý **đồng hạng là quyết định nghiệp vụ**, phải hỏi | `ROW_NUMBER` (đúng N dòng), `RANK` / `DENSE_RANK` (giữ đồng hạng), `DISTINCT ON` (PostgreSQL) |
| **So với dòng liền trước / sau** | Thời gian giữa hai lần mua; phát hiện lúc trạng thái đổi; tăng trưởng so với kỳ trước; chênh lệch số đo cảm biến | Dữ liệu của **cùng một đối tượng** xếp theo thời gian thành một chuỗi; mỗi dòng nhìn sang hàng xóm của nó | `LAG` / `LEAD` + `PARTITION BY đối tượng ORDER BY thời gian` |
| **Tích lũy, cửa sổ trượt** | Số dư tài khoản từ bảng giao dịch; doanh thu lũy kế từ đầu tháng; trung bình 7 ngày để làm mượt biểu đồ | Mỗi dòng cần tổng của **mọi dòng trước nó** (hoặc K dòng trước). Chú ý dữ liệu đầu kỳ nằm ngoài vùng lọc | `SUM / AVG OVER (ORDER BY … ROWS BETWEEN …)`; lọc kỳ ở tầng ngoài cùng |
| **So một phần với tổng thể / với nhóm** | % đóng góp của từng sản phẩm; nhân viên vượt trung bình phòng; giao dịch lớn gấp 5 lần trung bình của khách → nghi gian lận | Cần đặt **giá trị của nhóm cạnh từng dòng** mà không gộp mất dòng | `avg / sum OVER (PARTITION BY nhóm)`, hoặc CTE tổng hợp rồi JOIN |
| **So với mốc riêng của mỗi đối tượng** | Retention theo tháng đăng ký; thời gian từ đăng ký tới lần mua đầu; khách quay lại sau lần mua đầu | Tính **mốc** của từng đối tượng trước (lần đầu, ngày đăng ký), sau đó mọi phép tính đo khoảng cách tới mốc | CTE `min(...) GROUP BY` → `JOIN` lại; `date_trunc` để gom cohort |
| **Gom theo sự liên tục** | Chuỗi ngày đăng nhập; gom các click cách nhau < 30 phút thành một **phiên**; khoảng thời gian service bị down từ log health check | Nhóm không có cột sẵn — phải **suy ra**: đánh dấu dòng nào bắt đầu nhóm mới (khoảng cách tới dòng trước > ngưỡng), rồi cộng dồn dấu đó để ra mã nhóm. Riêng chuỗi ngày liên tiếp có mẹo `ngày - ROW_NUMBER()` | `LAG` → `CASE` đánh dấu → `SUM(dấu) OVER (ORDER BY …)` → `GROUP BY` mã nhóm |
| **Phát hiện và dọn trùng** | Import Excel bị lặp; đồng bộ từ hệ thống khác tạo bản ghi đôi; khách đăng ký hai lần bằng email khác hoa thường | (1) Định nghĩa "trùng" theo **khóa nghiệp vụ đã chuẩn hóa** (`lower`, `trim`); (2) quy tắc giữ bản nào; (3) chuyển các tham chiếu sang bản giữ lại; (4) xóa trong transaction, kiểm số dòng; (5) thêm ràng buộc để không tái diễn | `GROUP BY … HAVING count(*) > 1`; `ROW_NUMBER() > 1`; `DELETE … USING`; unique index trên biểu thức |
| **Dữ liệu dạng cây** | Danh mục nhiều cấp; sơ đồ tổ chức; comment trả lời lồng nhau; định mức vật tư (BOM) | Không biết trước bao nhiêu cấp → không viết được bằng số lượng JOIN cố định. Bắt đầu từ gốc rồi lặp "tìm con của những dòng vừa có" | `WITH RECURSIVE`; chặn vòng lặp bằng mảng đường dẫn hoặc `CYCLE` (PostgreSQL 14+) |
| **Quan hệ giữa các phần tử trong cùng nhóm** | Sản phẩm hay mua cùng nhau (gợi ý); hai tài khoản dùng chung thiết bị / địa chỉ (chống gian lận) | Ghép bảng với chính nó theo khóa nhóm; mỗi cặp chỉ lấy một chiều. Cẩn thận số cặp tăng theo bình phương | Self join `a.id < b.id`; giới hạn phạm vi dữ liệu trước |
| **Đối soát hai nguồn** | So giao dịch nội bộ với sao kê ngân hàng; so dữ liệu trước / sau migration; số liệu hai service lệch nhau | Phân loại từng bản ghi: chỉ có ở A, chỉ có ở B, có cả hai nhưng lệch giá trị. Kết quả mong đợi là **0 dòng** lệch | `FULL OUTER JOIN` + `CASE`; `EXCEPT` hai chiều |
| **Xoay dòng thành cột** | Báo cáo ma trận trạng thái × quý cho quản lý | Số cột phải biết trước. Nếu số cột thay đổi theo dữ liệu, để ứng dụng / Excel xoay thì hợp hơn | `count(*) FILTER (WHERE …) AS cột`; dòng tổng: `ROLLUP` |
| **Chia theo phân phối** | Phân khúc khách theo mức chi (RFM); chia 10% top / bottom | Không chia theo ngưỡng cố định mà theo **thứ hạng tương đối** | `NTILE(n)`, `percent_rank()`, `percentile_cont` |

#### Khi gặp bài toán lạ

1. Viết bằng lời một câu: "với **mỗi** ___, tôi cần ___, so với ___". Ba chỗ trống đó gần như chỉ ra grain, chỉ số và công cụ.
2. Lấy **một đối tượng cụ thể** (một khách, một ngày), tính tay bằng vài câu SQL đơn giản. Hiểu cách tính cho một đối tượng rồi mới tổng quát hóa cho tất cả.
3. Chia thành các bước trung gian có nghĩa (mỗi bước một CTE), mỗi bước kiểm được bằng mắt.
4. Câu đúng rồi mới tính tới hiệu năng (mục 6).

### 3.4. Khi phỏng vấn viết SQL trực tiếp

- **Hỏi lại đề trước khi viết**: đơn hủy có tính không? Đồng hạng thì lấy hết hay cắt? Khách không có city xử lý sao? Người phỏng vấn thường cố ý để đề mơ hồ để xem bạn có hỏi không.
- **Nói to giả định** và grain ("mỗi dòng là một khách, em chỉ tính đơn paid và shipped").
- **Viết bản chạy đúng trước**, tối ưu sau; đặt tên CTE theo nghĩa (`monthly_revenue`, không phải `t1`).
- Xong thì **tự soát biên** (mục 6 ở trên) và nói ra: "nếu khách chưa có đơn thì câu này bỏ qua họ, muốn hiện thì đổi sang LEFT JOIN".
- Được hỏi "nhanh hơn được không" → nói index nào giúp, vì sao, và cái giá (ghi chậm hơn, tốn chỗ).

## 4. Cách làm và chấm

1. Viết câu trả lời vào `practice/sql/answers/<mã bài>.sql`, ví dụ `answers/A01.sql`.
2. Phần A: chỉ cần câu truy vấn. Chỗ nào phân vân (đồng hạng, NULL…) thì ghi chú `-- ...` ngay trong file.
3. Phần B: ghi kèm số đo `EXPLAIN (ANALYZE, BUFFERS)` **trước** và **sau** (thời gian, kiểu scan), cùng lệnh tạo index / câu viết lại.
4. Phần C (đoán kết quả): ghi dự đoán **trước khi chạy**, chạy rồi ghi kết quả thật và giải thích.
5. Phần D (lý thuyết): trả lời bằng lời của mình vào `answers/D.md`, như đang nói với người phỏng vấn.
6. Nhắn "chấm A01" (hoặc "chấm A01–A05"): mình chạy câu của bạn, so với lời giải của mình rồi chấm theo:
   - **Đúng**: kết quả khớp, kể cả trường hợp biên (NULL, đồng hạng, ranh giới thời gian).
   - **Dễ đọc**: đặt tên, CTE thay subquery lồng sâu.
   - **Hiệu năng**: có cách nào rẻ hơn rõ rệt không.
   - **Cách khác hay gặp khi phỏng vấn**, nếu có.

Mỗi bài có mục **"Tự hỏi trước khi viết"** (bấm để mở): đó là các câu bạn nên tự trả lời trước khi gõ, không phải đáp án. Kẹt quá thì nhắn "gợi ý A09": mình chỉ gợi hướng, không đưa đáp án.

## 5. Phần A — Truy vấn hay gặp khi phỏng vấn

### Mức 1 — JOIN, GROUP BY, anti-join

#### A01. Doanh thu theo tháng

Doanh thu theo từng tháng năm 2025: tháng, số đơn, doanh thu. Sắp theo tháng.

**Bảng cần dùng:** `orders` (`id`, `status`, `created_at`) · `order_items` (`order_id`, `quantity`, `unit_price`)  
**Trọng tâm:** `date_trunc`, lọc khoảng thời gian, đếm đơn khi đã JOIN dòng hàng.

<details><summary>Tự hỏi trước khi viết</summary>

- Mỗi dòng kết quả là gì? Có bao nhiêu dòng là hợp lý?
- Doanh thu nằm ở bảng nào, trạng thái nằm ở bảng nào?
- Sau khi JOIN `order_items`, `count(*)` đếm cái gì? Muốn đếm đơn thì sao?
- Lọc "năm 2025" thế nào để vẫn dùng được index nếu sau này có index trên `created_at`?
</details>

#### A02. Top 10 khách chi nhiều nhất

10 khách chi nhiều nhất từ trước tới nay: id, họ tên, tổng chi, số đơn.

**Bảng cần dùng:** `customers` (`id`, `full_name`) · `orders` (`id`, `customer_id`, `status`) · `order_items` (`order_id`, `quantity`, `unit_price`)  
**Trọng tâm:** JOIN 3 bảng, số đơn không bị nhân lên.

<details><summary>Tự hỏi trước khi viết</summary>

- Tổng chi lấy từ `order_items` hay `payments`? Hai cách có ra cùng số không, vì sao (gợi ý: `refunded`)?
- `count(*)` sau JOIN dòng hàng có còn là số đơn không?
- Nếu hạng 10 và 11 bằng tiền nhau thì sao?
</details>

#### A03. Khách chưa từng đặt đơn

Có bao nhiêu khách **chưa từng đặt đơn**? Liệt kê 5 người trong số đó.

**Bảng cần dùng:** `customers` (`id`, `full_name`, `email`) · `orders` (`customer_id`)  
**Trọng tâm:** `LEFT JOIN ... IS NULL` / `NOT EXISTS` / `NOT IN` — viết cả ba, so kết quả và plan.

<details><summary>Tự hỏi trước khi viết</summary>

- Ba cách trên có cách nào sai được khi cột so sánh có NULL không?
- `LEFT JOIN ... WHERE o.id IS NULL` — kiểm `IS NULL` trên cột nào thì an toàn?
</details>

#### A04. Sản phẩm chưa từng bán

Những sản phẩm **chưa từng xuất hiện trong đơn nào** (kể cả đơn hủy): id, tên, tên danh mục con, tên danh mục gốc.

**Bảng cần dùng:** `products` (`id`, `name`, `category_id`) · `order_items` (`product_id`) · `categories` (`id`, `name`, `parent_id`) — dùng 2 lần: con và gốc  
**Trọng tâm:** anti-join + JOIN hai lần vào `categories`.

<details><summary>Tự hỏi trước khi viết</summary>

- Cần JOIN bảng `categories` mấy lần, mỗi lần với vai trò gì? Đặt alias sao cho dễ đọc?
</details>

#### A05. Thống kê danh mục gốc

Mỗi danh mục **gốc**: số sản phẩm, giá trung bình (làm tròn tới nghìn), giá thấp nhất, cao nhất. Chỉ giữ danh mục gốc có giá trung bình trên 10 triệu.

**Bảng cần dùng:** `products` (`category_id`, `price`) · `categories` (`id`, `name`, `parent_id`) — dùng 2 lần: con và gốc  
**Trọng tâm:** đi từ sản phẩm → danh mục con → danh mục gốc, `HAVING`.

<details><summary>Tự hỏi trước khi viết</summary>

- Điều kiện "giá trung bình > 10 triệu" là điều kiện trên dòng hay trên nhóm?
- `round(x, -3)` làm gì?
</details>

#### A06. Số khách mới theo tháng

Số khách đăng ký mới mỗi tháng năm 2025, và trong số đó bao nhiêu người **đã đặt ít nhất một đơn** (bất kỳ lúc nào).

**Bảng cần dùng:** `customers` (`id`, `created_at`) · `orders` (`customer_id`)  
**Trọng tâm:** đếm có điều kiện, `EXISTS` trong `SELECT` hoặc `LEFT JOIN` + `count(DISTINCT)`.

<details><summary>Tự hỏi trước khi viết</summary>

- Nếu `LEFT JOIN orders` rồi `count(*)`, khách mua 5 đơn bị đếm mấy lần?
- `count(DISTINCT ...)` và `count(*) FILTER (WHERE EXISTS ...)` — cách nào rẻ hơn khi bảng đơn lớn?
</details>

### Mức 2 — CASE, subquery, window function

#### A07. Tỷ lệ hủy theo thành phố

Tỷ lệ hủy đơn (`cancelled`) theo `shipping_city`, chỉ những thành phố có ít nhất 50.000 đơn, sắp tỷ lệ giảm dần, hiện phần trăm 2 chữ số thập phân.

**Bảng cần dùng:** `orders` (`shipping_city`, `status`)  
**Trọng tâm:** `count(*) FILTER (...)` hoặc `CASE`, chia số nguyên.

<details><summary>Tự hỏi trước khi viết</summary>

- `count(*) FILTER (WHERE status = 'cancelled') / count(*)` ra kết quả gì? Vì sao?
- Ép kiểu ở đâu: tử, mẫu hay cả biểu thức?
</details>

#### A08. Nhân viên và quản lý

Danh sách nhân viên: tên, phòng, tên quản lý trực tiếp, số đơn phụ trách. Phải có cả CEO (không có quản lý) và người phụ trách 0 đơn.

**Bảng cần dùng:** `employees` (`id`, `full_name`, `department`, `manager_id`) — dùng 2 lần: nhân viên và quản lý · `orders` (`employee_id`)  
**Trọng tâm:** self join, `LEFT JOIN` hai lần.

<details><summary>Tự hỏi trước khi viết</summary>

- JOIN `employees` với chính nó: bên nào là nhân viên, bên nào là quản lý?
- Nếu đếm đơn bằng `count(*)` sau `LEFT JOIN orders`, người 0 đơn ra 0 hay 1? Đếm cột nào thì đúng?
</details>

#### A09. Khách có giá trị đơn cao hơn trung bình thành phố

Khách có **giá trị đơn trung bình** (đơn paid / shipped) cao hơn giá trị đơn trung bình của **thành phố họ** (`customers.city`, bỏ khách không có city). Trả 20 khách chênh lệch nhiều nhất.

**Bảng cần dùng:** `customers` (`id`, `full_name`, `city`) · `orders` (`id`, `customer_id`, `status`) · `order_items` (`order_id`, `quantity`, `unit_price`)  
**Trọng tâm:** CTE nhiều tầng; so mỗi dòng với trung bình nhóm (window `avg() OVER (PARTITION BY city)` hoặc JOIN với bảng trung bình).

<details><summary>Tự hỏi trước khi viết</summary>

- "Giá trị đơn" là tổng của một đơn → phải tính ở grain đơn trước. Có bao nhiêu tầng gộp?
- Trung bình thành phố tính theo đơn hay theo khách? Hai cách khác nhau thế nào? Chọn một và ghi chú.
</details>

#### A10. Top 3 sản phẩm mỗi danh mục

Top 3 sản phẩm bán chạy nhất (theo **số lượng**, đơn paid / shipped) trong **mỗi danh mục con**.

**Bảng cần dùng:** `products` (`id`, `name`, `category_id`) · `order_items` (`order_id`, `product_id`, `quantity`) · `orders` (`id`, `status`) · `categories` (`id`, `name`)  
**Trọng tâm:** `ROW_NUMBER` / `RANK` / `DENSE_RANK` + `PARTITION BY`.

<details><summary>Tự hỏi trước khi viết</summary>

- Nếu hạng 3 và 4 bằng số lượng: `ROW_NUMBER`, `RANK`, `DENSE_RANK` mỗi hàm trả mấy dòng cho danh mục đó? Đề kinh doanh nên chọn cái nào? Ghi chú lựa chọn.
- Vì sao không lọc `rn <= 3` ở `WHERE` cùng tầng được?
</details>

#### A11. Tăng trưởng theo tháng

Doanh thu từng tháng năm 2025, kèm doanh thu tháng trước và % tăng trưởng so với tháng trước. Tháng 01/2025 so với tháng 12/2024.

**Bảng cần dùng:** `orders` (`id`, `status`, `created_at`) · `order_items` (`order_id`, `quantity`, `unit_price`)  
**Trọng tâm:** `LAG`.

<details><summary>Tự hỏi trước khi viết</summary>

- Nếu chỉ lọc dữ liệu năm 2025 rồi `LAG`, tháng 1 nhận gì? Muốn tháng 1 so được với 12/2024 thì lọc ở tầng nào?
- Tháng trước bằng 0 thì sao?
</details>

#### A12. Lũy kế theo ngày

Doanh thu từng ngày tháng 12/2025 và doanh thu **lũy kế** từ đầu tháng tới ngày đó.

**Bảng cần dùng:** `orders` (`id`, `status`, `created_at`) · `order_items` (`order_id`, `quantity`, `unit_price`)  
**Trọng tâm:** `SUM() OVER (ORDER BY ...)`.

<details><summary>Tự hỏi trước khi viết</summary>

- `sum(...) OVER (ORDER BY ngày)` mặc định dùng khung `RANGE` — có khác `ROWS` khi các ngày không trùng nhau không? Khi nào khác?
- Ngày không có đơn nào thì có xuất hiện trong kết quả không? Muốn có thì dùng gì (`generate_series`)?
</details>

#### A13. Giá cao thứ hai

Giá **cao thứ hai** trong mỗi danh mục con (giá khác nhau, không phải sản phẩm thứ hai). Danh mục chỉ có một mức giá thì trả NULL.

**Bảng cần dùng:** `products` (`category_id`, `price`) · `categories` (`id`, `name`)  
**Trọng tâm:** bài "lương cao thứ hai" kinh điển.

<details><summary>Tự hỏi trước khi viết</summary>

- Cách 1: `max(price) WHERE price < max của danh mục`. Cách 2: `DENSE_RANK() = 2`. Cách nào tự trả NULL cho danh mục chỉ có một giá, cách nào làm mất luôn danh mục đó?
- Thêm câu "cao thứ N" tổng quát thì cách nào dễ đổi hơn?
</details>

#### A14. Tỷ trọng danh mục con trong danh mục gốc

Doanh thu năm 2025 của từng danh mục con và **% đóng góp** vào doanh thu danh mục gốc của nó. Tổng % trong mỗi danh mục gốc phải bằng 100.

**Bảng cần dùng:** `order_items` (`order_id`, `product_id`, `quantity`, `unit_price`) · `orders` (`id`, `status`, `created_at`) · `products` (`id`, `category_id`) · `categories` (`id`, `name`, `parent_id`) — dùng 2 lần  
**Trọng tâm:** `x / sum(x) OVER (PARTITION BY gốc)`, window trên kết quả `GROUP BY`.

<details><summary>Tự hỏi trước khi viết</summary>

- `sum(sum(...)) OVER (...)` nghĩa là gì, hợp lệ ở tầng nào?
- Làm sao tự kiểm "tổng bằng 100"?
</details>

#### A15. Trung bình trượt 7 ngày

Doanh thu từng ngày tháng 12/2025 kèm **trung bình 7 ngày gần nhất** (gồm cả ngày đó). 6 ngày đầu tháng phải tính cả dữ liệu cuối tháng 11.

**Bảng cần dùng:** `orders` (`id`, `status`, `created_at`) · `order_items` (`order_id`, `quantity`, `unit_price`)  
**Trọng tâm:** `AVG() OVER (ORDER BY ngày ROWS BETWEEN 6 PRECEDING AND CURRENT ROW)`.

<details><summary>Tự hỏi trước khi viết</summary>

- Giống A11: lọc tháng 12 ở tầng nào để ngày 1–6 vẫn thấy dữ liệu tháng 11?
- Nếu có ngày không có đơn, `ROWS 6 PRECEDING` còn là "7 ngày" không? `RANGE BETWEEN interval '6 days' PRECEDING` khác gì?
</details>

#### A16. Đơn lớn nhất mỗi ngày

Mỗi ngày tháng 12/2025: đơn có giá trị lớn nhất (id đơn, khách, giá trị). Viết hai cách: `DISTINCT ON` và `ROW_NUMBER`.

**Bảng cần dùng:** `orders` (`id`, `customer_id`, `status`, `created_at`) · `order_items` (`order_id`, `quantity`, `unit_price`)  
**Trọng tâm:** "dòng đứng đầu mỗi nhóm".

<details><summary>Tự hỏi trước khi viết</summary>

- `DISTINCT ON (x)` bắt buộc `ORDER BY` bắt đầu bằng gì?
- Vì sao `SELECT ngày, max(giá trị), id ... GROUP BY ngày` không lấy được id đơn tương ứng?
</details>

#### A17. Khoảng cách giữa hai đơn

Với khách có ít nhất 10 đơn: số ngày trung bình giữa hai đơn liên tiếp. Trả 10 khách mua **đều đặn nhất** (khoảng cách trung bình nhỏ nhất).

**Bảng cần dùng:** `orders` (`customer_id`, `created_at`)  
**Trọng tâm:** `LAG` theo từng khách (`PARTITION BY customer_id`), trừ timestamp.

<details><summary>Tự hỏi trước khi viết</summary>

- Đơn đầu tiên của mỗi khách có `LAG` = NULL — `avg` xử lý NULL thế nào?
- Trừ hai `timestamptz` ra kiểu gì? Đổi sang số ngày bằng cách nào (`extract(epoch from ...) / 86400`)?
</details>

#### A18. Nhân viên vượt trung bình phòng

Nhân viên có doanh số năm 2025 (đơn paid / shipped mình phụ trách) **cao hơn trung bình phòng mình**. Trả tên, phòng, doanh số, trung bình phòng, chênh lệch.

**Bảng cần dùng:** `employees` (`id`, `full_name`, `department`) · `orders` (`id`, `employee_id`, `status`, `created_at`) · `order_items` (`order_id`, `quantity`, `unit_price`)  
**Trọng tâm:** so với trung bình nhóm bằng window.

<details><summary>Tự hỏi trước khi viết</summary>

- Nhân viên doanh số 0 có nên tính vào trung bình phòng không? Câu của bạn đang tính hay không?
</details>

### Mức 3 — Bài kinh điển khó hơn

#### A19. Email trùng và xóa trùng

Tìm các nhóm khách **trùng email khi không phân biệt hoa thường**. Sau đó viết câu `DELETE` xóa bản trùng, giữ người có `id` nhỏ nhất — chạy trong `BEGIN; ... ROLLBACK;` để không mất dữ liệu.

**Bảng cần dùng:** `customers` (`id`, `email`, `created_at`); các cột trỏ tới khách: `orders.customer_id`, `logins.customer_id`, `customers.referred_by`  
**Trọng tâm:** `GROUP BY lower(email) HAVING`, `DELETE ... USING` / `ROW_NUMBER`.

<details><summary>Tự hỏi trước khi viết</summary>

- Trước khi xóa: các bản trùng có đơn, đăng nhập hay được ai `referred_by` trỏ tới không? Nếu có thì `DELETE` báo lỗi gì, và xử lý đúng nghiệp vụ là gì (gộp về bản giữ lại)?
- Làm sao kiểm số dòng bị xóa đúng bằng số bản trùng?
</details>

#### A20. Chuỗi ngày đăng nhập dài nhất

**Chuỗi ngày đăng nhập liên tiếp dài nhất** của mỗi khách trong quý 4/2025 (một ngày đăng nhập nhiều lần vẫn tính 1). Trả top 10: khách, độ dài chuỗi, ngày bắt đầu, ngày kết thúc.

**Bảng cần dùng:** `logins` (`customer_id`, `login_at`)  
**Trọng tâm:** gaps and islands.

<details><summary>Tự hỏi trước khi viết</summary>

- Bước 1 phải đưa dữ liệu về grain nào (khách, ngày) và loại trùng thế nào?
- Với các ngày liên tiếp 3, 4, 5 và `ROW_NUMBER` 1, 2, 3: hiệu `ngày - rn` ra gì? Ngày 7 (rn 4) ra gì?
- "Ngày" theo múi giờ nào? `login_at::date` dùng múi giờ của phiên.
</details>

#### A21. Retention theo cohort

Nhóm khách theo tháng đặt đơn **đầu tiên** (mọi trạng thái), năm 2025; với mỗi tháng: bao nhiêu khách, bao nhiêu % trong số đó đặt tiếp ít nhất một đơn ở **tháng kế tiếp**.

**Bảng cần dùng:** `orders` (`customer_id`, `created_at`)  
**Trọng tâm:** `min() ... GROUP BY`, JOIN theo tháng, `EXISTS`.

<details><summary>Tự hỏi trước khi viết</summary>

- Khách có đơn đầu tiên năm 2024 có thuộc cohort 2025 không?
- "Tháng kế tiếp" của cohort 12/2025 có dữ liệu không? Hiện thế nào cho trung thực?
</details>

#### A22. Sơ đồ tổ chức

Mỗi nhân viên: cấp (CEO = 1) và đường dẫn `Phạm Quốc Bảo > Trưởng phòng 2 > Nhân viên 6`. Sắp theo đường dẫn. Thêm: mỗi trưởng phòng quản lý (trực tiếp + gián tiếp) bao nhiêu người.

**Bảng cần dùng:** `employees` (`id`, `full_name`, `manager_id`)  
**Trọng tâm:** `WITH RECURSIVE`.

<details><summary>Tự hỏi trước khi viết</summary>

- Phần neo (anchor) là ai? Phần đệ quy JOIN cái gì với cái gì?
- Nếu dữ liệu lỡ có vòng (A quản lý B, B quản lý A) thì đệ quy dừng không? Chặn bằng cách nào?
</details>

#### A23. Bảng chéo trạng thái × quý

Số đơn theo **trạng thái** (dòng) × **quý năm 2025** (cột Q1–Q4), thêm cột tổng và dòng tổng.

**Bảng cần dùng:** `orders` (`status`, `created_at`)  
**Trọng tâm:** pivot bằng `FILTER`; dòng tổng bằng `GROUPING SETS` / `ROLLUP` hoặc `UNION ALL`.

<details><summary>Tự hỏi trước khi viết</summary>

- `ROLLUP` sinh dòng tổng với giá trị gì ở cột trạng thái? Đổi thành chữ "Tổng" thế nào?
</details>

#### A24. Trung vị so với trung bình

**Trung vị** giá trị đơn (paid / shipped) theo `shipping_city`, so với trung bình. Vì sao hai số khác nhau?

**Bảng cần dùng:** `orders` (`id`, `shipping_city`, `status`) · `order_items` (`order_id`, `quantity`, `unit_price`)  
**Trọng tâm:** `percentile_cont(0.5) WITHIN GROUP (ORDER BY ...)`.

<details><summary>Tự hỏi trước khi viết</summary>

- Phân phối giá trị đơn lệch về phía nào? Số nào phản ánh "đơn điển hình" tốt hơn?
- `percentile_cont` khác `percentile_disc` ở đâu?
</details>

#### A25. Sản phẩm hay mua cùng nhau

Trong các đơn tháng 12/2025: 10 **cặp sản phẩm** xuất hiện chung trong nhiều đơn nhất.

**Bảng cần dùng:** `order_items` (`order_id`, `product_id`) · `orders` (`id`, `created_at`) · `products` (`id`, `name`)  
**Trọng tâm:** self join `order_items` trên cùng `order_id`, tránh đếm cặp hai lần.

<details><summary>Tự hỏi trước khi viết</summary>

- `a.product_id <> b.product_id` và `a.product_id < b.product_id` khác nhau thế nào về số dòng?
- Vì sao phải giới hạn trong một tháng? Ước lượng số cặp nếu chạy trên cả 2,5 triệu dòng.
</details>

#### A26. Khách "ngủ đông"

Khách đã có đơn paid / shipped **trước 2025** nhưng **không có đơn nào** trong năm 2025. Đếm theo thành phố, kèm số tiền họ đã chi trước đó.

**Bảng cần dùng:** `customers` (`id`, `city`) · `orders` (`id`, `customer_id`, `status`, `created_at`) · `order_items` (`order_id`, `quantity`, `unit_price`)  
**Trọng tâm:** kết hợp `EXISTS` và `NOT EXISTS`.

<details><summary>Tự hỏi trước khi viết</summary>

- "Không có đơn nào trong 2025" — đơn hủy có tính là "có đơn" không? Ghi chú lựa chọn.
- Khách không có city gom vào đâu?
</details>

#### A27. Hiệu quả giới thiệu

Mỗi người giới thiệu (`referred_by`): giới thiệu bao nhiêu người, bao nhiêu người trong số đó đã có ít nhất một đơn paid / shipped, tỷ lệ chuyển đổi. Top 10 theo số người đã mua.

**Bảng cần dùng:** `customers` (`id`, `full_name`, `referred_by`) — dùng 2 lần: người giới thiệu và người được giới thiệu · `orders` (`customer_id`, `status`)  
**Trọng tâm:** self join `customers` + `EXISTS`.

<details><summary>Tự hỏi trước khi viết</summary>

- JOIN `customers` với `orders` để đếm người đã mua sẽ nhân dòng thế nào? Đếm ra sao cho đúng?
</details>

#### A28. Đối soát dữ liệu

Viết các câu kiểm tra toàn vẹn — kết quả đúng là **0 dòng** ở mỗi câu:
1. Đơn paid / shipped / refunded mà không có payment.
2. Payment mà số tiền khác tổng `order_items` của đơn.
3. Đơn pending / cancelled mà lại có payment.
4. Đơn không có dòng hàng nào.

**Bảng cần dùng:** `orders` (`id`, `status`) · `order_items` (`order_id`, `quantity`, `unit_price`) · `payments` (`order_id`, `amount`)  
**Trọng tâm:** kiểu câu dùng hằng ngày khi điều tra lỗi dữ liệu thật.

<details><summary>Tự hỏi trước khi viết</summary>

- So sánh số tiền kiểu `numeric` có cần lo sai số như `double` không?
- Một đơn có thể có hai payment (trả góp) không? Câu số 2 của bạn có còn đúng nếu có?
</details>

#### A29. Tháng đỉnh của mỗi năm

Với mỗi năm 2023, 2024, 2025: tháng có doanh thu cao nhất và doanh thu tháng đó, kèm doanh thu cả năm và % tháng đỉnh trên cả năm.

**Bảng cần dùng:** `orders` (`id`, `status`, `created_at`) · `order_items` (`order_id`, `quantity`, `unit_price`)  
**Trọng tâm:** gộp hai tầng (tháng → năm), window trên kết quả gộp.

<details><summary>Tự hỏi trước khi viết</summary>

- Cần một hay hai lần `GROUP BY`? Window có thay được lần thứ hai không?
</details>

#### A30. Phân nhóm khách RFM

Chấm điểm khách đã mua (đơn paid / shipped) theo **R**ecency (đơn gần nhất cách 01/01/2026 bao lâu), **F**requency (số đơn), **M**onetary (tổng chi), mỗi tiêu chí chia 4 nhóm bằng `NTILE(4)` (4 = tốt nhất). Đếm số khách mỗi tổ hợp, và liệt kê 10 khách "VIP" có R = F = M = 4 chi nhiều nhất.

**Bảng cần dùng:** `customers` (`id`, `full_name`) · `orders` (`id`, `customer_id`, `status`, `created_at`) · `order_items` (`order_id`, `quantity`, `unit_price`)  
**Trọng tâm:** `NTILE`, chiều sắp xếp ngược nhau giữa các tiêu chí.

<details><summary>Tự hỏi trước khi viết</summary>

- Với Recency, "tốt" là số ngày nhỏ — `ORDER BY` chiều nào để nhóm 4 là tốt nhất?
- `NTILE` chia khách đồng giá trị vào hai nhóm khác nhau được không? Có sao không?
</details>

## 6. Phần B — Tối ưu hiệu năng

### Cách làm mỗi bài

1. `\timing on`, chạy câu gốc bằng `EXPLAIN (ANALYZE, BUFFERS)`. Ghi lại: thời gian, node chính (Seq Scan / Index Scan / Bitmap…), `rows` ước lượng so với thật, `Buffers: shared hit / read`.
2. **Đoán** nguyên nhân chậm và cách sửa trước khi làm.
3. Sửa (thêm index / viết lại câu), chạy `ANALYZE <bảng>` nếu vừa tạo index, đo lại.
4. Ghi cái giá: kích thước index (`\di+`), ghi chậm hơn bao nhiêu nếu đo được.

Đọc plan: xem lại [mục 15 Databases](../../src/15_Databases/README.md) và [cheatsheet mục 05](../../src/05_Database_Fundamentals/CHEATSHEET.md).

### Tư duy khi tối ưu

- **Đo trước, đoán sau**: không thêm index theo cảm giác. Câu chậm vì đọc nhiều (Seq Scan trên bảng lớn), vì ước lượng sai (rows dự kiến lệch xa thật → chọn sai kiểu JOIN), hay vì sắp xếp / hash tràn ra đĩa (`external merge`, `Batches > 1`)?
- **Index giúp khi lọc ra ít dòng**. Lọc ra 30% bảng thì Seq Scan thường rẻ hơn; planner tự biết, đừng ép.
- **Composite index**: cột so sánh bằng (`=`) đứng trước, cột khoảng (`<`, `>`) hoặc cột sắp xếp đứng sau. Index `(a, b)` dùng được cho `WHERE a = ?`, không dùng được (hiệu quả) cho `WHERE b = ?`.
- **Câu phải "sargable"**: bọc cột trong hàm / ép kiểu (`created_at::date`, `lower(email)`) làm index thường trên cột đó vô dụng → viết lại điều kiện, hoặc index biểu thức.
- **Mỗi index có giá**: INSERT / UPDATE chậm hơn, tốn đĩa, tốn RAM cache.

### Bài tập

| Mã | Câu gốc | Hướng suy nghĩ |
|---|---|---|
| B01 | 20 đơn mới nhất của khách 123: `SELECT * FROM orders WHERE customer_id = 123 ORDER BY created_at DESC LIMIT 20;` | Index nào phục vụ cả lọc lẫn sắp xếp để không cần node Sort? |
| B02 | Số đơn ngày 01/12/2025: `SELECT count(*) FROM orders WHERE created_at::date = '2025-12-01';` (tạo index trên `created_at` trước) | Vì sao index không được dùng? Viết lại bằng khoảng nửa mở |
| B03 | `SELECT * FROM customers WHERE lower(email) = 'user12@mail.vn';` | Index `UNIQUE` sẵn có trên `email` có giúp không? Index biểu thức; cân nhắc kiểu `citext` |
| B04 | `SELECT sum(quantity) FROM order_items WHERE product_id = 77;` | Khóa chính `(order_id, product_id)` dùng được không? Vì sao PostgreSQL không tự index khóa ngoại, và khi `DELETE FROM products` thì thiếu index này gây hậu quả gì? |
| B05 | Trang 25.001 (mỗi trang 20) của đơn đã giao: `... WHERE status = 'shipped' ORDER BY id LIMIT 20 OFFSET 500000;` | Keyset pagination: `WHERE id > :id_cuối_trang_trước`. So thời gian trang 1 và trang sâu ở cả hai cách |
| B06 | Nhân viên không phụ trách đơn nào: `SELECT * FROM employees WHERE id NOT IN (SELECT employee_id FROM orders);` | Trả bao nhiêu dòng? Đúng chưa? Sửa cho đúng rồi cho nhanh |
| B07 | Job dọn đơn chạy mỗi phút: `SELECT id FROM orders WHERE status = 'pending' AND created_at < now() - interval '3 days';` | Partial index `WHERE status = 'pending'` — so kích thước với index đầy đủ `(status, created_at)` |
| B08 | Doanh thu theo ngày tháng 12/2025 từ `orders` + `order_items` | Cho bảng `order_items` chạy **index-only scan**: `INCLUDE`, `VACUUM`, cột `Heap Fetches` |
| B09 | `SELECT * FROM orders WHERE customer_id = 123 OR employee_id = 15;` | Hai index riêng → `BitmapOr`; so với viết `UNION`. Khi nào `OR` làm hỏng index? |
| B10 | Tìm sản phẩm: `SELECT * FROM products WHERE name ILIKE '%phẩm 19%';` (thử trên `customers.full_name ILIKE '%Hùng%'` cho bảng lớn) | B-tree không giúp `LIKE '%...'` — extension `pg_trgm` + GIN |
| B11 | `SELECT count(*) FROM orders WHERE status = 'shipped' AND created_at >= '2025-12-01' AND created_at < '2026-01-01';` | Tạo lần lượt `(created_at, status)` và `(status, created_at)`, so plan và buffers. Quy tắc thứ tự cột |
| B12 | Doanh thu năm 2025 theo danh mục gốc (JOIN 4 bảng) | Đọc plan: Hash Join, `Batches`, `Memory Usage`. Thử `SET work_mem = '4MB'` rồi `'256MB'` trong phiên, so sánh |
| B13 | Thống kê cũ: `CREATE TABLE orders_copy (LIKE orders) WITH (autovacuum_enabled = off);` → `INSERT ... SELECT * FROM orders;` → `EXPLAIN ANALYZE SELECT * FROM orders_copy WHERE status = 'pending';` | So `rows` ước lượng với thật trước và sau `ANALYZE orders_copy`. Vì sao ước lượng sai làm chọn sai plan? Xóa bảng sau khi xong |
| B14 | `SELECT count(*) FROM order_items;` chạy mỗi lần mở trang thống kê | Vì sao `count(*)` trong PostgreSQL phải quét (MVCC)? Ước lượng nhanh bằng `pg_class.reltuples` — khi nào chấp nhận được? |
| B15 | Số đơn của 1.000 khách đầu bằng subquery trong `SELECT`: `SELECT c.id, (SELECT count(*) FROM orders o WHERE o.customer_id = c.id) FROM customers c WHERE c.id <= 1000;` | Đo khi **chưa** và **đã** có index `orders(customer_id)`; so với `LEFT JOIN ... GROUP BY` và `LATERAL`. Đây là dạng N+1 ngay trong SQL |

## 7. Phần C — Đoán kết quả (bẫy hay gặp)

Ghi dự đoán **trước**, rồi mới chạy. Mỗi câu hỏi kèm "vì sao".

| Mã | Câu | Đoán gì |
|---|---|---|
| C01 | `SELECT NULL = NULL, NULL IS NULL, NULL <> 1, NULL AND false, NULL OR true;` | Giá trị từng cột |
| C02 | `SELECT count(*), count(city), count(DISTINCT city) FROM customers;` | Ba số khác nhau thế nào |
| C03 | `SELECT 7 / 2, 7 / 2.0, 7::numeric / 2, -7 / 2;` | Kết quả từng phép chia |
| C04 | `SELECT count(*) FROM customers WHERE city <> 'Hà Nội';` cộng `... WHERE city = 'Hà Nội'` có bằng tổng số khách không? | Thiếu những ai |
| C05 | So `SELECT count(*) FROM customers c LEFT JOIN orders o ON o.customer_id = c.id AND o.status = 'cancelled';` với cùng câu nhưng `o.status = 'cancelled'` đặt ở `WHERE` | Hai số, vì sao khác |
| C06 | `SELECT count(*) FROM employees WHERE id NOT IN (SELECT employee_id FROM orders);` so với `... NOT IN (SELECT employee_id FROM orders WHERE employee_id IS NOT NULL)` | Số dòng mỗi câu |
| C07 | `SELECT count(*) FROM orders WHERE created_at BETWEEN '2025-12-01' AND '2025-12-31';` so với khoảng nửa mở `>= '2025-12-01' AND < '2026-01-01'` | Thiếu những đơn nào |
| C08 | `SELECT sum(x), avg(x), count(x), count(*) FROM (VALUES (10), (NULL), (20)) t(x);` | `avg` là 10 hay 15 |
| C09 | `SELECT city, full_name, count(*) FROM customers GROUP BY city;` | Chạy được không, lỗi gì, vì sao (MySQL cũ thì sao) |
| C10 | `SELECT count(*) FROM (SELECT city FROM customers UNION SELECT shipping_city FROM orders) t;` so với `UNION ALL` | Hai số chênh nhau cỡ nào |
| C11 | `SELECT sum(p.amount) FROM orders o JOIN order_items i ON i.order_id = o.id JOIN payments p ON p.order_id = o.id WHERE o.id = 1;` so với `SELECT sum(amount) FROM payments WHERE order_id = 1;` | Vì sao số thứ nhất lớn hơn (fan-out) |
| C12 | `SELECT round(2.5), round(3.5), round(2.5::float8), round(3.5::float8), round(-2.5);` | Làm tròn numeric và double khác nhau thế nào |
| C13 | `SELECT d, sum(x) OVER (ORDER BY d) FROM (VALUES (1, 10), (1, 20), (2, 5)) t(d, x);` so với thêm `ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW` | Giá trị cột lũy kế ở hai dòng `d = 1` |
| C14 | `SELECT id FROM orders LIMIT 5;` chạy hai lần, rồi chạy sau khi `UPDATE` vài đơn đầu | Thứ tự có được đảm bảo không |
| C15 | `SELECT '2025-12-31 23:30:00+00'::timestamptz::date;` trong phiên múi giờ `Asia/Ho_Chi_Minh`, rồi `SET timezone = 'UTC';` chạy lại | Ngày nào trong mỗi lần |
| C16 | `SELECT coalesce(NULL, 0) + 1, NULLIF(5, 5), 10 / NULLIF(0, 0);` | Có lỗi chia cho 0 không |
| C17 | `SELECT DISTINCT ON (customer_id) customer_id, id, created_at FROM orders WHERE customer_id <= 3 ORDER BY customer_id, created_at DESC;` | Lấy ra đơn nào của mỗi khách |
| C18 | `SELECT 'abc' < 'abd', 'Z' < 'a', '10' < '9', 10 < 9;` | So sánh chuỗi và số |

## 8. Phần D — Câu hỏi lý thuyết khi phỏng vấn

Trả lời bằng lời của mình (2–5 câu mỗi ý, có ví dụ từ bộ dữ liệu này hoặc TicketHub nếu được). Lý thuyết nằm ở [mục 05](../../src/05_Database_Fundamentals/CHEATSHEET.md), [06–07 EF Core](../../src/07_EFCore_Advanced/CHEATSHEET.md) và [mục 15](../../src/15_Databases/CHEATSHEET.md).

**Truy vấn**
1. `WHERE` khác `HAVING` thế nào? Thứ tự chạy logic của một câu `SELECT`?
2. Các loại JOIN (INNER, LEFT, RIGHT, FULL, CROSS, SELF). `LEFT JOIN` rồi lọc bảng phải ở `WHERE` thì chuyện gì xảy ra?
3. `UNION` khác `UNION ALL`? Cái nào nhanh hơn, vì sao?
4. `IN` / `EXISTS` / `JOIN` khác nhau thế nào? Vì sao `NOT IN` nguy hiểm khi có NULL?
5. `count(*)`, `count(1)`, `count(cột)`, `count(DISTINCT cột)` khác nhau thế nào?
6. NULL trong SQL: so sánh, `ORDER BY`, aggregate, `UNIQUE` xử lý NULL ra sao?
7. Subquery, CTE, bảng tạm (temp table) — khi nào dùng cái nào? CTE trong PostgreSQL 12+ có bị "materialize" không?
8. Window function khác `GROUP BY` ở đâu? `ROW_NUMBER` / `RANK` / `DENSE_RANK` khác nhau thế nào?
9. `DELETE`, `TRUNCATE`, `DROP` khác nhau thế nào (log, rollback, trigger, reset identity)?

**Thiết kế**
10. Khóa chính vs `UNIQUE`; khóa tự nhiên vs khóa thay thế (surrogate); `int` tự tăng vs UUID (v4 vs v7) làm khóa chính.
11. Chuẩn hóa 1NF, 2NF, 3NF bằng ví dụ. Khi nào nên phi chuẩn hóa (ví dụ `unit_price` lưu trong `order_items`)?
12. Khóa ngoại có làm chậm không? Có nên luôn dùng không? `ON DELETE CASCADE` khi nào nguy hiểm?
13. View vs materialized view — khi nào dùng, làm mới materialized view thế nào?
14. Stored procedure / function: nên đặt logic nghiệp vụ trong database không?

**Index và hiệu năng**
15. Index là gì, B-tree hoạt động thế nào? Vì sao không index mọi cột?
16. Composite index và quy tắc cột bên trái (leftmost prefix). Thứ tự cột chọn thế nào?
17. Covering index / index-only scan; `INCLUDE`.
18. Clustered vs non-clustered index (SQL Server); PostgreSQL lưu bảng thế nào (heap) và `CLUSTER` làm gì?
19. Khi nào có index mà không được dùng (hàm trên cột, ép kiểu, `LIKE '%x'`, lọc ra quá nhiều dòng, thống kê cũ)?
20. Đọc execution plan: Seq Scan, Index Scan, Index Only Scan, Bitmap Heap Scan; Nested Loop, Hash Join, Merge Join — mỗi cái hợp khi nào?
21. Phân trang `OFFSET` vs keyset — cái giá của mỗi cách.
22. N+1 query là gì, phát hiện và sửa thế nào (trong ORM và trong SQL)?
23. Partitioning vs sharding; read replica — giải quyết vấn đề gì, cái giá là gì?

**Transaction và đồng thời**
24. ACID là gì, mỗi chữ cái bằng một ví dụ.
25. Các mức isolation và hiện tượng mỗi mức chặn được (dirty read, non-repeatable read, phantom read, lost update). Mặc định của PostgreSQL và SQL Server?
26. MVCC trong PostgreSQL: vì sao đọc không chặn ghi? `VACUUM` để làm gì?
27. Optimistic vs pessimistic locking (`xmin` / rowversion vs `SELECT ... FOR UPDATE`) — chọn khi nào?
28. Deadlock là gì, database xử lý thế nào, phòng tránh ra sao?
29. SQL injection là gì, vì sao câu tham số hóa chặn được?

## 9. Gợi ý thứ tự

| Buổi | Nội dung | Thời lượng |
|---|---|---|
| 1 | Đọc mục 3 (tư duy), làm A01–A06, C01–C06 | 90′ |
| 2 | A07–A12 (window function — phần hay bị hỏi nhất), C07–C13 | 120′ |
| 3 | A13–A18, C14–C18 | 120′ |
| 4 | A19–A24 | 120′ |
| 5 | A25–A30 | 120′ |
| 6 | B01–B08 | 120′ |
| 7 | B09–B15 | 120′ |
| 8 | Phần D: tự trả lời, rồi nhờ chấm | 90′ |

Sát ngày phỏng vấn: làm lại các bài từng sai, lần này bấm giờ 10–15 phút mỗi bài như vòng live coding.
