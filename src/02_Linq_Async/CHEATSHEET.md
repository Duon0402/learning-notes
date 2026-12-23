# LINQ và Async/Await — Sổ tay tra cứu (Mục 02)

> **Dùng khi:** cần nhớ lại toán tử LINQ, deferred execution, `IEnumerable` vs `IQueryable`, async/await, Task, cancellation; ôn phỏng vấn.
> **Phiên bản:** code demo .NET 8 (`net8.0` trong `LinqAsync.csproj`); cú pháp tham chiếu tới .NET 10 / C# 14, API mới có ghi phiên bản (.NET 6+, 9+, 10).
> **Bài học:** [README.md](README.md) (mục tiêu bài, phần lý thuyết chưa viết) · **Code:** `src/02_Linq_Async/01_LinqExecution.cs`, gọi từ `Program.cs`.

## Mục lục

- [0. Tra nhanh](#0-tra-nhanh)
- **Khái niệm**
  - [1. LINQ là gì, method và query syntax](#1-linq-là-gì-method-và-query-syntax)
  - [2. Deferred và immediate execution](#2-deferred-và-immediate-execution)
  - [3. Lọc, chiếu, sắp xếp](#3-lọc-chiếu-sắp-xếp)
  - [4. Lấy phần tử, kiểm tra, tổng hợp](#4-lấy-phần-tử-kiểm-tra-tổng-hợp)
  - [5. Phân trang, nhóm, join, set](#5-phân-trang-nhóm-join-set)
  - [6. IEnumerable và IQueryable](#6-ienumerable-và-iqueryable)
  - [7. Async/await và state machine](#7-asyncawait-và-state-machine)
  - [8. Task, chạy song song, WhenAll / WhenAny](#8-task-chạy-song-song-whenall--whenany)
  - [9. Cancellation và timeout](#9-cancellation-và-timeout)
  - [10. ConfigureAwait, deadlock, ValueTask, IAsyncEnumerable](#10-configureawait-deadlock-valuetask-iasyncenumerable)
  - [11. Thread-safety cơ bản](#11-thread-safety-cơ-bản)
- **Thực hành**
  - [12. Demo deferred execution](#12-demo-deferred-execution)
- **Tra cứu**
  - [13. So sánh nhanh: chọn cái nào](#13-so-sánh-nhanh-chọn-cái-nào)
  - [14. Bẫy hay gặp](#14-bẫy-hay-gặp)
  - [15. Câu hỏi phỏng vấn](#15-câu-hỏi-phỏng-vấn)
  - [16. Nguồn](#16-nguồn)

---

## 0. Tra nhanh

| Cần làm gì | Lệnh / API / cú pháp | Xem |
|---|---|---|
| Chạy query một lần, dùng lại kết quả | `.ToList()` / `.ToArray()` | [2](#2-deferred-và-immediate-execution) |
| Kiểm tra có phần tử | `Any()` (không `Count() > 0`) | [4](#4-lấy-phần-tử-kiểm-tra-tổng-hợp) |
| Tra theo khóa, phát hiện dữ liệu trùng | `Single` / `SingleOrDefault` | [4](#4-lấy-phần-tử-kiểm-tra-tổng-hợp) |
| Sắp nhiều cấp | `OrderBy(...).ThenBy(...)` | [3](#3-lọc-chiếu-sắp-xếp) |
| Làm phẳng list lồng nhau | `SelectMany` | [3](#3-lọc-chiếu-sắp-xếp) |
| Phân trang | `OrderBy(...).Skip((page - 1) * size).Take(size)` | [5](#5-phân-trang-nhóm-join-set) |
| Nhóm và đếm | `GroupBy(...).Select(g => new { g.Key, Count = g.Count() })`, `CountBy` (.NET 9) | [5](#5-phân-trang-nhóm-join-set) |
| Left join | `GroupJoin` + `DefaultIfEmpty`, hoặc `LeftJoin` (.NET 10) | [5](#5-phân-trang-nhóm-join-set) |
| Lọc ở DB, không kéo cả bảng | Giữ `IQueryable`, materialize ở cuối bằng `ToListAsync` | [6](#6-ienumerable-và-iqueryable) |
| Gọi nhiều API độc lập song song | `await Task.WhenAll(t1, t2)` | [8](#8-task-chạy-song-song-whenall--whenany) |
| Giới hạn số việc đồng thời | `Parallel.ForEachAsync` + `MaxDegreeOfParallelism`, `SemaphoreSlim` | [8](#8-task-chạy-song-song-whenall--whenany) |
| Dừng việc khi client ngắt kết nối | Nhận `CancellationToken ct`, truyền xuống DB / HTTP | [9](#9-cancellation-và-timeout) |
| Timeout cho một lời gọi | `new CancellationTokenSource(TimeSpan)` + `CreateLinkedTokenSource`, hoặc `.WaitAsync(TimeSpan)` | [9](#9-cancellation-và-timeout) |
| Trả từng phần tử bất đồng bộ | `IAsyncEnumerable<T>` + `await foreach` | [10](#10-configureawait-deadlock-valuetask-iasyncenumerable) |
| Khóa quanh `await` | `SemaphoreSlim(1, 1)` + `WaitAsync` / `Release` | [11](#11-thread-safety-cơ-bản) |

---

## 1. LINQ là gì, method và query syntax

**Là gì** — LINQ (Language Integrated Query) = bộ **extension method** trên `IEnumerable<T>` (in-memory) và `IQueryable<T>` (provider dịch sang SQL…) để lọc, chiếu, sắp xếp, nhóm bằng cú pháp C#. Mọi toán tử nhận lambda và trả về sequence mới, **không sửa nguồn**.

**Cú pháp** — hai cách viết tương đương; compiler dịch query syntax sang method syntax. Thực tế dùng method syntax là chính; query syntax dễ đọc hơn khi `join` / `let` nhiều.

```csharp
// Method syntax
var names = users.Where(u => u.Age >= 18).OrderBy(u => u.Name).Select(u => u.Name);

// Query syntax
var names2 = from u in users
             where u.Age >= 18
             orderby u.Name
             select u.Name;
```

**Dữ liệu mẫu** (dùng cho các ví dụ mục 3–5)

```csharp
record User(int Id, string Name, int Age, string City);
record Order(int Id, int UserId, decimal Total);

List<User> users =
[
    new(1, "An", 25, "HN"), new(2, "Binh", 17, "HCM"),
    new(3, "Chi", 30, "HN"), new(4, "Dung", 22, "DN"),
];
List<Order> orders = [new(10, 1, 100m), new(11, 1, 50m), new(12, 3, 70m)];
```

| users.Id | Name | Age | City |
|---|---|---|---|
| 1 | An | 25 | HN |
| 2 | Binh | 17 | HCM |
| 3 | Chi | 30 | HN |
| 4 | Dung | 22 | DN |

| orders.Id | UserId | Total |
|---|---|---|
| 10 | 1 | 100 |
| 11 | 1 | 50 |
| 12 | 3 | 70 |

## 2. Deferred và immediate execution

**Là gì**
- **Deferred**: toán tử trả về sequence (`Where`, `Select`, `OrderBy`…) **chưa chạy** khi khai báo; chỉ chạy khi **duyệt** (`foreach`, `ToList`…). Mỗi lần duyệt chạy lại từ đầu và thấy dữ liệu nguồn **tại thời điểm duyệt**.
- **Immediate**: toán tử trả **giá trị đơn** hoặc **collection cụ thể** chạy ngay: `ToList`, `ToArray`, `ToDictionary`, `ToHashSet`, `ToLookup`, `Count`, `Sum`, `Max`, `Average`, `First`, `Single`, `Any`, `All`, `Contains`, `Aggregate`.

**Ví dụ** (phần đầu là demo `01_LinqExecution.cs`)

```csharp
var numbers = new List<int> { 1, 2, 3, 4, 5 };
int count = 0;
var query = numbers.Where(n => { count++; return n % 2 == 0; });
Console.WriteLine(count);          // 0  (chưa chạy)

numbers.Add(6);                    // thêm sau khi khai báo query
Console.WriteLine(string.Join(",", query));   // 2,4,6  (thấy cả 6)
Console.WriteLine(count);          // 6
_ = query.Count();                 // duyệt lần 2 → chạy lại
Console.WriteLine(count);          // 12

var evens = numbers.Where(n => n % 2 == 0).ToList();   // chạy 1 lần, chụp kết quả
```

**Sơ đồ: pipeline lazy** — LINQ to Objects kéo **từng phần tử** qua cả chuỗi toán tử, không tạo list trung gian; `First` dừng ngay khi tìm thấy.

```mermaid
flowchart LR
    S["Nguồn: 1,2,3,4..."] -->|"từng phần tử"| W["Where n chẵn"]
    W -->|"phần tử khớp"| P["Select n x 10"]
    P --> F["First: dừng khi có kết quả"]
```

**`yield return` (iterator)** — method dùng `yield return` cũng deferred: **toàn bộ thân method** (kể cả kiểm tra tham số) chỉ chạy khi bắt đầu duyệt.

```csharp
IEnumerable<string> Read(string? path)
{
    if (path is null) throw new ArgumentNullException(nameof(path));
    foreach (var line in File.ReadLines(path)) yield return line;
}
var lines = Read(null);     // KHÔNG ném gì
// foreach (var l in lines) → lúc này mới ném ArgumentNullException
```

**Lưu ý**
- `hugeList.Where(x => x.Id == 5).First()` chỉ duyệt tới phần tử đầu tiên khớp.
- Toán tử phải **gom hết** nguồn trước khi trả phần tử đầu: `OrderBy`, `GroupBy`, `Reverse`, `ToLookup`. `Distinct` vẫn trả dần (giữ một set các phần tử đã gặp).
- Muốn kiểm tra tham số của iterator ngay: method thường (kiểm tra) + local function iterator.
- Duyệt một query EF hai lần = hai truy vấn DB.

## 3. Lọc, chiếu, sắp xếp

**Cú pháp: Where, Select, SelectMany, OfType**

```csharp
var adults = users.Where(u => u.Age >= 18);                 // An, Chi, Dung
var dto = users.Select(u => new { u.Name, IsAdult = u.Age >= 18 });
var withIndex = users.Select((u, i) => $"{i}:{u.Name}");    // 0:An, 1:Binh...
var hnNames = users.Where(u => u.City == "HN").Select(u => u.Name);  // An, Chi
var ofType = new object[] { 1, "a", 2 }.OfType<int>();      // 1, 2

var groups = new[] { new[] { 1, 2 }, new[] { 3 } };
var flat = groups.SelectMany(g => g);                        // 1, 2, 3
// orders.SelectMany(o => o.Items) → tất cả Item của mọi Order trong 1 sequence
```

**Cú pháp: sắp xếp**

```csharp
var sorted = users.OrderBy(u => u.City).ThenByDescending(u => u.Age);
// DN: Dung 22 | HCM: Binh 17 | HN: Chi 30, An 25
```

**Lưu ý**
- `Select`: 1 → 1. `SelectMany`: 1 → nhiều rồi làm phẳng.
- Sắp nhiều cấp dùng `ThenBy`; gọi `OrderBy` lần hai sẽ **sắp lại từ đầu** theo khóa mới.
- `Order()` / `OrderDescending()` (.NET 7+) sắp theo chính phần tử: `nums.Order()`.

## 4. Lấy phần tử, kiểm tra, tổng hợp

**Lấy phần tử**

| Toán tử | 0 phần tử | 1 phần tử | Nhiều phần tử |
|---|---|---|---|
| `First()` | Exception | Trả nó | Trả cái đầu |
| `FirstOrDefault()` | `default` (`null` / `0`) | Trả nó | Trả cái đầu |
| `Single()` | Exception | Trả nó | Exception |
| `SingleOrDefault()` | `default` | Trả nó | Exception |
| `Last()` / `LastOrDefault()` | như First | | Trả cái cuối |
| `ElementAt(i)` | Exception nếu ngoài phạm vi | | |

```csharp
users.First(u => u.City == "HN");           // An
users.FirstOrDefault(u => u.Age > 100);     // null
new List<int>().FirstOrDefault();           // 0
users.FirstOrDefault(u => u.Age > 100, users[0]); // default tùy chỉnh (.NET 6+)
users.Single(u => u.Id == 3);               // Chi
users.Single(u => u.City == "HN");          // InvalidOperationException (2 phần tử)
```

**Kiểm tra và tổng hợp**

```csharp
users.Any();                        // True (dừng ngay ở phần tử đầu)
users.Any(u => u.Age < 18);         // True
users.All(u => u.Age > 10);         // True
users.Count(u => u.City == "HN");   // 2
users.Sum(u => u.Age);              // 94
users.Average(u => u.Age);          // 23.5
users.Max(u => u.Age);              // 30
users.MaxBy(u => u.Age);            // User Chi (.NET 6+)
orders.Aggregate(0m, (acc, o) => acc + o.Total);   // 220
```

**Lưu ý**
- Dùng `Single` khi nghiệp vụ **bảo đảm duy nhất** (tra theo khóa) để phát hiện dữ liệu sai. EF Core: `Single` sinh `LIMIT 2` / `TOP(2)`, `First` sinh `LIMIT 1` / `TOP(1)`.
- `Any()` dừng ở phần tử đầu (EF dịch thành `EXISTS`); `Count()` trên `IEnumerable` thuần đếm hết.
- `Max` / `Average` trên sequence rỗng (kiểu không nullable) → `InvalidOperationException`.

## 5. Phân trang, nhóm, join, set

**Phân trang và cắt**

```csharp
int page = 2, size = 2;
var paged = users.OrderBy(u => u.Id).Skip((page - 1) * size).Take(size); // Chi, Dung
var firstAdults = users.TakeWhile(u => u.Age >= 18);   // An (dừng ở Binh)
var chunks = users.Chunk(3);                            // [An,Binh,Chi], [Dung] (.NET 6+)
```

**Nhóm: GroupBy, ToLookup, CountBy** — `GroupBy` trả sequence các `IGrouping<TKey, TElement>` (mỗi nhóm có `Key` và là `IEnumerable` các phần tử).

```csharp
var byCity = users.GroupBy(u => u.City)
    .Select(g => new { City = g.Key, Count = g.Count(), AvgAge = g.Average(u => u.Age) });
```

| City | Count | AvgAge |
|---|---|---|
| HN | 2 | 27.5 |
| HCM | 1 | 17 |
| DN | 1 | 22 |

```csharp
var lookup = users.ToLookup(u => u.City);   // immediate, tra cứu nhiều lần
var hn = lookup["HN"];                       // An, Chi; key không có → sequence rỗng
var countBy = users.CountBy(u => u.City);    // .NET 9+: KeyValuePair<City, Count>
```

**Join**

```csharp
// Inner join
var q = users.Join(orders,
    u => u.Id, o => o.UserId,
    (u, o) => new { u.Name, o.Total });
```

| Name | Total |
|---|---|
| An | 100 |
| An | 50 |
| Chi | 70 |

```csharp
// Left join (GroupJoin + SelectMany + DefaultIfEmpty)
var left = from u in users
           join o in orders on u.Id equals o.UserId into uo
           from o in uo.DefaultIfEmpty()
           select new { u.Name, Total = o?.Total ?? 0 };
// An 100, An 50, Binh 0, Chi 70, Dung 0

// .NET 10 có sẵn LeftJoin
var left2 = users.LeftJoin(orders, u => u.Id, o => o.UserId,
    (u, o) => new { u.Name, Total = o?.Total ?? 0 });

// GroupJoin: mỗi user kèm danh sách order
var perUser = users.GroupJoin(orders, u => u.Id, o => o.UserId,
    (u, os) => new { u.Name, Sum = os.Sum(o => o.Total) });
// An 150, Binh 0, Chi 70, Dung 0
```

**Set operations**

```csharp
int[] a = [1, 2, 2, 3];
int[] b = [2, 3, 4];
a.Distinct();       // 1, 2, 3
a.Union(b);         // 1, 2, 3, 4   (bỏ trùng)
a.Concat(b);        // 1, 2, 2, 3, 2, 3, 4 (giữ trùng)
a.Intersect(b);     // 2, 3
a.Except(b);        // 1
users.DistinctBy(u => u.City);   // An, Binh, Dung (.NET 6+)
```

```mermaid
flowchart LR
    A["A = 1,2,3"] --> U["Union: 1,2,3,4"]
    B["B = 2,3,4"] --> U
    A --> I["Intersect: 2,3"]
    B --> I
    A --> E["A Except B: 1"]
    B --> E
```

**Chuyển đổi và tạo sequence**

```csharp
users.ToList();  users.ToArray();  users.ToHashSet();
users.ToDictionary(u => u.Id);          // trùng key → ArgumentException
users.ToDictionary(u => u.Id, u => u.Name);
Enumerable.Range(1, 5);                 // 1..5
Enumerable.Repeat("x", 3);              // x, x, x
Enumerable.Empty<int>();
a.Zip(b, (x, y) => x + y);              // 3, 5, 6 (ghép theo vị trí, dừng ở dãy ngắn hơn)
```

**Lưu ý**
- Phân trang luôn có `OrderBy` trước `Skip` / `Take`, nhất là với database (không có thứ tự mặc định).
- Set operation so sánh bằng `Equals` / `GetHashCode`: class thường là so reference → dùng `record`, toán tử `...By` hoặc truyền `IEqualityComparer<T>`.
- PLINQ (`AsParallel()`) chạy LINQ to Objects trên nhiều thread cho việc CPU-bound lớn; không dùng với `IQueryable`.

## 6. IEnumerable và IQueryable

**Là gì** — `IEnumerable<T>` nhận **delegate** (`Func<T,bool>`), chạy trong RAM. `IQueryable<T>` nhận **expression tree** (`Expression<Func<T,bool>>`); provider (EF Core) dịch sang SQL và chạy ở database.

| | `IEnumerable<T>` | `IQueryable<T>` |
|---|---|---|
| Namespace | `System.Collections.Generic` | `System.Linq` |
| Lambda thành | Delegate (code đã compile) | Expression tree (dữ liệu mô tả code) |
| Chạy ở đâu | Trong RAM của app | Ở nguồn dữ liệu (SQL) |
| Lọc | Kéo hết về rồi lọc | `WHERE` trong SQL |
| Method tự viết trong lambda | Chạy bình thường | EF Core không dịch được → exception (trừ ở `Select` cuối cùng) |
| Dùng cho | Collection, kết quả đã tải | Truy vấn DB qua EF Core |

**Sơ đồ**

```mermaid
flowchart LR
    subgraph Q["IQueryable: lọc ở DB"]
        Q1["db.Users.Where"] --> Q2["Expression tree"] --> Q3["SQL có WHERE"] --> Q4["DB trả vài dòng"]
    end
    subgraph E["IEnumerable: lọc ở RAM"]
        E1["AsEnumerable hoặc ToList trước"] --> E2["SELECT toàn bảng"] --> E3["Kéo hết về RAM"] --> E4["Where bằng delegate"]
    end
```

**Ví dụ**

```csharp
// Đúng: lọc, phân trang ở DB, chỉ lấy cột cần
var page = await db.Users
    .Where(u => u.IsActive)
    .OrderBy(u => u.Id)
    .Skip(20).Take(10)
    .Select(u => new UserDto(u.Id, u.Name))
    .ToListAsync(ct);

// Sai: ToList trước → kéo cả bảng về RAM rồi mới lọc
var bad = db.Users.ToList().Where(u => u.IsActive);

// Sai: Func thay vì Expression → chọn overload Enumerable.Where → kéo cả bảng
Func<User, bool> f = u => u.IsActive;
var bad2 = db.Users.Where(f).ToList();

// Đúng: giữ dạng Expression để EF dịch được
Expression<Func<User, bool>> expr = u => u.IsActive;
var ok = db.Users.Where(expr).ToList();
```

**Lưu ý**
- `db.Users.FirstOrDefault(u => u.Email == x)` → `SELECT ... WHERE Email = @p LIMIT 1` (PostgreSQL) / `SELECT TOP(1) ...` (SQL Server).
- Ghép query động: giữ biến kiểu `IQueryable<T>`, nối thêm `Where` theo điều kiện, chỉ materialize ở cuối.

## 7. Async/await và state machine

**Là gì** — `async` / `await` cho phép chờ I/O (DB, HTTP, file) **mà không chặn thread**. Gặp `await` trên Task chưa xong, method trả quyền về caller, thread quay lại thread pool phục vụ việc khác; I/O xong thì phần còn lại chạy tiếp (continuation). **Không tạo thread mới.**

**Sơ đồ**

```mermaid
sequenceDiagram
    participant C as Controller
    participant T as Thread pool
    participant DB as Database
    C->>DB: await db.Users.ToListAsync
    Note over C,T: Task chưa xong, thread được trả về pool
    T-->>T: thread phục vụ request khác
    DB-->>C: dữ liệu về
    Note over C,T: Một thread trong pool chạy tiếp phần sau await
    C->>C: return Ok
```

**Cú pháp**

```csharp
public async Task<UserDto?> GetUserAsync(int id, CancellationToken ct)
{
    var user = await db.Users.FindAsync([id], ct);   // chờ không chặn
    if (user is null) return null;                    // trả T, compiler bọc thành Task<T>
    return new UserDto(user.Id, user.Name);
}

public async Task SaveAsync(CancellationToken ct) => await db.SaveChangesAsync(ct);
```

| Kiểu trả về | Dùng khi |
|---|---|
| `Task` | Async không có kết quả |
| `Task<T>` | Async trả kết quả |
| `ValueTask<T>` | Thường hoàn thành đồng bộ (cache hit), hot path |
| `IAsyncEnumerable<T>` | Trả nhiều phần tử dần dần |
| `async void` | **Chỉ** cho event handler |

**State machine** — compiler biến method `async` thành state machine: biến local thành field, mỗi `await` là một trạng thái; Task xong thì `MoveNext()` chạy tiếp từ trạng thái đó.

```mermaid
stateDiagram-v2
    [*] --> Start
    Start --> Await1: gặp await Task chưa xong
    Await1 --> Await2: Task 1 xong, MoveNext
    Await2 --> Done: Task 2 xong, MoveNext
    Done --> [*]: gán kết quả cho Task trả về
```

**I/O-bound và CPU-bound**

| | I/O-bound | CPU-bound |
|---|---|---|
| Ví dụ | Gọi DB, HTTP, đọc file | Tính toán, nén ảnh, hash |
| Cách làm | `await` API async thật (`ToListAsync`, `GetAsync`) | `Task.Run` (app desktop) / `Parallel.For` |
| Trong ASP.NET Core | Luôn async | Không bọc `Task.Run` (chỉ đổi thread pool này sang thread pool khác) |

**Exception trong async** — lưu vào Task và **ném lại khi `await`**.

```csharp
try
{
    await httpClient.GetStringAsync(url, ct);
}
catch (HttpRequestException ex)
{
    logger.LogError(ex, "Call failed");
}
```

**Lưu ý**
- Quy ước: tên method async kết thúc bằng `Async`, nhận `CancellationToken` làm tham số cuối.
- Method async chạy **đồng bộ** cho tới `await` đầu tiên gặp Task chưa hoàn thành. `await` Task đã xong → chạy tiếp ngay, không nhường thread.
- `async void` ném exception thẳng lên context → `try/catch` ở caller không bắt được, có thể crash process.

## 8. Task, chạy song song, WhenAll / WhenAny

**Ví dụ: tuần tự và song song**

```csharp
// Tuần tự: tổng thời gian = t1 + t2
var a = await GetAAsync(ct);
var b = await GetBAsync(ct);

// Song song: khởi động hết rồi chờ, tổng ≈ max(t1, t2)
var taskA = GetAAsync(ct);
var taskB = GetBAsync(ct);
await Task.WhenAll(taskA, taskB);
var (ra, rb) = (taskA.Result, taskB.Result);   // an toàn: task đã xong

int[] results = await Task.WhenAll(ids.Select(id => GetCountAsync(id, ct)));
```

```mermaid
gantt
    dateFormat X
    axisFormat %s
    section Tuần tự
    A :0, 3
    B :3, 5
    section WhenAll
    A :0, 3
    B :0, 2
```

**WhenAll và WhenAny**

| | `Task.WhenAll` | `Task.WhenAny` |
|---|---|---|
| Hoàn thành khi | **Tất cả** xong | **Một** task bất kỳ xong (kể cả lỗi / hủy) |
| Trả về | `T[]` (với `Task<T>`) | Chính Task đã xong (`Task<Task<T>>`) |
| Exception | `await` ném exception **đầu tiên**; toàn bộ ở `task.Exception.InnerExceptions` | Không ném; phải `await` task trả về để lấy lỗi |
| Dùng cho | Gọi song song nhiều API | Timeout, lấy kết quả nhanh nhất |

```csharp
var all = Task.WhenAll(t1, t2);
try { await all; }
catch (Exception)     // chỉ là exception đầu tiên
{
    foreach (var ex in all.Exception!.InnerExceptions) logger.LogError(ex, "Failed");
}

var winner = await Task.WhenAny(CallServerA(ct), CallServerB(ct));
var data = await winner;     // lấy kết quả / ném lỗi của task thắng
```

**Giới hạn số tác vụ đồng thời**

```csharp
await Parallel.ForEachAsync(urls,
    new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct },
    async (url, token) => await httpClient.GetStringAsync(url, token));

var gate = new SemaphoreSlim(4);     // cách thủ công
await gate.WaitAsync(ct);
try { await DoWorkAsync(ct); } finally { gate.Release(); }
```

**Task và Thread**

| | `Thread` | `Task` |
|---|---|---|
| Là gì | Thread OS thật, stack ~1MB (Windows) | Đại diện cho một công việc sẽ xong trong tương lai |
| Chi phí | Đắt, tạo / hủy chậm | Rẻ, dùng thread pool hoặc không cần thread (I/O) |
| Kết quả / lỗi | Tự quản lý | `Result`, `Exception`, continuation, `await` |
| Dùng khi | Gần như không dùng trực tiếp | Mặc định |

**Tạo Task có sẵn**

```csharp
return Task.CompletedTask;                  // method không async nhưng trả Task
return Task.FromResult(cachedValue);        // trả kết quả đã có
await Task.Delay(TimeSpan.FromSeconds(1), ct);   // chờ không chặn thread
await Task.Yield();                         // ép nhường, phần sau chạy bất đồng bộ

var tcs = new TaskCompletionSource<string>();    // bọc API kiểu callback / event thành Task
callbackApi.OnDone += r => tcs.TrySetResult(r);
var r = await tcs.Task;
```

**Lưu ý** — **Không** chạy song song nhiều lệnh trên cùng một `DbContext` (không thread-safe) → tuần tự, hoặc mỗi task một context.

## 9. Cancellation và timeout

**Là gì** — hủy **hợp tác**: bên gọi phát tín hiệu qua `CancellationTokenSource`, bên làm việc tự kiểm tra token hoặc truyền xuống API async. Trong ASP.NET Core, token `HttpContext.RequestAborted` bị hủy khi client ngắt kết nối.

**Cú pháp**

```csharp
app.MapGet("/users", async (AppDbContext db, CancellationToken ct) =>
    await db.Users.ToListAsync(ct));        // ct được bind từ RequestAborted

async Task ProcessAsync(IEnumerable<Item> items, CancellationToken ct)
{
    foreach (var item in items)
    {
        ct.ThrowIfCancellationRequested();  // ném OperationCanceledException
        await HandleAsync(item, ct);
    }
}
```

**Sơ đồ**

```mermaid
sequenceDiagram
    participant Client
    participant Api as ASP.NET Core
    participant DB
    Client->>Api: GET /report
    Api->>DB: query với ct
    Client--xApi: đóng tab, ngắt kết nối
    Api->>Api: RequestAborted bị hủy
    Api->>DB: hủy lệnh đang chạy
    DB-->>Api: OperationCanceledException
```

**Timeout và kết hợp token**

```csharp
using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));   // tự hủy sau 5s
using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, cts.Token);
try
{
    await CallSlowApiAsync(linked.Token);
}
catch (OperationCanceledException) when (cts.IsCancellationRequested)
{
    // timeout của mình (không phải client hủy)
}

var data = await GetDataAsync(ct).WaitAsync(TimeSpan.FromSeconds(5));  // .NET 6+: ném TimeoutException
```

**Lưu ý** — `TaskCanceledException` kế thừa `OperationCanceledException` → bắt `OperationCanceledException` là đủ. `WaitAsync` chỉ thôi chờ, **không** hủy công việc bên dưới.

## 10. ConfigureAwait, deadlock, ValueTask, IAsyncEnumerable

**ConfigureAwait(false)** — mặc định `await` quay về **SynchronizationContext** ban đầu (UI thread WPF / WinForms, request context ASP.NET cũ). `ConfigureAwait(false)` bảo không cần quay về.

| Môi trường | Có SynchronizationContext | `ConfigureAwait(false)` |
|---|---|---|
| ASP.NET Core | Không | Không cần trong code app |
| Library dùng chung (NuGet) | Không biết caller | Nên dùng |
| WPF / WinForms / ASP.NET cũ | Có | Dùng ở code không đụng UI; thiếu nó + `.Result` → deadlock |

**Sync over async (`.Result`, `.Wait()`)** — chặn thread để chờ Task: phí thread pool (dễ **thread pool starvation** khi tải cao) và **deadlock** nếu có SynchronizationContext.

```csharp
var users = GetUsersAsync().Result;          // Sai: chặn thread
var users2 = await GetUsersAsync();          // Đúng: async xuyên suốt ("async all the way")
```

```mermaid
sequenceDiagram
    participant UI as UI thread
    participant T as GetUsersAsync
    UI->>T: gọi và .Result chặn UI thread
    T->>T: await I/O xong, cần quay về UI thread
    Note over UI,T: UI thread đang bị chặn chờ T, T chờ UI thread: deadlock
```

**ValueTask** — struct tránh cấp phát khi kết quả thường có sẵn (đồng bộ). Quy tắc: chỉ `await` **một lần**, không `await` đồng thời, không gọi `.Result` trước khi xong. Cần nhiều lần → `.AsTask()`.

```csharp
public ValueTask<Product?> GetAsync(int id, CancellationToken ct)
{
    if (_cache.TryGetValue(id, out var p)) return ValueTask.FromResult<Product?>(p); // không cấp phát
    return new ValueTask<Product?>(LoadAsync(id, ct));
}
```

**IAsyncEnumerable và `await foreach`** — trả từng phần tử khi có, không chờ cả danh sách. EF Core: `AsAsyncEnumerable()`; ASP.NET Core stream JSON trực tiếp.

```csharp
async IAsyncEnumerable<string> ReadLinesAsync(string path,
    [EnumeratorCancellation] CancellationToken ct = default)
{
    using var reader = new StreamReader(path);
    while (await reader.ReadLineAsync(ct) is { } line)
        yield return line;
}

await foreach (var line in ReadLinesAsync("log.txt", ct))
    Console.WriteLine(line);
```

**Fire-and-forget** — không gọi method async mà bỏ Task (`_ = SendEmailAsync()`) trong request: lỗi bị nuốt, có thể dùng service đã dispose. Dùng `BackgroundService` + `Channel<T>` hoặc message queue.

## 11. Thread-safety cơ bản

**Cú pháp**

```csharp
private readonly Lock _lock = new();          // .NET 9+ (trước đó: object)
lock (_lock) { _count++; }                    // không await bên trong lock
Interlocked.Increment(ref _counter);          // tăng atomic
var cache = new ConcurrentDictionary<int, string>();
cache.GetOrAdd(1, k => $"v{k}");
```

**Lưu ý**
- `await` trong `lock` → lỗi compile. Cần khóa quanh `await` → `SemaphoreSlim(1, 1)` với `WaitAsync` / `Release`.
- `ConcurrentDictionary.GetOrAdd(key, factory)`: factory có thể chạy nhiều lần khi tranh chấp; chỉ một giá trị được lưu.

---

## 12. Demo deferred execution

```powershell
dotnet run --project src/02_Linq_Async
```

| File | Minh họa | Kết quả in ra (theo code) |
|---|---|---|
| `01_LinqExecution.cs` | Khai báo `Where` có đếm số lần gọi lambda | `executionCount = 0` sau khi định nghĩa query |

- `Program.cs` còn 2 demo đang comment (`Demo02_EnumerableVsQueryable`, `Demo03_AsyncAwaitDeepDive`) chưa có file. Phần duyệt lại / đếm 6 rồi 12 ở [mục 2](#2-deferred-và-immediate-execution) là ví dụ mở rộng, tự chạy để thấy.

---

## 13. So sánh nhanh: chọn cái nào

| Cặp | Khác biệt cốt lõi |
|---|---|
| Deferred vs Immediate | Chạy khi duyệt (mỗi lần duyệt chạy lại) vs chạy ngay, chụp kết quả |
| `IEnumerable` vs `IQueryable` | Delegate, lọc ở RAM vs expression tree, dịch SQL |
| `First` vs `Single` | Lấy cái đầu vs bắt buộc đúng 1 (thừa → exception) |
| `...OrDefault` vs không | Trả `default` vs ném exception khi rỗng |
| `Any()` vs `Count() > 0` | Dừng ở phần tử đầu (`EXISTS`) vs đếm hết (với `IEnumerable` thuần) |
| `Select` vs `SelectMany` | 1-1 vs 1-nhiều rồi làm phẳng |
| `GroupBy` vs `ToLookup` | Deferred vs immediate, tra cứu nhiều lần |
| `Union` vs `Concat` | Bỏ trùng vs giữ nguyên |
| `Task` vs `Thread` | Công việc tương lai, nhẹ vs thread OS, đắt |
| `Task` vs `ValueTask` | Mặc định, await nhiều lần được vs tối ưu hot path, await đúng 1 lần |
| `await` vs `.Result` | Không chặn thread vs chặn, có thể deadlock |
| `WhenAll` vs `WhenAny` | Chờ tất cả vs chờ cái đầu tiên |
| `Thread.Sleep` vs `Task.Delay` | Chặn thread vs chờ không chặn, hủy được |
| `Task.Run` vs async I/O | Đẩy việc CPU sang thread pool vs chờ I/O không dùng thread |
| `lock` vs `SemaphoreSlim` | Đồng bộ, không await bên trong vs có `WaitAsync`, dùng được với await |

## 14. Bẫy hay gặp

| Triệu chứng | Nguyên nhân | Cách sửa | README |
|---|---|---|---|
| Query chạy nhiều lần, kết quả khác nhau, DB nhận nhiều truy vấn | Duyệt query deferred nhiều lần | `ToList()` một lần nếu cần dùng lại | — |
| API chậm, RAM tăng, SQL không có `WHERE` | `ToList()` / `AsEnumerable()` quá sớm trên `IQueryable` | Giữ `IQueryable`, materialize ở cuối | — |
| Vẫn kéo cả bảng dù đã `Where` | Truyền `Func<>` thay vì `Expression<>` → `Enumerable.Where` | Lambda trực tiếp hoặc `Expression<Func<T,bool>>` | — |
| `InvalidOperationException ... could not be translated` | Method C# tự viết trong `Where` của EF | Tính trước ra biến, dùng biểu thức EF hiểu | — |
| Kiểm tra tồn tại chậm | `Count() > 0` | `Any()` | — |
| `InvalidOperationException: Sequence contains no elements` | `First` khi dữ liệu có thể rỗng | `FirstOrDefault` + kiểm tra null | — |
| `ArgumentException` khi tạo dictionary | `ToDictionary` với key trùng | `GroupBy` / `ToLookup` hoặc `DistinctBy` trước | — |
| Thứ tự sắp sai | Gọi `OrderBy` hai lần | `ThenBy` | — |
| Trang trùng / thiếu dòng | Phân trang không `OrderBy` | Luôn `OrderBy` trước `Skip` / `Take` | — |
| Tham số sai mà không ném ngay | Kiểm tra trong iterator `yield` | Tách method kiểm tra + local iterator | — |
| Treo, deadlock, thread pool cạn khi tải cao | `.Result` / `.Wait()` | `await` xuyên suốt | — |
| Exception làm crash process, caller không chờ được | `async void` | `async Task` (trừ event handler) | — |
| Code sau chạy trước khi xong, lỗi bị nuốt (CS4014) | Quên `await` | Luôn `await` hoặc giữ Task để `await` sau | — |
| Không nhanh hơn, tốn thêm thread | `Task.Run` bọc I/O trong ASP.NET Core | API async thật | — |
| Thread bị chặn trong code async | `Thread.Sleep` | `await Task.Delay` | — |
| Client đã ngắt mà DB / HTTP vẫn chạy | Không truyền `CancellationToken` | Truyền `ct` xuống tận cùng | — |
| `InvalidOperationException: A second operation was started on this context` | Song song trên cùng `DbContext` | Tuần tự hoặc context riêng | — |
| Lỗi compile khi `await` trong `lock` | `lock` không cho `await` | `SemaphoreSlim` | — |
| Hành vi lạ khi dùng lại kết quả | `await` một `ValueTask` hai lần | `.AsTask()` nếu cần nhiều lần | — |
| Lỗi cross-thread khi cập nhật UI | `ConfigureAwait(false)` rồi đụng UI (WPF / WinForms) | Chỉ dùng ở code không cần context | — |

## 15. Câu hỏi phỏng vấn

1. **Deferred execution là gì? Toán tử nào chạy ngay?** `Where`, `Select`, `OrderBy`… chỉ dựng query, chạy khi duyệt; mỗi lần duyệt chạy lại và thấy dữ liệu nguồn lúc đó. Chạy ngay: `ToList`, `ToArray`, `Count`, `Sum`, `First`, `Any`… → [2](#2-deferred-và-immediate-execution)
2. **`IEnumerable<T>` và `IQueryable<T>` khác nhau thế nào?** `IEnumerable` nhận delegate, chạy trong RAM; `IQueryable` nhận expression tree, provider dịch SQL chạy ở DB. Giữ `IQueryable` tới cuối. → [6](#6-ienumerable-và-iqueryable)
3. **`db.Users.ToList().Where(u => u.IsActive)` chậm, vì sao?** `ToList()` kéo cả bảng về RAM rồi mới lọc. Sửa: `Where` trước, `ToListAsync` cuối. Bẫy tương tự: truyền biến `Func<User,bool>`. → [6](#6-ienumerable-và-iqueryable)
4. **`First`, `FirstOrDefault`, `Single`, `SingleOrDefault`?** `First` rỗng → exception; `...OrDefault` rỗng → `default`; `Single` thừa phần tử → exception (cả `SingleOrDefault`). EF: `Single` → `LIMIT 2`. → [4](#4-lấy-phần-tử-kiểm-tra-tổng-hợp)
5. **Vì sao `Any()` thay `Count() > 0`?** `Any` dừng ở phần tử đầu (EF → `EXISTS`); `Count` trên `IEnumerable` đếm hết. → [4](#4-lấy-phần-tử-kiểm-tra-tổng-hợp)
6. **`Select` và `SelectMany`?** 1 → 1 so với 1 → nhiều rồi làm phẳng (`orders.SelectMany(o => o.Items)`). → [3](#3-lọc-chiếu-sắp-xếp)
7. **`yield return` hoạt động thế nào?** Compiler sinh iterator; thân method chạy dần theo từng `MoveNext`, kể cả kiểm tra tham số chỉ chạy khi bắt đầu duyệt. → [2](#2-deferred-và-immediate-execution)
8. **Left join trong LINQ viết thế nào?** `GroupJoin` + `SelectMany` + `DefaultIfEmpty` (query syntax `join ... into ... from ... DefaultIfEmpty()`); .NET 10 có `LeftJoin`. → [5](#5-phân-trang-nhóm-join-set)
9. **async/await hoạt động thế nào? Có tạo thread mới không?** Không. `await` Task chưa xong → trả thread về pool; xong thì continuation chạy tiếp. Compiler sinh state machine, `MoveNext()` chạy tiếp từng trạng thái. → [7](#7-asyncawait-và-state-machine)
10. **`Task` và `Thread`?** Thread là thread OS, đắt; Task là công việc tương lai, chạy trên thread pool hoặc không cần thread (I/O), có `await`, `Exception`. → [8](#8-task-chạy-song-song-whenall--whenany)
11. **I/O-bound và CPU-bound? Có bọc `Task.Run` trong ASP.NET Core không?** I/O: `await` API async thật. CPU: `Task.Run` / `Parallel`. ASP.NET Core không bọc `Task.Run` — chỉ đổi thread pool này sang thread pool khác. → [7](#7-asyncawait-và-state-machine)
12. **Gọi 3 API độc lập cho nhanh? Lỗi thì sao?** Khởi động hết rồi `await Task.WhenAll`; `await` chỉ ném lỗi đầu, xem hết ở `Exception.InnerExceptions`. Không song song trên một `DbContext`. → [8](#8-task-chạy-song-song-whenall--whenany)
13. **Vì sao `.Result` / `.Wait()` gây deadlock?** Có SynchronizationContext: thread bị chặn chờ Task, Task cần chính thread đó để chạy tiếp. ASP.NET Core không có context nhưng vẫn gây thread pool starvation. → [10](#10-configureawait-deadlock-valuetask-iasyncenumerable)
14. **Vì sao tránh `async void`?** Caller không `await` được, exception không bắt được ở caller, có thể crash process. Chỉ cho event handler. → [7](#7-asyncawait-và-state-machine)
15. **`ConfigureAwait(false)` để làm gì?** Không quay về SynchronizationContext. ASP.NET Core không cần; library NuGet nên dùng. → [10](#10-configureawait-deadlock-valuetask-iasyncenumerable)
16. **`CancellationToken` trong Web API?** Hủy hợp tác; bind từ `RequestAborted`, truyền xuống DB / HTTP để dừng khi client ngắt. Timeout bằng `CancellationTokenSource(TimeSpan)` + linked token. → [9](#9-cancellation-và-timeout)
17. **`ValueTask` khác `Task` thế nào?** Struct, tránh cấp phát khi thường xong đồng bộ; chỉ `await` một lần. Mặc định vẫn `Task`. → [10](#10-configureawait-deadlock-valuetask-iasyncenumerable)
18. **`lock` và `SemaphoreSlim`?** `lock` không cho `await` bên trong; `SemaphoreSlim(1, 1)` có `WaitAsync`, dùng được với code async. → [11](#11-thread-safety-cơ-bản)

## 16. Nguồn

- LINQ overview: https://learn.microsoft.com/en-us/dotnet/csharp/linq/ · standard query operators: https://learn.microsoft.com/en-us/dotnet/csharp/linq/standard-query-operators/
- Deferred execution và classification của toán tử: https://learn.microsoft.com/en-us/dotnet/standard/linq/deferred-execution-lazy-evaluation · https://learn.microsoft.com/en-us/dotnet/csharp/linq/standard-query-operators/classification-of-standard-query-operators-by-manner-of-execution
- Expression trees: https://learn.microsoft.com/en-us/dotnet/csharp/advanced-topics/expression-trees/
- EF Core — client vs server evaluation: https://learn.microsoft.com/en-us/ef/core/querying/client-eval
- Asynchronous programming với async / await: https://learn.microsoft.com/en-us/dotnet/csharp/asynchronous-programming/
- Task-based asynchronous pattern (TAP): https://learn.microsoft.com/en-us/dotnet/standard/asynchronous-programming-patterns/task-based-asynchronous-pattern-tap
- Cancellation in managed threads: https://learn.microsoft.com/en-us/dotnet/standard/threading/cancellation-in-managed-threads
- ConfigureAwait FAQ (.NET Blog): https://devblogs.microsoft.com/dotnet/configureawait-faq/
- `ValueTask<TResult>`: https://learn.microsoft.com/en-us/dotnet/api/system.threading.tasks.valuetask-1
- What's new in .NET 10 libraries (`LeftJoin`): https://learn.microsoft.com/en-us/dotnet/core/whats-new/dotnet-10/libraries
