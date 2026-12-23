# Mục 4: Git Nâng Cao & Giao Thức HTTP/HTTPS

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → General Development Skills (Git, HTTP) · Kế hoạch TECH: buổi #4
>
> Tra nhanh: [CHEATSHEET.md](CHEATSHEET.md)

## 1. Mục tiêu bài học (Why & What)

- **Vấn đề giải quyết**:
  - Nắm vững bản chất kiến trúc đồ thị DAG (Directed Acyclic Graph) và các con trỏ commit trong Git để kiểm soát lịch sử dự án.
  - Phân biệt ranh giới sử dụng giữa `git merge` và `git rebase`, đồng thời hiểu cơ chế cất giữ tạm thời thay đổi bằng `git stash`.
  - Hiểu giao thức nền tảng của Web API (HTTP/HTTPS): cấu trúc bản tin Request/Response, tính chất An toàn (Safe) và Bất biến (Idempotent) của HTTP Methods, chuẩn mã phản hồi (Status Codes), các HTTP Headers quan trọng (`Content-Type`, `Authorization`, `Cache-Control`, CORS) và cơ chế bắt tay TLS/SSL.
  - Xây dựng repository với `README.md`, `.gitignore` chuẩn .NET và chuỗi 5 commit sạch (Clean Git History); thực hành gọi API công khai bằng Postman.

- **Vị trí trong lộ trình (`aspnet-core.pdf`)**:
  - Là chặng chốt hạ của nhóm kiến thức nền tảng đầu tiên: *C# Basics, .NET CLI, Git, HTTP*.
  - Là nền tảng trực tiếp để bước sang xây dựng RESTful Web API trong ASP.NET Core, viết Middleware xử lý HTTP context và phối hợp làm việc nhóm qua Git Flow / Trunk-based Development.

---

## 2. Bản chất kỹ thuật & Cơ chế bên dưới (Under the Hood)

### A. Bản chất kiến trúc Git: Đồ thị DAG & Cơ chế dịch chuyển con trỏ

- **Git Object Model**:
  - Git lưu dữ liệu dưới dạng các đối tượng (objects), trong đó commit đại diện cho snapshot của trạng thái repository tại một thời điểm.
  - **Blob**: Lưu trữ nội dung file.
  - **Tree**: Đại diện cho cấu trúc thư mục, ánh xạ tên file với Blob hoặc Sub-tree.
  - **Commit**: Chứa tham chiếu tới Root Tree, metadata tác giả, thông điệp commit và tham chiếu tới các commit cha (Parent Commits).
  - **HEAD & Branch**:
    - Branch về bản chất là một con trỏ nhẹ trỏ tới một commit.
    - `HEAD` xác định branch hoặc commit hiện tại mà bạn đang làm việc.

- **Merge vs. Rebase (Bản chất kỹ thuật)**:
  - **Fast-Forward Merge**:
    - Xảy ra khi branch đích có thể tiến thẳng tới commit mới của branch nguồn mà không cần hợp nhất hai nhánh có lịch sử phân kỳ.
    - Git chỉ dịch chuyển con trỏ branch, không tạo Merge Commit.
  - **3-Way Merge (`git merge`)**:
    - Sử dụng ba điểm: commit của branch hiện tại, commit của branch được merge và Common Ancestor (tổ tiên chung gần nhất).
    - Có thể tạo một Merge Commit mới với hai commit cha.
    - **Đặc điểm**: Bảo toàn lịch sử phân nhánh thực tế, nhưng đồ thị Git có thể phức tạp hơn.
  - **Rebase (`git rebase`)**:
    - Lấy các commit của branch tính năng kể từ điểm phân nhánh, rồi phát lại (replay) chúng trên commit mới của branch đích.
    - Các commit được phát lại sẽ có mã hash mới vì nội dung/metadata của commit thay đổi.
    - **Đặc điểm**: Tạo lịch sử tuyến tính (Linear History), nhưng viết lại lịch sử commit.

- **Cơ chế ngăn xếp của `git stash`**:
  - Lưu tạm thời các thay đổi chưa commit, thường bao gồm thay đổi trong Working Directory và Staging Area, vào vùng lưu trữ `refs/stash`.
  - Giúp làm sạch Working Directory để chuyển branch hoặc xử lý công việc khác mà không cần commit phần code đang viết dở.

### B. Giao thức HTTP/HTTPS & Web Semantics

- **Kiến trúc Client - Server & bản chất Stateless**:
  - HTTP là giao thức theo mô hình request/response.
  - HTTP có tính Stateless: mỗi request độc lập về mặt giao thức; server không tự động duy trì trạng thái nghiệp vụ của client giữa các request.
  - Khi cần duy trì trạng thái hoặc danh tính, ứng dụng thường sử dụng Cookie, Session hoặc Token.

- **HTTP Methods & thuộc tính cốt lõi (RFC 9110)**:

  | Method | Mô tả công việc | Safe (An toàn)? | Idempotent (Bất biến)? | Vị trí dữ liệu truyền |
  | :--- | :--- | :---: | :---: | :--- |
  | **GET** | Truy xuất tài nguyên | Có | Có | Query String / URL path |
  | **POST** | Tạo tài nguyên hoặc kích hoạt tác vụ | Không | Không (mặc định) | Request Body |
  | **PUT** | Thay thế toàn bộ trạng thái tài nguyên | Không | Có | Request Body |
  | **PATCH** | Cập nhật một phần tài nguyên | Không | Không nhất thiết | Request Body |
  | **DELETE** | Xóa tài nguyên được chỉ định | Không | Có | URL path |

  > **Ghi chú:**
  > - **Safe**: Request không được thiết kế để thay đổi trạng thái tài nguyên trên server.
  > - **Idempotent**: Thực hiện cùng một request một hoặc nhiều lần có cùng hiệu ứng dự kiến lên trạng thái tài nguyên trên server.
  > - PATCH không mặc định là non-idempotent; tính idempotent phụ thuộc vào semantics của patch document và cách server xử lý.

- **Phân loại Status Codes**:
  - **`2xx (Success)`**:
    - `200 OK`: Request được xử lý thành công.
    - `201 Created`: Tài nguyên mới được tạo thành công.
    - `204 No Content`: Request thành công nhưng không trả về response body.
  - **`3xx (Redirection)`**:
    - `301 Moved Permanently`: Tài nguyên đã được chuyển vĩnh viễn.
    - `302 Found`: Chuyển hướng tạm thời.
    - `304 Not Modified`: Có thể sử dụng bản cache hiện có.
  - **`4xx (Client Error)`**:
    - `400 Bad Request`: Request không hợp lệ.
    - `401 Unauthorized`: Chưa xác thực hoặc thông tin xác thực không hợp lệ.
    - `403 Forbidden`: Server hiểu request nhưng từ chối cấp quyền truy cập.
    - `404 Not Found`: Không tìm thấy tài nguyên.
    - `409 Conflict`: Request xung đột với trạng thái hiện tại của tài nguyên.
  - **`5xx (Server Error)`**:
    - `500 Internal Server Error`: Lỗi nội bộ server.
    - `502 Bad Gateway`: Gateway nhận response không hợp lệ từ upstream server.
    - `503 Service Unavailable`: Server tạm thời không thể xử lý request.

- **HTTP Headers cốt lõi**:
  - `Content-Type`: Cho biết kiểu dữ liệu của message body, ví dụ `application/json`.
  - `Authorization`: Mang thông tin xác thực, phổ biến là `Bearer <JWT_TOKEN>`.
  - `Cache-Control`: Điều khiển hành vi cache, ví dụ `no-cache`, `no-store`, `max-age=3600`.
  - `Access-Control-Allow-Origin`: Response header do server gửi để khai báo origin được phép truy cập tài nguyên qua cơ chế CORS của trình duyệt.

- **Bản chất HTTPS (Bảo mật bằng TLS)**:
  - HTTPS là HTTP được truyền qua kết nối được bảo vệ bởi TLS (Transport Layer Security).
  - Trong TLS Handshake, client và server thương lượng tham số bảo mật, server cung cấp chứng chỉ để client xác thực danh tính, sau đó hai bên thiết lập khóa phiên.
  - Dữ liệu ứng dụng được bảo vệ bằng mã hóa đối xứng; mật mã bất đối xứng và cơ chế trao đổi khóa hỗ trợ xác thực, thiết lập khóa an toàn tùy phiên bản TLS và cipher suite.

---

## 3. Code & Quy Trình Thực Hành (Code & Verify)

### A. Kịch bản 1: Xây dựng chuỗi 5 Commit sạch bằng Git CLI

Thực hiện trực tiếp trên CMD tại thư mục `learning-notes` để thiết lập chuỗi commit theo Conventional Commits.

```cmd
:: 1. Kiểm tra trạng thái hiện tại
git status

:: Commit 1: Khởi tạo file .gitignore chuẩn cho .NET
dotnet new gitignore
git add .gitignore
git commit -m "chore: add .gitignore for dotnet solution"

:: Commit 2: Thêm tài liệu tổng quan repository
git add README.md
git commit -m "docs: add root readme outlining roadmap progress"

:: Commit 3: Cập nhật mã nguồn và tài liệu Mục 1 (C# Basics)
git add src/01_CSharp_Basics
git commit -m "feat(basics): implement 5 foundational csharp concepts and notes"

:: Commit 4: Cập nhật mã nguồn và tài liệu Mục 2 (LINQ & Async)
git add src/02_Linq_Async
git commit -m "feat(linq-async): add linq deferred execution and async await deep dive"

:: Commit 5: Cập nhật cấu trúc 3 project Mục 3 (.NET CLI)
git add src/03_DotnetCli_MultiProject
git commit -m "feat(cli-multiproject): organize 3-project solution architecture with tests"

:: Kiểm tra lịch sử commit
git log --oneline -n 5
```

### B. Kịch bản 2: Thực hành Git nâng cao (Branch, Stash, Merge, Rebase)

```cmd
:: 1. Tạo và chuyển sang branch tính năng mới
git switch -c feature/http-demo

:: 2. Thử nghiệm git stash khi đang làm việc dở
echo Dang viet do dang... >> temp.txt
git status
git stash push -u -m "Luu tam cong viec dang lam tren branch feature"
:: -u: cat ca file chua track (temp.txt moi tao); thieu -u thi temp.txt van nam lai
git status

:: 3. Lấy lại công việc từ stash
git stash pop
del temp.txt

:: 4. Tạo commit trên branch tính năng
git add src/04_Git_Http_Protocol/
git commit -m "feat(http): document git internals and http specifications"

:: 5. Rebase branch tính năng lên đầu branch main
git switch main
git pull origin main
git switch feature/http-demo
git rebase main

:: 6. Fast-Forward Merge vào main
git switch main
git merge feature/http-demo
git branch -d feature/http-demo
```

### C. Kịch bản 3: Thực hành gọi Public API bằng Postman & kiểm chứng HTTP

Sử dụng API công khai **JSONPlaceholder** để kiểm tra ngữ nghĩa HTTP.

#### 1. GET - Lấy danh sách tài nguyên

- **Method**: `GET`
- **URL**: `https://jsonplaceholder.typicode.com/posts`
- **Kết quả mong đợi**: `200 OK`.
- **Kiểm tra**: Response header có `Content-Type: application/json; charset=utf-8`.

#### 2. POST - Tạo tài nguyên

- **Method**: `POST`
- **URL**: `https://jsonplaceholder.typicode.com/posts`
- **Headers**:
  - `Content-Type: application/json`
- **Body (raw JSON)**:

```json
{
  "title": "Kiem thu HTTP Protocol",
  "body": "Noi dung request tu Postman",
  "userId": 1
}
```

- **Kết quả mong đợi**: `201 Created`; response mô phỏng đối tượng vừa tạo với `id: 101`.
- **Lưu ý**: JSONPlaceholder là API giả lập; thao tác tạo không ghi dữ liệu bền vững vào database.

#### 3. DELETE - Xóa tài nguyên

- **Method**: `DELETE`
- **URL**: `https://jsonplaceholder.typicode.com/posts/1`
- **Kết quả mong đợi**: `200 OK` hoặc `204 No Content`, tùy response của dịch vụ.

> Lưu cấu hình các request vào `src/04_Git_Http_Protocol/postman/public-api-collection.json`.

---

## 4. Bẫy thường gặp & Best Practices (Gotchas)

### A. Git: Rebase và quản lý lịch sử

- **Bẫy sử dụng Rebase trên branch dùng chung (Golden Rule of Rebase)**:
  - Rebase tạo commit mới với hash mới, tức là viết lại lịch sử.
  - Nếu rebase branch công khai đã được chia sẻ với người khác (ví dụ `main`, `develop`), lịch sử local của các thành viên có thể phân kỳ và gây khó khăn khi đồng bộ.
  - **Best Practice**: Chỉ rebase branch cá nhân chưa được chia sẻ hoặc đã thống nhất quy trình rewrite history với cả nhóm. Không tùy tiện rebase branch dùng chung.

- **Bẫy quên xử lý Stash Conflict**:
  - `git stash pop` có thể phát sinh conflict nếu thay đổi trong stash không thể áp dụng sạch lên trạng thái hiện tại.
  - **Cách xử lý**: Kiểm tra `git status`, mở file conflict, giải quyết các conflict marker (`<<<<<<<`, `=======`, `>>>>>>>`), sau đó stage lại các file đã xử lý.
  - **Lưu ý**: Nếu `stash pop` xảy ra conflict, Git thường giữ lại stash entry để bạn có thể tiếp tục xử lý; kiểm tra bằng `git stash list` trước khi xóa stash.

### B. HTTP: Semantics và tính đúng đắn của API

- **Bẫy nhầm lẫn giữa PUT và PATCH**:
  - `PUT` được định nghĩa để tạo hoặc thay thế trạng thái của tài nguyên tại URI đích; với API cập nhật toàn bộ, client thường gửi representation đầy đủ.
  - `PATCH` áp dụng một tập thay đổi lên tài nguyên. Cấu trúc body phụ thuộc patch format mà API hỗ trợ, không bắt buộc phải là JSON Patch.
  - **Best Practice**: Xác định rõ contract của endpoint; không mặc định mọi API dùng PUT đều gán các field bị thiếu về `null` hoặc `0` nếu chưa xem implementation/contract.

- **Bẫy hiểu sai tính Idempotent của DELETE**:
  - Theo semantics HTTP, `DELETE` là Idempotent: gửi cùng request nhiều lần có cùng hiệu ứng dự kiến lên trạng thái tài nguyên.
  - Response của các lần gọi có thể khác nhau: lần đầu `200 OK`/`204 No Content`, lần sau `404 Not Found`.
  - Điều này không làm mất tính idempotent vì trạng thái cuối cùng của tài nguyên vẫn là không tồn tại.

- **Bẫy hiểu sai tính Idempotent của POST và PUT**:
  - `POST` không được định nghĩa là idempotent theo mặc định; gửi lặp lại có thể tạo nhiều tài nguyên hoặc kích hoạt tác vụ nhiều lần.
  - `PUT` là idempotent theo semantics HTTP: nhiều request giống nhau có cùng hiệu ứng dự kiến lên trạng thái tài nguyên.
  - **Lưu ý**: Idempotency của API thực tế còn phụ thuộc implementation, side effects và cơ chế idempotency key nếu có.

---

## 5. Câu hỏi tự vấn kiểm tra (Self-Check Q&A)

### A. Git: Branching & History

**Câu hỏi 1: Khi nào nên chọn `git merge --no-ff` thay vì Fast-Forward Merge mặc định?**

**Trả lời:**
- Khi muốn giữ lại ranh giới của một nhánh tính năng sau khi merge vào `main` hoặc `develop`.
- `--no-ff` buộc Git tạo Merge Commit ngay cả khi có thể Fast-Forward.
- Điều này giúp nhìn thấy lịch sử tích hợp của tính năng trên đồ thị Git và có thể revert toàn bộ merge bằng cách revert Merge Commit với lựa chọn mainline phù hợp.

### B. HTTP: Methods & Idempotency

**Câu hỏi 2: Tại sao `POST` không được coi là Idempotent theo mặc định, trong khi `PUT` lại là Idempotent?**

**Trả lời:**
- `POST` thường được dùng để tạo tài nguyên hoặc kích hoạt xử lý. Gửi cùng request nhiều lần có thể tạo nhiều tài nguyên hoặc thực hiện side effect nhiều lần.
- `PUT` có semantics tạo hoặc thay thế trạng thái tài nguyên tại URI xác định. Gửi cùng representation nhiều lần có cùng hiệu ứng dự kiến lên trạng thái tài nguyên.
- Idempotent nói về hiệu ứng lên trạng thái server, không yêu cầu response của mọi lần gọi phải giống hệt nhau.

### C. HTTPS: TLS & Certificate

**Câu hỏi 3: Tại sao chứng chỉ TLS trên server thường cần được cấp bởi Certificate Authority (CA) được client tin cậy thay vì tự ký (Self-signed)?**

**Trả lời:**
- Trình duyệt và hệ điều hành duy trì danh sách Root CA đáng tin cậy (Trust Store).
- Chứng chỉ server được xác thực thông qua chuỗi chứng chỉ dẫn tới một CA mà client tin tưởng, đồng thời phải vượt qua các bước kiểm tra như hostname và thời hạn hiệu lực.
- Chứng chỉ self-signed không tự động được client tin cậy. Nếu chưa được cài đặt/cấu hình tin cậy trước, client thường hiển thị cảnh báo hoặc từ chối kết nối.
- Mục đích của xác thực chứng chỉ là giúp client xác minh danh tính server và giảm nguy cơ bị tấn công Man-in-the-Middle (MITM).

---

## Phụ lục: Postman Collection

Tạo file `src/04_Git_Http_Protocol/postman/public-api-collection.json` và lưu nội dung dưới đây để Import vào Postman.

```json
{
  "info": {
    "name": "Public API Test - JSONPlaceholder",
    "schema": "https://schema.getpostman.com/json/collection/v2.1.0/collection.json"
  },
  "item": [
    {
      "name": "1. GET Posts",
      "request": {
        "method": "GET",
        "header": [],
        "url": {
          "raw": "https://jsonplaceholder.typicode.com/posts",
          "protocol": "https",
          "host": ["jsonplaceholder", "typicode", "com"],
          "path": ["posts"]
        }
      }
    },
    {
      "name": "2. POST Create New Post",
      "request": {
        "method": "POST",
        "header": [
          {
            "key": "Content-Type",
            "value": "application/json"
          }
        ],
        "body": {
          "mode": "raw",
          "raw": "{\n  \"title\": \"Kiem thu HTTP Protocol\",\n  \"body\": \"Noi dung goi tu Postman\",\n  \"userId\": 1\n}"
        },
        "url": {
          "raw": "https://jsonplaceholder.typicode.com/posts",
          "protocol": "https",
          "host": ["jsonplaceholder", "typicode", "com"],
          "path": ["posts"]
        }
      }
    },
    {
      "name": "3. DELETE Post by ID",
      "request": {
        "method": "DELETE",
        "header": [],
        "url": {
          "raw": "https://jsonplaceholder.typicode.com/posts/1",
          "protocol": "https",
          "host": ["jsonplaceholder", "typicode", "com"],
          "path": ["posts", "1"]
        }
      }
    }
  ]
}
```
