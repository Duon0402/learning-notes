# LINQ và Async/Await — Sổ tay tra cứu (Mục 02)

> Ôn nhanh: lý thuyết ngắn, cú pháp, ví dụ, sơ đồ. Bài học chi tiết và thực hành: [README.md](README.md).
>
> Phiên bản tham chiếu: .NET 10 / C# 14. Ví dụ LINQ dùng dữ liệu mẫu ở mục 1.3.

## Mục lục
- [1. LINQ cơ bản](#1-linq-cơ-bản)
- [2. Deferred vs Immediate execution](#2-deferred-vs-immediate-execution)
- [3. Toán tử LINQ theo nhóm](#3-toán-tử-linq-theo-nhóm)
- [4. IEnumerable vs IQueryable](#4-ienumerable-vs-iqueryable)
- [5. Async/await cơ bản](#5-asyncawait-cơ-bản)
- [6. Task, chạy song song và kết hợp](#6-task-chạy-song-song-và-kết-hợp)
- [7. Cancellation và timeout](#7-cancellation-và-timeout)
- [8. Async nâng cao](#8-async-nâng-cao)
- [9. So sánh nhanh](#9-so-sánh-nhanh)
- [10. Bẫy hay gặp](#10-bẫy-hay-gặp)
- [11. Câu hỏi phỏng vấn hay gặp](#11-câu-hỏi-phỏng-vấn-hay-gặp)

---

## 1. LINQ cơ bản

### 1.1 LINQ là gì
LINQ (Language Integrated Query) = bộ **extension method** trên `IEnumerable<T>` (in-memory) và `IQueryable<T>` (dịch sang SQL…) để lọc, chiếu, sắp xếp, nhóm dữ liệu bằng cú pháp C#. Mọi toán tử nhận lambda và trả về sequence mới, không sửa nguồn.

### 1.2 Method syntax vs query syntax
Hai cách viết tương đương; compiler dịch query syntax sang method syntax. Thực tế dùng method syntax là chính, query syntax dễ đọc hơn khi `join`/`let` nhiều.
```csharp
// Method syntax
var names = users.Where(u => u.Age >= 18).OrderBy(u => u.Name).Select(u => u.Name);

// Query syntax
var names2 = from u in users
             where u.Age >= 18
             orderby u.Name
             select u.Name;
```

### 1.3 Dữ liệu mẫu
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
| :--- | :--- | :--- | :--- |
| 1 | An | 25 | HN |
| 2 | Binh | 17 | HCM |
| 3 | Chi | 30 | HN |
| 4 | Dung | 22 | DN |

| orders.Id | UserId | Total |
| :--- | :--- | :--- |
| 10 | 1 | 100 |
| 11 | 1 | 50 |
| 12 | 3 | 70 |

---

## 2. Deferred vs Immediate execution

### 2.1 Deferred execution
Toán tử trả về sequence (`Where`, `Select`, `OrderBy`…) **chưa chạy** khi khai báo; chỉ chạy khi **duyệt** (`foreach`, `ToList`…). Mỗi lần duyệt là chạy lại từ đầu, và thấy dữ liệu nguồn **tại thời điểm duyệt**.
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
```

### 2.2 Immediate execution
Toán tử trả về **giá trị đơn** hoặc **collection cụ thể** chạy ngay: `ToList`, `ToArray`, `ToDictionary`, `ToHashSet`, `Count`, `Sum`, `Max`, `Average`, `First`, `Single`, `Any`, `All`, `Contains`, `Aggregate`.
```csharp
var evens = numbers.Where(n => n % 2 == 0).ToList();   // chạy 1 lần, chụp kết quả
```

### 2.3 Pipeline lazy: xử lý từng phần tử
LINQ to Objects kéo **từng phần tử** qua cả chuỗi toán tử, không tạo list trung gian. `First` dừng ngay khi tìm thấy.
```mermaid
flowchart LR
    S["Nguồn: 1,2,3,4..."] -->|"từng phần tử"| W["Where n chẵn"]
    W -->|"phần tử khớp"| P["Select n x 10"]
    P --> F["First: dừng khi có kết quả"]
```
```csharp
// hugeList.Where(x => x.Id == 5).First() → chỉ duyệt tới phần tử đầu tiên có Id == 5
```
- Ngoại lệ: `OrderBy`, `GroupBy`, `Reverse`, `Distinct` (một phần) phải gom dữ liệu trước khi trả phần tử đầu.

### 2.4 `yield return` (iterator)
Method dùng `yield return` cũng là deferred: **toàn bộ thân method** (kể cả kiểm tra tham số) chỉ chạy khi bắt đầu duyệt.
```csharp
IEnumerable<string> Read(string? path)
{
    if (path is null) throw new ArgumentNullException(nameof(path));
    foreach (var line in File.ReadLines(path)) yield return line;
}
var lines = Read(null);     // KHÔNG ném gì
// foreach (var l in lines) → lúc này mới ném ArgumentNullException
```
- Muốn kiểm tra tham số ngay: tách thành method thường (kiểm tra) + local function iterator.

---

## 3. Toán tử LINQ theo nhóm

### 3.1 Lọc và chiếu: Where, Select, SelectMany
```csharp
var adults = users.Where(u => u.Age >= 18);                 // An, Chi, Dung
var dto = users.Select(u => new { u.Name, IsAdult = u.Age >= 18 });
var withIndex = users.Select((u, i) => $"{i}:{u.Name}");    // 0:An, 1:Binh...
var hnNames = users.Where(u => u.City == "HN").Select(u => u.Name);  // An, Chi
var ofType = new object[] { 1, "a", 2 }.OfType<int>();      // 1, 2
```
`SelectMany` làm phẳng collection lồng nhau:
```csharp
var groups = new[] { new[] { 1, 2 }, new[] { 3 } };
var flat = groups.SelectMany(g => g);                        // 1, 2, 3
// orders.SelectMany(o => o.Items) → tất cả Item của mọi Order trong 1 sequence
```

### 3.2 Sắp xếp
```csharp
var sorted = users.OrderBy(u => u.City).ThenByDescending(u => u.Age);
// DN: Dung 22 | HCM: Binh 17 | HN: Chi 30, An 25
```
- Sắp nhiều cấp dùng `ThenBy`; gọi `OrderBy` lần hai sẽ **sắp lại từ đầu** theo khóa mới.
- `Order()` / `OrderDescending()` (.NET 7+) sắp theo chính phần tử: `nums.Order()`.

### 3.3 Lấy phần tử
| Toán tử | 0 phần tử | 1 phần tử | Nhiều phần tử |
| :--- | :--- | :--- | :--- |
| `First()` | Exception | Trả nó | Trả cái đầu |
| `FirstOrDefault()` | `default` (`null`/`0`) | Trả nó | Trả cái đầu |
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
- Dùng `Single` khi nghiệp vụ **bảo đảm duy nhất** (tra theo khóa) để phát hiện dữ liệu sai; với EF Core `Single` sinh `TOP 2`/`LIMIT 2`, `First` sinh `TOP 1`/`LIMIT 1`.

### 3.4 Kiểm tra và tổng hợp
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
- `Max`/`Average` trên sequence rỗng (kiểu không nullable) → `InvalidOperationException`.

### 3.5 Phân trang và cắt
```csharp
int page = 2, size = 2;
var paged = users.OrderBy(u => u.Id).Skip((page - 1) * size).Take(size); // Chi, Dung
var firstAdults = users.TakeWhile(u => u.Age >= 18);   // An (dừng ở Binh)
var chunks = users.Chunk(3);                            // [An,Binh,Chi], [Dung] (.NET 6+)
```
- Phân trang luôn có `OrderBy` trước `Skip`/`Take`, nhất là với database (không có thứ tự mặc định).

### 3.6 Nhóm: GroupBy, ToLookup
`GroupBy` trả về sequence các `IGrouping<TKey, TElement>` (mỗi nhóm có `Key` và là `IEnumerable` các phần tử).
```csharp
var byCity = users.GroupBy(u => u.City)
                  .Select(g => new { City = g.Key, Count = g.Count(), AvgAge = g.Average(u => u.Age) });
```
| City | Count | AvgAge |
| :--- | :--- | :--- |
| HN | 2 | 27.5 |
| HCM | 1 | 17 |
| DN | 1 | 22 |

```csharp
var lookup = users.ToLookup(u => u.City);   // immediate, tra cứu nhiều lần
var hn = lookup["HN"];                       // An, Chi; key không có → sequence rỗng
var countBy = users.CountBy(u => u.City);    // .NET 9+: KeyValuePair<City, Count>
```

### 3.7 Join
```csharp
// Inner join
var q = users.Join(orders,
                   u => u.Id, o => o.UserId,
                   (u, o) => new { u.Name, o.Total });
```
| Name | Total |
| :--- | :--- |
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

### 3.8 Set operations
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
- So sánh dùng `Equals`/`GetHashCode`: với class thường là so reference → dùng `record`, `...By` hoặc truyền `IEqualityComparer<T>`.

### 3.9 Chuyển đổi và tạo sequence
```csharp
users.ToList();  users.ToArray();  users.ToHashSet();
users.ToDictionary(u => u.Id);          // trùng key → ArgumentException
users.ToDictionary(u => u.Id, u => u.Name);
Enumerable.Range(1, 5);                 // 1..5
Enumerable.Repeat("x", 3);              // x, x, x
Enumerable.Empty<int>();
a.Zip(b, (x, y) => x + y);              // 3, 5, 6 (ghép theo vị trí, dừng ở dãy ngắn hơn)
```

---

## 4. IEnumerable vs IQueryable

### 4.1 Khác biệt
`IEnumerable<T>` nhận **delegate** (`Func<T,bool>`), chạy trong RAM. `IQueryable<T>` nhận **expression tree** (`Expression<Func<T,bool>>`), provider (EF Core) dịch sang SQL và chạy ở database.

| | `IEnumerable<T>` | `IQueryable<T>` |
| :--- | :--- | :--- |
| Namespace | `System.Collections.Generic` | `System.Linq` |
| Lambda thành | Delegate (code đã compile) | Expression tree (dữ liệu mô tả code) |
| Chạy ở đâu | Trong RAM của app | Ở nguồn dữ liệu (SQL) |
| Lọc | Kéo hết về rồi lọc | `WHERE` trong SQL |
| Method tự viết trong lambda | Chạy bình thường | EF Core không dịch được → exception (trừ ở `Select` cuối cùng) |
| Dùng cho | Collection, kết quả đã tải | Truy vấn DB qua EF Core |

```mermaid
flowchart LR
    subgraph Q["IQueryable: lọc ở DB"]
        Q1["db.Users.Where"] --> Q2["Expression tree"] --> Q3["SQL có WHERE"] --> Q4["DB trả vài dòng"]
    end
    subgraph E["IEnumerable: lọc ở RAM"]
        E1["AsEnumerable hoặc ToList trước"] --> E2["SELECT toàn bảng"] --> E3["Kéo hết về RAM"] --> E4["Where bằng delegate"]
    end
```

### 4.2 Ví dụ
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

// Sai: Func thay vì Expression → chọn overload IEnumerable.Where → kéo cả bảng
Func<User, bool> f = u => u.IsActive;
var bad2 = db.Users.Where(f).ToList();

// Đúng: giữ dạng Expression để EF dịch được
Expression<Func<User, bool>> expr = u => u.IsActive;
var ok = db.Users.Where(expr).ToList();
```
- `db.Users.FirstOrDefault(u => u.Email == x)` → `SELECT ... WHERE Email = @p LIMIT 1` (PostgreSQL) / `SELECT TOP(1) ...` (SQL Server).
- Ghép query động: giữ biến kiểu `IQueryable<T>`, nối thêm `Where` theo điều kiện, chỉ materialize ở cuối.

---

## 5. Async/await cơ bản

### 5.1 Ý tưởng
`async`/`await` cho phép chờ I/O (DB, HTTP, file) **mà không chặn thread**. Khi gặp `await` trên Task chưa xong, method trả quyền điều khiển về caller, thread quay lại thread pool phục vụ request khác; khi I/O xong, phần còn lại chạy tiếp (continuation). **Không tạo thread mới.**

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

### 5.2 Cú pháp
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
| :--- | :--- |
| `Task` | Async không có kết quả |
| `Task<T>` | Async trả kết quả |
| `ValueTask<T>` | Thường hoàn thành đồng bộ (cache hit), hot path |
| `IAsyncEnumerable<T>` | Trả nhiều phần tử dần dần |
| `async void` | **Chỉ** cho event handler |

- Quy ước: tên method async kết thúc bằng `Async`, nhận `CancellationToken` làm tham số cuối.
- Method async chạy **đồng bộ** cho tới `await` đầu tiên gặp Task chưa hoàn thành. `await` một Task đã hoàn thành → chạy tiếp ngay, không nhường thread.

### 5.3 State machine (dưới nắp)
Compiler biến method `async` thành **state machine**: các biến local thành field, mỗi `await` là một trạng thái. Khi Task hoàn thành, `MoveNext()` được gọi để chạy tiếp từ trạng thái đó.
```mermaid
stateDiagram-v2
    [*] --> Start
    Start --> Await1: gặp await Task chưa xong
    Await1 --> Await2: Task 1 xong, MoveNext
    Await2 --> Done: Task 2 xong, MoveNext
    Done --> [*]: gán kết quả cho Task trả về
```

### 5.4 I/O-bound vs CPU-bound
| | I/O-bound | CPU-bound |
| :--- | :--- | :--- |
| Ví dụ | Gọi DB, HTTP, đọc file | Tính toán, nén ảnh, hash |
| Cách làm | `await` API async thật (`ToListAsync`, `GetAsync`) | `Task.Run` (app desktop) / `Parallel.For` |
| Trong ASP.NET Core | Luôn async | Không bọc `Task.Run` (chỉ đổi thread pool này sang thread pool khác) |

### 5.5 Exception trong async
Exception trong method async được lưu vào Task và **ném lại khi `await`**.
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
- `async void` ném exception thẳng lên context → không bắt được bằng `try/catch` ở caller, có thể crash process.

---

## 6. Task, chạy song song và kết hợp

### 6.1 Tuần tự vs song song
```csharp
// Tuần tự: tổng thời gian = t1 + t2 + t3
var a = await GetAAsync(ct);
var b = await GetBAsync(ct);

// Song song: khởi động hết rồi chờ, tổng ≈ max(t1, t2, t3)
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
- **Không** chạy song song nhiều lệnh trên cùng một `DbContext` (không thread-safe) → tuần tự, hoặc mỗi task một context.

### 6.2 WhenAll vs WhenAny
| | `Task.WhenAll` | `Task.WhenAny` |
| :--- | :--- | :--- |
| Hoàn thành khi | **Tất cả** xong | **Một** task bất kỳ xong (kể cả lỗi/hủy) |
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

### 6.3 Giới hạn số tác vụ đồng thời
```csharp
await Parallel.ForEachAsync(urls,
    new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct },
    async (url, token) => await httpClient.GetStringAsync(url, token));

var gate = new SemaphoreSlim(4);     // cách thủ công
await gate.WaitAsync(ct);
try { await DoWorkAsync(ct); } finally { gate.Release(); }
```

### 6.4 Task vs Thread
| | `Thread` | `Task` |
| :--- | :--- | :--- |
| Là gì | Thread OS thật, ~1MB stack | Đại diện cho một công việc sẽ xong trong tương lai |
| Chi phí | Đắt, tạo/hủy chậm | Rẻ, dùng thread pool hoặc không cần thread (I/O) |
| Kết quả/lỗi | Tự quản lý | `Result`, `Exception`, continuation, `await` |
| Dùng khi | Gần như không dùng trực tiếp | Mặc định |

### 6.5 Tạo Task có sẵn
```csharp
return Task.CompletedTask;                  // method không async nhưng trả Task
return Task.FromResult(cachedValue);        // trả kết quả đã có
await Task.Delay(TimeSpan.FromSeconds(1), ct);   // chờ không chặn thread
await Task.Yield();                         // ép nhường, phần sau chạy bất đồng bộ
```

---

## 7. Cancellation và timeout

### 7.1 CancellationToken
Cơ chế hủy **hợp tác**: bên gọi phát tín hiệu qua `CancellationTokenSource`, bên làm việc tự kiểm tra token. Trong ASP.NET Core, token `HttpContext.RequestAborted` bị hủy khi client ngắt kết nối → truyền xuống DB/HTTP để dừng công việc vô ích.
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

### 7.2 Timeout và kết hợp token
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
- `TaskCanceledException` kế thừa `OperationCanceledException` → bắt `OperationCanceledException` là đủ.

---

## 8. Async nâng cao

### 8.1 ConfigureAwait(false)
Mặc định `await` quay về **SynchronizationContext** ban đầu (UI thread trong WPF/WinForms, request context trong ASP.NET cũ). `ConfigureAwait(false)` bảo không cần quay về.

| Môi trường | Có SynchronizationContext | `ConfigureAwait(false)` |
| :--- | :--- | :--- |
| ASP.NET Core | Không | Không cần trong code app |
| Library dùng chung (NuGet) | Không biết caller | Nên dùng |
| WPF / WinForms / ASP.NET cũ | Có | Dùng ở code không đụng UI; thiếu nó + `.Result` → deadlock |

### 8.2 Sync over async (`.Result`, `.Wait()`)
Chặn thread để chờ Task: phí thread pool (dễ **thread pool starvation** khi tải cao) và **deadlock** nếu có SynchronizationContext.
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

### 8.3 ValueTask
Struct tránh cấp phát khi kết quả thường có sẵn (đồng bộ). Quy tắc: chỉ `await` **một lần**, không `await` đồng thời, không gọi `.Result` trước khi xong. Cần nhiều lần → `.AsTask()`.
```csharp
public ValueTask<Product?> GetAsync(int id, CancellationToken ct)
{
    if (_cache.TryGetValue(id, out var p)) return ValueTask.FromResult<Product?>(p); // không cấp phát
    return new ValueTask<Product?>(LoadAsync(id, ct));
}
```

### 8.4 IAsyncEnumerable và `await foreach`
Trả từng phần tử khi có, không chờ cả danh sách. EF Core: `AsAsyncEnumerable()`; ASP.NET Core stream JSON trực tiếp.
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

### 8.5 Fire-and-forget và background
Không gọi method async mà bỏ Task (`_ = SendEmailAsync()`) trong request: lỗi bị nuốt, có thể dùng service đã dispose. Dùng `BackgroundService` + `Channel<T>` hoặc message queue.

### 8.6 Thread-safety cơ bản
```csharp
private readonly Lock _lock = new();          // .NET 9+ (trước đó: object)
lock (_lock) { _count++; }                    // không await bên trong lock
Interlocked.Increment(ref _counter);          // tăng atomic
var cache = new ConcurrentDictionary<int, string>();
cache.GetOrAdd(1, k => $"v{k}");
```
- Cần khóa quanh `await` → `SemaphoreSlim(1, 1)` với `WaitAsync`/`Release`.

---

## 9. So sánh nhanh

| Cặp | Khác biệt cốt lõi |
| :--- | :--- |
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

---

## 10. Bẫy hay gặp
- **Duyệt query deferred nhiều lần** — mỗi lần chạy lại (với DB là thêm một truy vấn), kết quả có thể khác → `ToList()` một lần nếu cần dùng lại.
- **`ToList()` / `AsEnumerable()` quá sớm trên `IQueryable`** — kéo cả bảng về RAM rồi mới lọc → giữ `IQueryable`, chỉ materialize ở cuối.
- **Truyền `Func<>` thay vì `Expression<>` cho EF** — vô tình dùng `Enumerable.Where`, kéo cả bảng → dùng lambda trực tiếp hoặc `Expression<Func<T,bool>>`.
- **Method C# tự viết trong `Where` của EF** — không dịch được SQL → exception; tính trước ra biến hoặc viết bằng biểu thức EF hiểu được.
- **`Count() > 0`** để kiểm tra tồn tại → `Any()`.
- **`First` khi dữ liệu có thể rỗng** — `InvalidOperationException` → `FirstOrDefault` + kiểm tra null.
- **`ToDictionary` với key trùng** — `ArgumentException` → `GroupBy`/`ToLookup` hoặc `DistinctBy` trước.
- **Gọi `OrderBy` hai lần** — lần sau ghi đè thứ tự → `ThenBy`.
- **Phân trang không `OrderBy`** — thứ tự không xác định, trang trùng/thiếu dòng.
- **Kiểm tra tham số trong iterator `yield`** — không ném cho tới khi duyệt → tách method kiểm tra + local iterator.
- **`.Result` / `.Wait()`** — chặn thread, deadlock hoặc starvation → `await` xuyên suốt.
- **`async void`** — exception không bắt được, caller không chờ được → `async Task` (trừ event handler).
- **Quên `await`** — Task chạy "trôi nổi", lỗi bị nuốt, code sau chạy trước khi xong (compiler cảnh báo CS4014) → luôn `await` hoặc giữ Task để `await` sau.
- **`Task.Run` bọc I/O đồng bộ trong ASP.NET Core** — vẫn chiếm một thread, thêm chi phí chuyển → dùng API async thật.
- **`Thread.Sleep` trong code async** — chặn thread → `await Task.Delay`.
- **Không truyền `CancellationToken`** — client đã ngắt mà DB/HTTP vẫn chạy → truyền `ct` xuống tận cùng.
- **Song song trên cùng `DbContext`** — `InvalidOperationException` (context không thread-safe) → tuần tự hoặc context riêng.
- **`await` trong `lock`** — lỗi compile → `SemaphoreSlim`.
- **`await` một `ValueTask` hai lần** — hành vi không xác định → `.AsTask()` nếu cần dùng nhiều lần.
- **`ConfigureAwait(false)` rồi đụng UI** (WPF/WinForms) — chạy trên thread khác → chỉ dùng ở code không cần context.

---

## 11. Câu hỏi phỏng vấn hay gặp

**Câu 1: Deferred execution là gì? Toán tử nào chạy ngay?**
- `Where`, `Select`, `OrderBy`… chỉ dựng query, chưa chạy. Query chạy khi duyệt (`foreach`, `ToList`…), mỗi lần duyệt chạy lại từ đầu và thấy dữ liệu nguồn tại thời điểm duyệt.
- Chạy ngay: toán tử trả giá trị đơn hoặc collection cụ thể (`ToList`, `ToArray`, `Count`, `Sum`, `First`, `Any`…).
- Bẫy: duyệt một query EF hai lần → hai truy vấn DB. Cần dùng lại thì `ToList()` một lần. → xem [mục 2](#2-deferred-vs-immediate-execution)

**Câu 2: `IEnumerable<T>` và `IQueryable<T>` khác nhau thế nào?**
- `IEnumerable<T>` nhận delegate (`Func<T,bool>`), chạy trong RAM.
- `IQueryable<T>` nhận expression tree (`Expression<Func<T,bool>>`), provider (EF Core) dịch sang SQL và chạy ở DB.
- Với EF: giữ `IQueryable` để `WHERE`, `ORDER BY`, phân trang chạy ở DB; chỉ materialize ở cuối. → xem [mục 4](#4-ienumerable-vs-iqueryable)

**Câu 3: API danh sách user chạy rất chậm, code là `db.Users.ToList().Where(u => u.IsActive)`. Lỗi ở đâu?**
- `ToList()` trước → `SELECT` cả bảng về RAM rồi mới lọc.
- Sửa: `db.Users.Where(u => u.IsActive)...ToListAsync()` để lọc ở DB.
- Bẫy tương tự: truyền biến `Func<User,bool>` vào `Where` → chọn overload `Enumerable.Where`, cũng kéo cả bảng. Dùng `Expression<Func<User,bool>>`. → xem [mục 4](#4-ienumerable-vs-iqueryable)

**Câu 4: `First`, `FirstOrDefault`, `Single`, `SingleOrDefault` khác nhau thế nào?**
- `First`: lấy phần tử đầu, rỗng → exception. `FirstOrDefault`: rỗng → `default` (`null`/`0`).
- `Single`: bắt buộc đúng 1, rỗng hoặc nhiều hơn 1 → exception. `SingleOrDefault`: rỗng → `default`, nhiều hơn 1 → vẫn exception.
- Dùng `Single` khi nghiệp vụ bảo đảm duy nhất (tra theo khóa) để phát hiện dữ liệu sai. Với EF, `Single` sinh `LIMIT 2`/`TOP 2`, `First` sinh `LIMIT 1`/`TOP 1`. → xem [mục 3](#3-toán-tử-linq-theo-nhóm)

**Câu 5: Vì sao nên dùng `Any()` thay `Count() > 0`?**
- `Any()` dừng ngay ở phần tử đầu tiên (với EF dịch thành `EXISTS`).
- `Count()` trên `IEnumerable` thuần phải đếm hết. → xem [mục 9](#9-so-sánh-nhanh)

**Câu 6: `Select` và `SelectMany` khác nhau thế nào?**
- `Select`: 1 phần tử → 1 kết quả.
- `SelectMany`: 1 phần tử → nhiều kết quả rồi làm phẳng thành một sequence. Ví dụ `orders.SelectMany(o => o.Items)` → mọi Item của mọi Order. → xem [mục 3](#3-toán-tử-linq-theo-nhóm)

**Câu 7: `async`/`await` hoạt động thế nào? Có tạo thread mới không?**
- Không tạo thread mới. Gặp `await` trên Task chưa xong → method trả quyền về caller, thread quay lại thread pool phục vụ việc khác; I/O xong thì phần còn lại chạy tiếp (continuation).
- Compiler biến method `async` thành state machine: biến local thành field, mỗi `await` là một trạng thái, `MoveNext()` chạy tiếp.
- Method chạy đồng bộ cho tới `await` đầu tiên gặp Task chưa hoàn thành. → xem [mục 5](#5-asyncawait-cơ-bản)

**Câu 8: `Task` và `Thread` khác nhau thế nào?**
- `Thread`: thread OS thật, ~1MB stack, tạo/hủy đắt, tự quản lý kết quả/lỗi.
- `Task`: đại diện công việc sẽ xong trong tương lai, rẻ, dùng thread pool hoặc không cần thread (I/O); có `Result`, `Exception`, `await`.
- Thực tế gần như không dùng `Thread` trực tiếp. → xem [mục 6](#6-task-chạy-song-song-và-kết-hợp)

**Câu 9: I/O-bound và CPU-bound khác nhau thế nào? Có nên bọc `Task.Run` trong ASP.NET Core?**
- I/O-bound (DB, HTTP, file): `await` API async thật (`ToListAsync`, `GetAsync`), không chiếm thread khi chờ.
- CPU-bound (tính toán, nén ảnh): `Task.Run` (app desktop) hoặc `Parallel.For`.
- Trong ASP.NET Core không bọc `Task.Run`: chỉ đổi thread pool này sang thread pool khác, thêm chi phí. → xem [mục 5](#5-asyncawait-cơ-bản)

**Câu 10: Cần gọi 3 API độc lập trong một request. Viết thế nào cho nhanh? Lỗi thì sao?**
- Khởi động hết rồi `await Task.WhenAll(...)` → tổng thời gian ≈ max thay vì tổng.
- `await` WhenAll chỉ ném exception đầu tiên; muốn xem hết thì đọc `task.Exception.InnerExceptions`.
- Giới hạn số việc đồng thời: `Parallel.ForEachAsync` với `MaxDegreeOfParallelism` hoặc `SemaphoreSlim`.
- Bẫy: không chạy song song nhiều lệnh trên cùng một `DbContext` (không thread-safe). → xem [mục 6](#6-task-chạy-song-song-và-kết-hợp)

**Câu 11: Vì sao `.Result` / `.Wait()` có thể gây deadlock?**
- Chặn thread để chờ Task. Nếu có SynchronizationContext (UI thread WPF/WinForms, ASP.NET cũ): thread bị chặn chờ Task, còn Task cần quay về đúng thread đó để chạy tiếp → deadlock.
- ASP.NET Core không có SynchronizationContext nên thường không deadlock, nhưng vẫn phí thread → thread pool starvation khi tải cao.
- Cách đúng: "async all the way". → xem [mục 8](#8-async-nâng-cao)

**Câu 12: Vì sao tránh `async void`?**
- Caller không `await` được, không biết khi nào xong.
- Exception ném thẳng lên context, `try/catch` ở caller không bắt được, có thể crash process.
- Chỉ dùng cho event handler; còn lại dùng `async Task`. → xem [mục 5](#5-asyncawait-cơ-bản)

**Câu 13: `ConfigureAwait(false)` để làm gì? Trong ASP.NET Core có cần không?**
- Bảo `await` không cần quay về SynchronizationContext ban đầu.
- ASP.NET Core không có SynchronizationContext → không cần trong code app.
- Library dùng chung (NuGet) nên dùng vì không biết caller chạy ở đâu. WPF/WinForms: dùng ở code không đụng UI. → xem [mục 8](#8-async-nâng-cao)

**Câu 14: `CancellationToken` dùng để làm gì trong Web API?**
- Hủy hợp tác: bên gọi phát tín hiệu, bên làm việc tự kiểm tra (`ThrowIfCancellationRequested`) hoặc truyền xuống API async.
- Trong ASP.NET Core, token bind từ `HttpContext.RequestAborted`, bị hủy khi client ngắt kết nối → truyền xuống DB/HTTP để dừng việc vô ích.
- Timeout: `new CancellationTokenSource(TimeSpan)` + `CreateLinkedTokenSource`. Bắt `OperationCanceledException` là đủ (`TaskCanceledException` kế thừa nó). → xem [mục 7](#7-cancellation-và-timeout)

**Câu 15: `ValueTask` khác `Task` thế nào? Khi nào dùng?**
- `ValueTask` là struct, tránh cấp phát khi kết quả thường có sẵn đồng bộ (cache hit, hot path).
- Quy tắc: chỉ `await` một lần, không `await` đồng thời, không `.Result` trước khi xong; cần nhiều lần → `.AsTask()`.
- Mặc định vẫn dùng `Task`. → xem [mục 8](#8-async-nâng-cao)
