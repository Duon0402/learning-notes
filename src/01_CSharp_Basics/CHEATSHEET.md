# C# nền tảng — Sổ tay tra cứu (Mục 01)

> **Dùng khi:** cần nhớ lại kiểu dữ liệu, class / struct / record, generics, nullable, GC và cú pháp C# hay dùng; ôn phỏng vấn.
> **Phiên bản:** .NET 10 (`net10.0`, `<Nullable>enable</Nullable>` trong `CSharpBasics.csproj`) · C# 14.
> **Bài học đầy đủ:** [README.md](README.md) · **Code:** `src/01_CSharp_Basics/` — `01_ValueVsReference.cs`, `02_BoxingUnboxing.cs`, `03_ClassVsStruct.cs`, `04_GenericsConstraints.cs`, `05_NullableSafety.cs`, gọi từ `Program.cs`.

## Mục lục

- [0. Tra nhanh](#0-tra-nhanh)
- **Khái niệm**
  - [1. Nền tảng .NET: CLR, IL, JIT](#1-nền-tảng-net-clr-il-jit)
  - [2. Value type và reference type](#2-value-type-và-reference-type)
  - [3. Boxing và unboxing](#3-boxing-và-unboxing)
  - [4. Truyền tham số: by value, ref, out, in](#4-truyền-tham-số-by-value-ref-out-in)
  - [5. Kiểu dựng sẵn, var, const, ép kiểu, enum](#5-kiểu-dựng-sẵn-var-const-ép-kiểu-enum)
  - [6. Class, struct, record](#6-class-struct-record)
  - [7. OOP: kế thừa, đa hình, interface](#7-oop-kế-thừa-đa-hình-interface)
  - [8. Generics và constraint](#8-generics-và-constraint)
  - [9. Nullable](#9-nullable)
  - [10. String](#10-string)
  - [11. Collections](#11-collections)
  - [12. Exception](#12-exception)
  - [13. Bộ nhớ, GC và IDisposable](#13-bộ-nhớ-gc-và-idisposable)
  - [14. Delegate, lambda, event](#14-delegate-lambda-event)
  - [15. Tính năng ngôn ngữ hiện đại](#15-tính-năng-ngôn-ngữ-hiện-đại)
- **Thực hành**
  - [16. Chạy 5 demo của mục](#16-chạy-5-demo-của-mục)
- **Tra cứu**
  - [17. So sánh nhanh: chọn cái nào](#17-so-sánh-nhanh-chọn-cái-nào)
  - [18. Bẫy hay gặp](#18-bẫy-hay-gặp)
  - [19. Câu hỏi phỏng vấn](#19-câu-hỏi-phỏng-vấn)
  - [20. Nguồn](#20-nguồn)

---

## 0. Tra nhanh

| Cần làm gì | Lệnh / API / cú pháp | Xem |
|---|---|---|
| Biết gán là copy dữ liệu hay copy reference | value type (`struct`, `int`) copy; reference type (`class`) chung object | [2](#2-value-type-và-reference-type) |
| Tránh boxing với value type | Generic: `List<int>`, `Dictionary<TKey,TValue>` thay `ArrayList`, `Hashtable` | [3](#3-boxing-và-unboxing) |
| Trả thêm một giá trị từ method | `out`: `int.TryParse("42", out var n)` | [4](#4-truyền-tham-số-by-value-ref-out-in) |
| Truyền struct lớn không copy | `in` + `readonly struct` | [6](#6-class-struct-record) |
| Tính tiền không sai số | `decimal` (hậu tố `m`) | [5](#5-kiểu-dựng-sẵn-var-const-ép-kiểu-enum) |
| Bắt tràn số | `checked { ... }` | [5](#5-kiểu-dựng-sẵn-var-const-ép-kiểu-enum) |
| Hằng dùng chung giữa nhiều assembly | `static readonly` thay `public const` | [5](#5-kiểu-dựng-sẵn-var-const-ép-kiểu-enum) |
| DTO / value object so sánh theo giá trị | `record`, copy và sửa bằng `with` | [6](#6-class-struct-record) |
| Bắt buộc gán property khi tạo object | `required` + `init` | [6](#6-class-struct-record) |
| Inject dependency gọn | Primary constructor `class OrderService(IRepo repo)` | [6](#6-class-struct-record) |
| Ràng buộc kiểu generic | `where T : class, IEntity<TId>, new()` | [8](#8-generics-và-constraint) |
| Giá trị dự phòng khi null | `??`, `?.`, `??=` | [9](#9-nullable) |
| Guard tham số | `ArgumentNullException.ThrowIfNull(x)` | [9](#9-nullable) |
| Nối chuỗi trong vòng lặp | `StringBuilder`, `string.Join` | [10](#10-string) |
| Đọc theo key không ném lỗi | `dict.TryGetValue(key, out var v)` | [11](#11-collections) |
| Ném lại exception giữ stack trace | `throw;` | [12](#12-exception) |
| Giải phóng connection / file | `using var x = ...;` / `await using` | [13](#13-bộ-nhớ-gc-và-idisposable) |
| Phân nhánh theo kiểu / giá trị | `switch` expression + pattern | [15](#15-tính-năng-ngôn-ngữ-hiện-đại) |

---

## 1. Nền tảng .NET: CLR, IL, JIT

**Là gì** — C# được Roslyn compile thành **IL** (Intermediate Language) trong `.dll`. Lúc chạy, **CLR** nạp assembly, **JIT** dịch từng method sang mã máy ở **lần gọi đầu tiên** rồi cache lại. CLR còn lo GC, type safety, exception, thread.

**Sơ đồ**

```mermaid
flowchart LR
    A["Code C# .cs"] --> B["Roslyn compiler"]
    B --> C["Assembly .dll chứa IL + metadata"]
    C --> D["CLR nạp assembly"]
    D --> E["JIT: IL sang mã máy khi method được gọi lần đầu"]
    E --> F["CPU thực thi"]
```

**.NET hiện đại và .NET Framework**

| | .NET Framework | .NET (5+, trước là .NET Core) |
|---|---|---|
| Nền tảng | Chỉ Windows | Windows, Linux, macOS |
| Phiên bản | Dừng ở 4.8.x, chỉ bảo trì | Mỗi năm 1 bản (tháng 11) |
| Mã nguồn | Đóng (phần lớn) | Open source |
| Dùng khi | Bảo trì hệ thống cũ | Mọi project mới |

**Thuật ngữ**

| Khái niệm | Ý nghĩa |
|---|---|
| CTS | Common Type System: quy tắc kiểu chung, `int` trong C# = `System.Int32` |
| BCL | Base Class Library: `System.*` (collection, IO, LINQ, HTTP…) |
| Assembly | Đơn vị deploy (`.dll` / `.exe`), chứa IL + metadata + manifest |
| Namespace | Nhóm logic tên kiểu, không liên quan tới file vật lý |

**Lưu ý**
- **LTS** (bản chẵn: 8, 10) hỗ trợ 3 năm. **STS** (bản lẻ: 9, 11) hỗ trợ 2 năm (từ .NET 9; trước đó 18 tháng).
- Library cần chạy cả .NET Framework 4.8 lẫn .NET hiện đại → target `netstandard2.0`.
- **Tiered compilation**: JIT nhanh trước (tier 0), method gọi nhiều được JIT lại tối ưu hơn (tier 1).
- **Native AOT**: biên dịch sẵn sang mã máy lúc publish → khởi động nhanh, ít RAM; đổi lại hạn chế reflection động, không nạp assembly lúc runtime, phải trim-safe.

## 2. Value type và reference type

**Là gì**
- **Value type** (kế thừa gián tiếp từ `System.ValueType`): biến chứa **dữ liệu**, gán / truyền tham số = copy toàn bộ bit (**value semantics**), hai biến độc lập.
- **Reference type**: dữ liệu luôn nằm trên **managed heap** (GC dọn), biến chỉ giữ **reference** (8 byte trên 64-bit, 4 byte trên 32-bit). Gán = copy reference (**reference semantics**), hai biến cùng trỏ một object.

| | Value type | Reference type |
|---|---|---|
| Ví dụ | `int`, `bool`, `decimal`, `struct`, `enum`, `int?`, `record struct` | `class`, `string`, array, `delegate`, `record` |
| Biến chứa | Dữ liệu | Reference |
| Gán / truyền tham số | Copy giá trị | Copy reference |
| Nằm ở đâu | Nơi khai báo: local → stack; field của class / phần tử array / bị box → heap (inline trong object chứa nó) | Luôn trên managed heap |
| Giá trị mặc định | `0`, `false`… | `null` |

**Ví dụ** (`01_ValueVsReference.cs`)

```csharp
struct PointVal { public int X; }
class PointRef { public int X; }

var v1 = new PointVal { X = 10 };
var v2 = v1;  v2.X = 999;   // v1.X == 10  (copy)
var r1 = new PointRef { X = 10 };
var r2 = r1;  r2.X = 999;   // r1.X == 999 (cùng object)
```

**Sơ đồ**

```mermaid
flowchart LR
    subgraph Stack
        v1["v1: X=10"]
        v2["v2: X=999"]
        r1["r1: ref"]
        r2["r2: ref"]
    end
    subgraph Heap
        obj["PointRef object: X=999"]
    end
    r1 --> obj
    r2 --> obj
```

**Lưu ý**
- "Value type luôn nằm trên stack" là **sai**. `int[] arr = new int[1000]`: mảng là reference type nên nằm trên heap, 1000 phần tử `int` nằm **inline liên tục** trong khối nhớ của mảng.
- Stack thu hồi tự động khi method return; heap do GC thu hồi (mục 13).

→ README [2.A](README.md#a-value-types-vs-reference-types)

## 3. Boxing và unboxing

**Là gì**
- **Boxing**: chuyển ngầm value type → `object` / interface. CLR cấp phát object mới trên heap (kèm object header) và copy giá trị vào.
- **Unboxing**: cast tường minh từ object về value type; phải cast **đúng kiểu gốc**, sai → `InvalidCastException` lúc runtime.

**Ví dụ** (`02_BoxingUnboxing.cs`)

```csharp
int original = 23;
object boxed = original;         // boxing: cấp phát trên heap
int unboxed = (int)boxed;        // OK
short wrong = (short)boxed;      // InvalidCastException (gốc là int)
long ok = (long)(int)boxed;      // unbox về int rồi mới convert
```

**Lưu ý**
- Boxing liên tục trong vòng lặp nóng → nhiều object rác → GC Gen0 chạy dày.
- Tránh bằng generic (`List<int>` thay `ArrayList`); tránh gọi method interface trên struct trong vòng lặp nóng.
- `int?` không có giá trị khi box → ra `null`, không cấp phát (mục 9).

→ README [2.B](README.md#b-boxing--unboxing)

## 4. Truyền tham số: by value, ref, out, in

**Là gì** — Mặc định C# truyền **by value** (với reference type là copy **reference**). `ref` / `out` / `in` truyền chính biến.

| Từ khóa | Phải gán trước khi truyền | Method phải gán | Method được sửa | Dùng khi |
|---|---|---|---|---|
| (không) | Có | — | Sửa bản copy | Mặc định |
| `ref` | Có | Không | Có | Cần sửa biến của caller |
| `out` | Không | **Bắt buộc** | Có | Trả thêm giá trị (`TryParse`) |
| `in` | Có | Không | Không (read-only) | Truyền struct lớn không copy |

**Ví dụ**

```csharp
void Reset(PointRef p) { p = new PointRef(); }  // không ảnh hưởng caller
void Change(PointRef p) { p.X = 1; }            // caller thấy X = 1
void Swap(ref int a, ref int b) => (a, b) = (b, a);

if (int.TryParse("42", out var n)) Console.WriteLine(n); // 42
```

**Lưu ý** — Truyền `in` một struct **không** `readonly` → compiler có thể tạo defensive copy trước mỗi lời gọi method (mục 6).

## 5. Kiểu dựng sẵn, var, const, ép kiểu, enum

**Kiểu dựng sẵn hay dùng**

| C# | .NET | Kích thước | Ghi chú |
|---|---|---|---|
| `bool` | `Boolean` | 1 byte | `true` / `false` |
| `byte` | `Byte` | 1 byte | 0..255 |
| `int` | `Int32` | 4 byte | ±2,1 tỉ |
| `long` | `Int64` | 8 byte | hậu tố `L` |
| `double` | `Double` | 8 byte | dấu phẩy động nhị phân, có sai số |
| `decimal` | `Decimal` | 16 byte | thập phân chính xác → **tiền tệ**, hậu tố `m` |
| `char` | `Char` | 2 byte | UTF-16 |
| `string` | `String` | — | reference type, immutable |
| `object` | `Object` | — | gốc của mọi kiểu |

```csharp
Console.WriteLine(0.1 + 0.2 == 0.3);     // False (double có sai số)
Console.WriteLine(0.1m + 0.2m == 0.3m);  // True  (decimal)
int big = int.MaxValue;
Console.WriteLine(big + 1);              // -2147483648 (tràn số, không báo lỗi)
// checked { big + 1 } → ném OverflowException
```

**`var`, `dynamic`, `const`, `readonly`**

| | Kiểm tra kiểu | Ghi chú |
|---|---|---|
| `var` | Compile-time | Compiler suy ra kiểu, vẫn static typing |
| `dynamic` | Runtime | Bỏ kiểm tra compile, lỗi mới lộ khi chạy |
| `const` | Compile-time | Giá trị được **chép vào** assembly gọi tới; chỉ kiểu nguyên thủy / string |
| `readonly` | Runtime | Gán trong khai báo hoặc constructor; mọi kiểu |
| `static readonly` | Runtime | Hằng "mềm" dùng chung, đổi giá trị không cần build lại caller |

**Ép kiểu và kiểm tra kiểu**

```csharp
object o = "hello";
string s1 = (string)o;          // cast: sai kiểu → InvalidCastException
string? s2 = o as string;       // sai kiểu → null (chỉ dùng cho reference / nullable)
if (o is string s3) Console.WriteLine(s3.Length);   // pattern: kiểm tra + gán
int n = Convert.ToInt32("12");  // convert giữa kiểu
int p = int.Parse("12");        // sai định dạng → FormatException
bool okParse = int.TryParse("x", out int r); // false, r = 0
```

**Enum**

```csharp
enum OrderStatus { Pending = 0, Paid = 1, Shipped = 2 }

[Flags]
enum Permission { None = 0, Read = 1, Write = 2, Delete = 4 }

var p = Permission.Read | Permission.Write;
Console.WriteLine(p.HasFlag(Permission.Write)); // True
Console.WriteLine(p);                           // Read, Write
var st = Enum.Parse<OrderStatus>("Paid");       // OrderStatus.Paid
```

**Lưu ý**
- Đổi `public const` trong library mà không build lại app gọi → app vẫn dùng giá trị cũ.
- Enum là value type, kiểu nền mặc định `int`. Cast số bất kỳ vào enum vẫn hợp lệ → validate bằng `Enum.IsDefined`.

## 6. Class, struct, record

**Là gì**
- **`class`**: reference type, có kế thừa, là lựa chọn **mặc định**.
- **`struct`**: value type, không kế thừa (chỉ implement interface).
- **`record`**: kiểu so sánh **theo giá trị**, có sẵn `Equals` / `GetHashCode` / `ToString`, hỗ trợ `with`. Hợp cho DTO, value object, message.

**Khi nào chọn struct** (Microsoft design guidelines) — mặc định chọn `class`; chỉ chọn `struct` khi đủ cả 4: (1) đại diện một giá trị logic đơn lẻ (như `int`, `double`); (2) kích thước instance dưới 16 byte; (3) bất biến; (4) không bị box thường xuyên.

**Cú pháp: class**

```csharp
public class Product
{
    private decimal _price;                     // field
    public string Name { get; set; } = "";      // auto-property
    public decimal Price
    {
        get => _price;
        set => _price = value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }
    public string Sku { get; init; } = "";      // chỉ gán lúc khởi tạo
    public static int Count { get; private set; }

    public Product(string name) { Name = name; Count++; }
}

var p = new Product("Pen") { Price = 2m, Sku = "P-01" };
```

**Cú pháp: `readonly struct` + `in`** (`03_ClassVsStruct.cs`, 2 `double` = 16 byte)

```csharp
public readonly struct Vector2D
{
    public double X { get; }
    public double Y { get; }
    public Vector2D(double x, double y) { X = x; Y = y; }

    // in: truyền reference chỉ đọc; readonly struct → không có defensive copy
    public double DistanceTo(in Vector2D other)
    {
        double dx = other.X - X;
        double dy = other.Y - Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }
}

var v1 = new Vector2D(3.0, 4.0);
var v2 = new Vector2D(6.0, 8.0);
Console.WriteLine($"{v1.DistanceTo(in v2):F2}");   // 5.00
```

- **Defensive copy**: gọi method trên struct thường qua `in` / `readonly` field → compiler âm thầm tạo bản copy trước mỗi lời gọi để bảo đảm bản gốc không bị đổi. `readonly struct` bỏ được chi phí này.

**Cú pháp: record**

```csharp
public record User(string Name, int Age);          // record class: reference type
public record struct Point(int X, int Y);          // value type, property có setter
public readonly record struct Money(decimal Amount, string Currency);

var a = new User("An", 20);
var b = new User("An", 20);
Console.WriteLine(a == b);                  // True  (so theo giá trị)
Console.WriteLine(ReferenceEquals(a, b));   // False (2 object khác nhau)
var c = a with { Age = 21 };                // copy, đổi Age
Console.WriteLine(c);                       // User { Name = An, Age = 21 }
var (name, age) = c;                        // deconstruct
```

**Cú pháp: required, init, primary constructor**

```csharp
public class Order
{
    public Guid Id { get; } = Guid.NewGuid();
    public required string Customer { get; init; }   // required (C# 11): bắt buộc gán
    public List<string> Items { get; } = [];
}
var o = new Order { Customer = "An" };               // thiếu Customer → lỗi compile

// Primary constructor cho class (C# 12): tham số dùng được trong cả class
public class OrderService(IOrderRepository repo, ILogger<OrderService> logger)
{
    public Order? Get(Guid id)
    {
        logger.LogInformation("Get {Id}", id);
        return repo.Find(id);
    }
}
```

**So sánh**

| | `class` | `struct` | `record` (class) | `record struct` |
|---|---|---|---|---|
| Loại | Reference | Value | Reference | Value |
| `==` mặc định | So reference | Không có (phải tự định nghĩa) | So giá trị | So giá trị |
| Kế thừa | Có | Không | Có (giữa record) | Không |
| `with` | Không | Có (C# 10+) | Có | Có |
| Dùng khi | Entity, service, có hành vi | Giá trị nhỏ bất biến | DTO, value object | Value object nhỏ |

**`static`, `partial`, `sealed`, `abstract`**

| Từ khóa | Trên class | Trên member |
|---|---|---|
| `static` | Không tạo instance, chỉ chứa member static (utility, extension) | Thuộc về kiểu, dùng chung |
| `abstract` | Không `new` được, làm base | Không có thân, lớp con bắt buộc `override` |
| `sealed` | Không cho kế thừa (JIT tối ưu gọi hàm tốt hơn) | Chặn override tiếp ở lớp con |
| `partial` | Chia class ra nhiều file (code generator) | `partial` method |

**Lưu ý**
- **Mutable struct** là bẫy: sửa qua property / phần tử collection chỉ sửa bản copy.
- Tham số primary constructor của `class` **không** tự thành property (khác `record`); nó là biến captured, có thể bị gán lại.

→ README [2.C](README.md#c-class-vs-struct--tối-ưu-hóa-readonly-struct)

## 7. OOP: kế thừa, đa hình, interface

**Là gì**

| Tính chất | Ý nghĩa ngắn | Trong C# |
|---|---|---|
| Encapsulation | Ẩn dữ liệu, chỉ lộ thao tác hợp lệ | `private` field + property / method |
| Inheritance | Tái sử dụng, quan hệ "is-a" | `class Dog : Animal` |
| Polymorphism | Cùng lời gọi, hành vi theo kiểu thực | `virtual` / `override`, interface |
| Abstraction | Chỉ lộ cái cần, giấu chi tiết | `abstract class`, `interface` |

**Ví dụ: kế thừa và đa hình**

```csharp
public abstract class Shape
{
    public abstract double Area();                    // bắt buộc override
    public virtual string Describe() => $"Area={Area():F2}";
}
public class Circle(double r) : Shape
{
    public override double Area() => Math.PI * r * r;
}
public sealed class Square(double a) : Shape
{
    public override double Area() => a * a;
    public override string Describe() => "Square: " + base.Describe();
}

Shape[] shapes = [new Circle(1), new Square(2)];
foreach (var s in shapes) Console.WriteLine(s.Describe());
// Area=3.14
// Square: Area=4.00
```

```mermaid
classDiagram
    class Shape {
        <<abstract>>
        +Area() double
        +Describe() string
    }
    Shape <|-- Circle
    Shape <|-- Square
```

**Ví dụ: `override` và `new` (method hiding)**

```csharp
class Base { public virtual string Hi() => "Base"; public string Name() => "Base"; }
class Derived : Base
{
    public override string Hi() => "Derived";     // đa hình thật
    public new string Name() => "Derived";        // che giấu, không đa hình
}
Base b = new Derived();
Console.WriteLine(b.Hi());    // Derived (theo kiểu runtime)
Console.WriteLine(b.Name());  // Base    (theo kiểu khai báo)
```

**Interface và abstract class**

| | Interface | Abstract class |
|---|---|---|
| Đa kế thừa | Implement nhiều interface | Chỉ 1 base class |
| State (field) | Không có instance field | Có field, constructor |
| Thân method | Được có default implementation (C# 8+) | Có |
| Quan hệ | "can-do" (hợp đồng) | "is-a" (khung chung) |
| Dùng khi | DI, mock test, tách phụ thuộc | Chia sẻ code + state giữa các lớp con cùng họ |

```csharp
public interface IOrderRepository
{
    Order? Find(Guid id);
    void Add(Order order);
}
```

**Access modifiers**

| Modifier | Truy cập từ |
|---|---|
| `public` | Mọi nơi |
| `private` | Chỉ trong kiểu đó (**mặc định cho member**) |
| `protected` | Kiểu đó + lớp con |
| `internal` | Cùng assembly (**mặc định cho class top-level**) |
| `protected internal` | Cùng assembly **hoặc** lớp con |
| `private protected` | Lớp con **và** cùng assembly |
| `file` (C# 11) | Chỉ trong file đó (kiểu top-level) |

**Extension method** — thêm method "giả" vào kiểu có sẵn mà không sửa / kế thừa. Là method `static` → chỉ thấy member `public` / `internal`, không thấy `private`. Kiểu đã có instance method cùng chữ ký → instance method được ưu tiên.

```csharp
public static class StringExtensions
{
    public static bool IsBlank(this string? s) => string.IsNullOrWhiteSpace(s);
}
Console.WriteLine("  ".IsBlank()); // True
```

## 8. Generics và constraint

**Là gì** — Viết code một lần cho nhiều kiểu: **type-safe ở compile-time**, tái sử dụng, và **không boxing** với value type.

**Cú pháp**

```csharp
public class Repository<T> where T : class
{
    private readonly List<T> _items = [];
    public void Add(T item) => _items.Add(item);
    public IReadOnlyList<T> All() => _items;
}

public static T Max<T>(T a, T b) where T : IComparable<T>
    => a.CompareTo(b) >= 0 ? a : b;

Console.WriteLine(Max(3, 7));        // 7 (T suy ra là int)
Console.WriteLine(Max("a", "b"));    // b
```

**Constraints**

| Constraint | Nghĩa |
|---|---|
| `where T : struct` | Value type không nullable |
| `where T : class` | Reference type (`class?` cho phép nullable) |
| `where T : notnull` | Không nullable (value hoặc reference) |
| `where T : unmanaged` | Value type không chứa reference (dùng với pointer, `Span`) |
| `where T : new()` | Có constructor public không tham số → viết được `new T()`; luôn đứng **cuối** |
| `where T : BaseClass` | Là / kế thừa `BaseClass` |
| `where T : IInterface` | Implement interface |
| `where T : U` | T là / kế thừa tham số kiểu U |

**Ví dụ** (`04_GenericsConstraints.cs`) — kết hợp nhiều constraint

```csharp
public class GenericRepository<TEntity, TId>
    where TEntity : class, IEntity<TId>, new()
    where TId : struct                       // Id là value type không null (int, Guid…)
{
    private readonly List<TEntity> _storage = new();

    public TEntity CreateAndPersist(TId id)
    {
        TEntity entity = new TEntity();      // hợp lệ nhờ new()
        entity.Id = id;                      // hợp lệ nhờ IEntity<TId>
        _storage.Add(entity);
        return entity;
    }
}

var repo = new GenericRepository<Product, int>();
var p = repo.CreateAndPersist(101);          // p.Id == 101
```

**Covariance / contravariance**

| | Từ khóa | Hướng | Ví dụ |
|---|---|---|---|
| Covariance | `out T` | T chỉ là **đầu ra** → kiểu con gán sang kiểu cha | `IEnumerable<string>` → `IEnumerable<object>` |
| Contravariance | `in T` | T chỉ là **đầu vào** → kiểu cha gán sang kiểu con | `Action<object>` → `Action<string>` |

```csharp
IEnumerable<object> objs = new List<string> { "a" };   // OK (out T)
Action<object> printAny = o => Console.WriteLine(o);
Action<string> printStr = printAny;                     // OK (in T)
// List<object> l = new List<string>();  → lỗi: List<T> không variant
```

**Lưu ý** — `where T : struct, new()` → lỗi compile: constraint `new()` không dùng chung với `struct` (struct đã ngầm có constructor không tham số).

→ README [2.D](README.md#d-generics--type-parameter-constraints-where-t--)

## 9. Nullable

**Là gì**
- **Nullable value type** `int?` = `Nullable<int>`: struct gồm `Value` + cờ `HasValue`. Box một `int?` không có giá trị → ra `null` thuần, **không** cấp phát object trên heap.
- **Nullable reference type (NRT)**, từ C# 8: bật `<Nullable>enable</Nullable>` → compiler phân tích luồng tĩnh và **cảnh báo** khả năng dereference null. Chỉ là metadata compile-time: **không** đổi kích thước object hay mã máy lúc runtime.

**Ví dụ** (`05_NullableSafety.cs`)

```csharp
int? nullableInt = null;
Console.WriteLine(nullableInt.HasValue);   // False
Console.WriteLine(nullableInt ?? -1);      // -1
object? boxedNull = nullableInt;
Console.WriteLine(boxedNull is null);      // True: box int? rỗng ra null thật

string? bio = null;
int length = bio?.Length ?? 0;             // 0
// nullableInt.Value khi null → InvalidOperationException
```

```csharp
string name = "An";      // không được null
string? nick = null;     // có thể null
Console.WriteLine(nick.Length);    // cảnh báo CS8602
if (nick is not null) Console.WriteLine(nick.Length);  // OK sau khi kiểm tra
Console.WriteLine(nick!.Length);   // '!' tắt cảnh báo, null thật vẫn ném NRE
```

**Toán tử null**

| Toán tử | Ví dụ | Ý nghĩa |
|---|---|---|
| `?.` | `user?.Address?.City` | Null thì trả null, không gọi tiếp |
| `?[]` | `arr?[0]` | Tương tự cho indexer |
| `??` | `name ?? "N/A"` | Vế trái null thì lấy vế phải |
| `??=` | `cache ??= Load()` | Gán nếu đang null |
| `!` | `name!` | Null-forgiving: chỉ tắt cảnh báo compiler |
| `is null` / `is not null` | `if (x is null)` | So null an toàn (không bị `==` overload ảnh hưởng) |

```csharp
ArgumentNullException.ThrowIfNull(order);              // guard clause
ArgumentException.ThrowIfNullOrWhiteSpace(customer);
```

**Lưu ý** — Không lạm dụng `!` để tắt cảnh báo; chỉ dùng khi logic bảo đảm chắc object đã khởi tạo (ví dụ `= null!` cho property được framework gán).

→ README [2.E](README.md#e-hệ-thống-nullable-value-types-vs-reference-types)

## 10. String

**Là gì** — `string` là reference type **immutable**: mọi thao tác "sửa" tạo chuỗi mới. Literal được **intern** (dùng chung một instance).

**Cú pháp**

```csharp
var name = "An"; var total = 1234.5m;
var s1 = "Hi " + name;                        // nối
var s2 = $"Hi {name}, total {total:N2}";      // interpolation + format
var path = @"C:\data\file.txt";               // verbatim: không escape
var json = """
    { "name": "An" }
    """;                                      // raw string literal (C# 11)
var s3 = $$"""{ "name": "{{name}}" }""";      // raw + interpolation
```

| Method | Ví dụ → kết quả |
|---|---|
| `Split` | `"a,b,c".Split(',')` → `["a","b","c"]` |
| `string.Join` | `string.Join("-", ["a","b"])` → `"a-b"` |
| `Substring` | `"Hello".Substring(1, 3)` → `"ell"` |
| Range | `"Hello"[1..4]` → `"ell"`, `"Hello"[^1]` → `'o'` |
| `Contains` / `StartsWith` | `"Hello".StartsWith("He")` → `True` |
| `Replace` | `"a-b".Replace("-", "+")` → `"a+b"` |
| `Trim` / `ToUpper` | `" x ".Trim()` → `"x"` |
| `IsNullOrWhiteSpace` | `string.IsNullOrWhiteSpace(" ")` → `True` |
| So sánh không phân biệt hoa thường | `string.Equals(a, b, StringComparison.OrdinalIgnoreCase)` |

**StringBuilder** — nối chuỗi nhiều lần trong vòng lặp → sửa trên buffer, không tạo chuỗi mới mỗi lần.

```csharp
var sb = new StringBuilder();
for (int i = 0; i < 3; i++) sb.Append(i).Append(',');
Console.WriteLine(sb.ToString());   // 0,1,2,
```

**Ví dụ: equality với string**

```csharp
string a = "hello";
string b = new string("hello".ToCharArray());
Console.WriteLine(a == b);            // True  (string overload ==, so nội dung)
object oa = a, ob = b;
Console.WriteLine(oa == ob);          // False (object ==, so reference)
Console.WriteLine(oa.Equals(ob));     // True  (Equals là virtual)
```

## 11. Collections

**Chọn collection**

| Kiểu | Đặc điểm | Truy cập | Dùng khi |
|---|---|---|---|
| `T[]` | Kích thước cố định | O(1) theo index | Dữ liệu cố định, hiệu năng |
| `List<T>` | Mảng động | O(1) index, Add O(1) trung bình | Mặc định |
| `Dictionary<TKey,TValue>` | Hash table | O(1) theo key | Tra cứu theo key |
| `HashSet<T>` | Tập không trùng | O(1) `Contains` | Loại trùng, kiểm tra tồn tại |
| `Queue<T>` / `Stack<T>` | FIFO / LIFO | O(1) | Hàng đợi, undo |
| `LinkedList<T>` | Danh sách liên kết | O(n) tìm | Chèn / xóa giữa nhiều |
| `ConcurrentDictionary` | Thread-safe | O(1) | Dùng chung giữa nhiều thread |
| `IReadOnlyList<T>` / `IReadOnlyCollection<T>` | Interface chỉ đọc | — | Kiểu trả về public API |

**Cú pháp**

```csharp
var ages = new Dictionary<string, int> { ["An"] = 20 };
ages["Binh"] = 25;                               // thêm hoặc ghi đè
if (ages.TryGetValue("An", out var a)) Console.WriteLine(a);  // 20
// ages["X"] khi không có key → KeyNotFoundException
// ages.Add("An", 30) khi trùng key → ArgumentException

int[] nums = [1, 2, 3];                          // collection expression (C# 12)
List<int> more = [..nums, 4];                    // spread → 1,2,3,4
```

**Sơ đồ: hierarchy interface**

```mermaid
flowchart BT
    L["List of T"] --> IL["IList of T"]
    L --> IRL["IReadOnlyList of T"]
    IL --> IC["ICollection of T"]
    IRL --> IRC["IReadOnlyCollection of T"]
    IC --> IE["IEnumerable of T"]
    IRC --> IE
```

**Lưu ý**
- Không dùng `ArrayList`, `Hashtable` (boxing, mất type-safety) → `List<T>`, `Dictionary<TKey,TValue>`.
- Tham số method: nhận kiểu **rộng nhất** đủ dùng (`IEnumerable<T>`). Kiểu trả về: `IReadOnlyList<T>` để caller không sửa được.
- Key của `Dictionary` / `HashSet` phải có `Equals` và `GetHashCode` nhất quán (mục 17).

## 12. Exception

**Cú pháp**

```csharp
try
{
    var text = File.ReadAllText(path);
}
catch (FileNotFoundException ex)                          // cụ thể trước
{
    logger.LogWarning(ex, "Missing {Path}", path);
}
catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
{
    // exception filter: không khớp điều kiện thì không "bắt", stack giữ nguyên
}
catch (Exception)                                         // chung nhất để cuối
{
    throw;                                                // ném lại, giữ stack trace
}
finally
{
    // luôn chạy (trừ process bị kill, StackOverflow, Environment.FailFast)
}
```

**`throw;` / `throw ex;` / wrap**

| Cách | Stack trace |
|---|---|
| `throw;` | Giữ nguyên gốc → **dùng cái này** |
| `throw ex;` | Reset về dòng hiện tại → mất vị trí gốc |
| `throw new AppException("msg", ex);` | Bọc lại, gốc nằm trong `InnerException` |

**Custom exception**

```csharp
public class OrderNotFoundException(Guid id)
    : Exception($"Order {id} not found");
```

**Lưu ý**
- Đặt `catch (Exception)` **trước** `catch (IOException)` → lỗi compile CS0160.
- Chỉ bắt exception khi xử lý được; không nuốt lỗi (`catch {}` rỗng).
- Không dùng exception cho luồng logic bình thường (dùng `TryXxx`, kết quả trả về).
- Exception hay gặp: `ArgumentNullException`, `ArgumentException`, `InvalidOperationException`, `KeyNotFoundException`, `NullReferenceException`, `OperationCanceledException`.

## 13. Bộ nhớ, GC và IDisposable

**Stack và heap**

| | Stack | Managed heap |
|---|---|---|
| Chứa | Local variable, tham số, frame của method | Object của reference type, value type bị box |
| Thu hồi | Tự động khi method return | Garbage Collector |
| Tốc độ | Rất nhanh | Cấp phát nhanh, thu hồi tốn chi phí GC |

**GC và generation** — GC tìm object không còn được tham chiếu từ root (biến local, static, register) và thu hồi. Chia **generation** vì đa số object chết trẻ.

```mermaid
stateDiagram-v2
    [*] --> Gen0: new object
    Gen0 --> Gen1: sống sót qua GC Gen0
    Gen1 --> Gen2: sống sót qua GC Gen1
    Gen0 --> [*]: bị thu hồi
    Gen1 --> [*]: bị thu hồi
    Gen2 --> [*]: GC full
    LOH --> [*]: GC full
    [*] --> LOH: object từ 85000 byte
```

- **Gen0**: object mới, dọn thường xuyên, rẻ. **Gen2**: object sống lâu (cache, singleton), dọn ít, đắt.
- **LOH** (Large Object Heap): object ≥ 85.000 byte, chỉ dọn cùng Gen2, mặc định không compact → tránh cấp phát mảng lớn liên tục (dùng `ArrayPool<T>`).
- `Span<T>` / `ref struct`: nhìn vào một vùng nhớ (mảng, stack, chuỗi) không copy, không cấp phát; chỉ sống trên stack nên không làm field của class, không dùng qua `await`.

**IDisposable và using** — GC chỉ quản lý **bộ nhớ managed**. File handle, connection, socket phải giải phóng chủ động qua `Dispose()`.

```csharp
using (var conn = new SqlConnection(cs))   // dạng block
{
    conn.Open();
}                                          // Dispose() ở đây, kể cả khi có exception

using var stream = File.OpenRead(path);    // using declaration (C# 8)
// Dispose() khi ra khỏi scope bao ngoài (cuối method / block)

await using var db = new AppDbContext();   // IAsyncDisposable → DisposeAsync()
```

| | `Dispose()` | Finalizer `~MyClass()` |
|---|---|---|
| Ai gọi | Code (qua `using`) | GC, thời điểm không xác định |
| Khi nào | Ngay lập tức, deterministic | Muộn, object sống thêm 1 vòng GC |
| Dùng khi | Mọi class giữ tài nguyên `IDisposable` | Chỉ khi giữ trực tiếp unmanaged handle (hiếm, nên dùng `SafeHandle`) |

```csharp
public sealed class ReportWriter : IDisposable
{
    private readonly StreamWriter _writer = new("report.txt");
    public void Write(string line) => _writer.WriteLine(line);
    public void Dispose() => _writer.Dispose();
}
```

**Lưu ý** — Không gọi `GC.Collect()` trong code ứng dụng. Quên `using` với connection → rò rỉ handle, cạn connection pool.

## 14. Delegate, lambda, event

**Là gì** — Delegate = kiểu "con trỏ hàm" type-safe. Dùng sẵn `Func` / `Action` thay vì tự khai báo.

| Kiểu | Chữ ký | Ví dụ |
|---|---|---|
| `Action<T1,…>` | Nhận tham số, trả `void` | `Action<string> log = Console.WriteLine;` |
| `Func<T1,…,TResult>` | Tham số cuối là **kiểu trả về** | `Func<int, string> f = n => n.ToString();` |
| `Predicate<T>` | Nhận T, trả `bool` | `list.Find(x => x > 3)` |

```csharp
Func<int, int, int> add = (a, b) => a + b;
Console.WriteLine(add(2, 3));                  // 5

public delegate decimal DiscountRule(decimal price);   // delegate tự khai báo
DiscountRule half = p => p / 2;
DiscountRule rules = half;
rules += p => p - 1;                           // multicast: gọi lần lượt, trả kết quả cuối
```

**Lambda và closure** — lambda capture **biến** (không phải giá trị tại thời điểm tạo).

```csharp
var actions = new List<Action>();
for (int i = 0; i < 3; i++) actions.Add(() => Console.Write(i));
actions.ForEach(a => a());        // 333 (cùng một biến i)

for (int i = 0; i < 3; i++) { int copy = i; actions.Add(() => Console.Write(copy)); }
foreach (var x in new[] { 0, 1, 2 }) { /* foreach: mỗi vòng biến mới (C# 5+) → OK */ }
```

- `static` lambda (`static x => x * 2`) cấm capture, tránh cấp phát ngầm.

**Event** — delegate được bảo vệ: bên ngoài chỉ `+=` / `-=`, chỉ class sở hữu được **raise** hoặc gán đè.

```csharp
public class OrderService
{
    public event EventHandler<Guid>? OrderPlaced;
    public void Place(Guid id) => OrderPlaced?.Invoke(this, id);
}

var svc = new OrderService();
svc.OrderPlaced += (sender, id) => Console.WriteLine($"Placed {id}");
svc.Place(Guid.NewGuid());
```

```mermaid
sequenceDiagram
    participant Sub as Subscriber
    participant Svc as OrderService
    Sub->>Svc: OrderPlaced += handler
    Note over Svc: Place được gọi
    Svc->>Sub: OrderPlaced?.Invoke với sender, id
```

| | Field delegate `public` | `event` |
|---|---|---|
| Bên ngoài gán `=` | Được (xóa hết handler khác) | Không |
| Bên ngoài gọi | Được | Không |
| Bên ngoài `+=` / `-=` | Được | Được |

**Lưu ý** — Quên `-=` khi publisher sống lâu hơn subscriber → **memory leak** (publisher giữ reference tới subscriber).

## 15. Tính năng ngôn ngữ hiện đại

**Pattern matching và switch expression**

```csharp
string Classify(object o) => o switch
{
    null => "null",
    int n when n < 0 => "số âm",
    int n => $"int {n}",
    string { Length: 0 } => "chuỗi rỗng",
    string s => $"chuỗi {s}",
    Order { Customer: "VIP" } => "đơn VIP",            // property pattern
    _ => "khác"
};

decimal Fee(int weight) => weight switch
{
    <= 0 => throw new ArgumentOutOfRangeException(nameof(weight)),
    < 5 => 10m,                                         // relational pattern
    >= 5 and < 20 => 25m,                               // and / or / not
    _ => 50m
};

if (input is not null and not "") { }
if (arr is [1, _, .. var rest]) { }                     // list pattern (C# 11)
```

**Tuple và deconstruction**

```csharp
(int Min, int Max) Range(int[] xs) => (xs.Min(), xs.Max());
var (min, max) = Range([3, 1, 9]);       // min = 1, max = 9
var t = (Name: "An", Age: 20);
Console.WriteLine(t.Name);
(a, b) = (b, a);                          // swap
```

**Cú pháp gọn khác**

| Tính năng | Ví dụ |
|---|---|
| File-scoped namespace (C# 10) | `namespace Shop.Core;` |
| Global using (C# 10) | `global using System.Text;` |
| Top-level statements (C# 9) | `Program.cs` không cần `class Program` / `Main` |
| Target-typed `new` (C# 9) | `List<int> xs = new();` |
| Expression-bodied member | `public int Double(int x) => x * 2;` |
| Index / Range (C# 8) | `arr[^1]`, `arr[1..3]` |
| Collection expression (C# 12) | `int[] a = [1, 2, 3];` |
| `required` member (C# 11) | `public required string Name { get; init; }` |
| Raw string literal (C# 11) | `"""..."""` |
| `nameof` | `nameof(order.Id)` → `"Id"` |
| `field` keyword (C# 14) | `public string Name { get; set => field = value.Trim(); }` |

**Attribute và reflection** (mức đọc hiểu) — attribute gắn metadata lên code; framework đọc lại bằng reflection (ASP.NET Core routing, validation, xUnit…).

```csharp
public class CreateUserDto
{
    [Required, MaxLength(100)] public string Name { get; set; } = "";
}
var props = typeof(CreateUserDto).GetProperties();   // reflection: chậm, tránh trong hot path
```

---

## 16. Chạy 5 demo của mục

```powershell
dotnet run --project src/01_CSharp_Basics
```

| File | Minh họa | Kết quả in ra (theo code) | Xem |
|---|---|---|---|
| `01_ValueVsReference.cs` | Gán struct và class | `v1.X: 10`, `r1.X: 999` | [2](#2-value-type-và-reference-type) |
| `02_BoxingUnboxing.cs` | Box `int`, unbox sai sang `short` | `InvalidCastException` | [3](#3-boxing-và-unboxing) |
| `03_ClassVsStruct.cs` | `readonly struct` + `in` | Khoảng cách `5.00` | [6](#6-class-struct-record) |
| `04_GenericsConstraints.cs` | `class, IEntity<TId>, new()` + `struct` | `Id = 101`, tổng 1 | [8](#8-generics-và-constraint) |
| `05_NullableSafety.cs` | `int?`, box null, `?.` + `??` | `HasValue: False`, fallback `-1`, box null `True`, bio length `0` | [9](#9-nullable) |

- `Program.cs` đặt `Console.OutputEncoding = Encoding.UTF8` để in tiếng Việt.

---

## 17. So sánh nhanh: chọn cái nào

| Cặp | Khác biệt cốt lõi |
|---|---|
| `==` vs `Equals()` | `==` là operator (static, theo kiểu khai báo, mặc định so reference với class); `Equals` virtual (theo kiểu runtime). `string`, `record` override cả hai để so giá trị |
| `Equals` vs `GetHashCode` | Override `Equals` thì **phải** override `GetHashCode`: hai object bằng nhau phải cùng hash, không thì `Dictionary` / `HashSet` tìm không ra. Implement `IEquatable<T>` để tránh boxing với struct |
| `class` vs `struct` | Reference vs value; struct cho giá trị nhỏ (< 16 byte) bất biến |
| `record` vs `class` | Record có equality theo giá trị, `with`, `ToString` sẵn |
| `abstract class` vs `interface` | State + 1 base vs hợp đồng + đa implement |
| `override` vs `new` | Đa hình theo runtime vs che giấu theo kiểu khai báo |
| `const` vs `readonly` | Compile-time, nhúng vào caller vs runtime, gán ở constructor |
| `var` vs `dynamic` | Static typing suy luận vs kiểm tra lúc runtime |
| `ref` vs `out` vs `in` | Đọc + ghi / bắt buộc gán / chỉ đọc |
| `is` vs `as` vs cast | Kiểm tra (+ gán) / trả null nếu sai / ném exception nếu sai |
| `throw` vs `throw ex` | Giữ vs mất stack trace gốc |
| `Dispose` vs Finalizer | Chủ động, ngay lập tức vs GC gọi, không xác định |
| `int?` vs `string?` | Kiểu thật `Nullable<int>` vs chỉ là annotation compile-time |
| `Func` vs `Action` | Có kiểu trả về (tham số cuối) vs trả `void` |
| delegate field vs `event` | Ai cũng gọi / gán đè vs chỉ owner raise |
| `IEnumerable<T>` vs `IReadOnlyList<T>` (kiểu trả về) | Chỉ duyệt, có thể lazy vs đã materialize, có `Count` và index |
| `double` vs `decimal` | Nhị phân, nhanh, có sai số (khoa học) vs thập phân chính xác, chậm hơn (tiền) |

## 18. Bẫy hay gặp

| Triệu chứng | Nguyên nhân | Cách sửa | README |
|---|---|---|---|
| Sửa struct qua property / collection mà bản gốc không đổi | Mutable struct, đang sửa bản copy | Struct bất biến (`readonly struct`) | [4](README.md#4-bẫy-thường-gặp--best-practices-gotchas) |
| Chậm, GC chạy dày, mất type-safety | `ArrayList`, `Hashtable` gây boxing | `List<T>`, `Dictionary<TKey,TValue>` | [4](README.md#4-bẫy-thường-gặp--best-practices-gotchas) |
| Vẫn `NullReferenceException` dù không có cảnh báo | Lạm dụng `!` để tắt cảnh báo | Kiểm tra null hoặc sửa thiết kế | [4](README.md#4-bẫy-thường-gặp--best-practices-gotchas) |
| `InvalidCastException` khi unbox | Unbox khác kiểu gốc (`(long)boxedInt`) | `(long)(int)boxed` | [2.B](README.md#b-boxing--unboxing) |
| Nghĩ value type luôn trên stack | Field của class, phần tử array, value bị box nằm trên heap | Nhớ "nằm nơi khai báo" | [2.A](README.md#a-value-types-vs-reference-types) |
| Hai `object` cùng chứa "hello" mà `==` ra False | `object ==` so reference | `Equals` hoặc ép về `string` | — |
| Stack trace chỉ tới dòng catch | `throw ex;` | `throw;` | — |
| Lỗi biến mất không dấu vết | `catch { }` rỗng nuốt lỗi | Log và ném lại, chỉ bắt lỗi xử lý được | — |
| Lỗi compile CS0160 | `catch (Exception)` đặt trước catch cụ thể | Cụ thể trước, chung sau | — |
| Rò rỉ handle, cạn connection pool | Quên `Dispose` | `using` / `await using` | — |
| Closure in `333` thay vì `012` | Lambda capture biến vòng `for` | Copy ra biến local trong vòng | — |
| Subscriber không được GC | Quên `-=` event | Hủy đăng ký khi không dùng | — |
| Nối chuỗi trong vòng lặp chậm | Mỗi lần nối tạo chuỗi mới | `StringBuilder` / `string.Join` | — |
| Tiền lệch vài xu | `double` có sai số | `decimal` | — |
| App vẫn dùng hằng cũ sau khi đổi library | `public const` được chép vào caller | `static readonly` | — |
| `int.MaxValue + 1` ra số âm | Tràn số im lặng | `checked` hoặc `long` | — |
| `KeyNotFoundException` | `dict[key]` khi chưa chắc có key | `TryGetValue` | — |
| Key đã thêm mà `Dictionary` tìm không ra | Override `Equals` nhưng quên `GetHashCode` | Override cả hai / dùng `record` | — |
| Lỗi style / null lọt vào code | Không bật analyzer | `<Nullable>enable</Nullable>`, analyzer, `TreatWarningsAsErrors` trong CI; chỉnh severity trong `.editorconfig` | — |

## 19. Câu hỏi phỏng vấn

1. **Value type và reference type khác nhau thế nào? Value type có luôn nằm trên stack không?** Value type chứa dữ liệu, gán là copy giá trị; reference type chứa reference tới object trên heap, gán là copy reference. Không: value type nằm "nơi khai báo" — local → stack; field của class, phần tử array, giá trị bị box → heap. → [2](#2-value-type-và-reference-type)
2. **Boxing và unboxing là gì? Vì sao nên tránh?** Boxing: value type → `object` / interface, cấp phát object mới trên heap và copy giá trị. Unboxing phải cast đúng kiểu gốc, sai → `InvalidCastException`. Tốn cấp phát, tạo rác cho GC; tránh bằng generic. → [3](#3-boxing-và-unboxing)
3. **Class, struct, record khác nhau thế nào? Khi nào dùng struct?** `class`: reference, so reference, có kế thừa — mặc định. `struct`: value, không kế thừa — giá trị logic đơn lẻ, < 16 byte, bất biến, ít bị box. `record`: so theo giá trị, có `with` — DTO, value object. → [6](#6-class-struct-record)
4. **`readonly struct` giải quyết gì?** Truyền struct qua `in` hoặc đọc từ `readonly` field, compiler phải tạo defensive copy trước mỗi lời gọi method nếu struct không `readonly`; `readonly struct` bỏ chi phí đó. → [6](#6-class-struct-record)
5. **Interface và abstract class khác nhau thế nào?** Interface: hợp đồng "can-do", implement nhiều, không có instance field (C# 8+ có default implementation). Abstract class: "is-a", có field / constructor, chỉ kế thừa 1. → [7](#7-oop-kế-thừa-đa-hình-interface)
6. **`override` và `new` khác nhau thế nào?** `override` đa hình theo kiểu runtime; `new` che giấu, gọi theo kiểu khai báo. `Base b = new Derived();` → `b.Hi()` ra "Derived", `b.Name()` ra "Base". → [7](#7-oop-kế-thừa-đa-hình-interface)
7. **`==` và `Equals()` khác nhau thế nào?** `==` static theo kiểu khai báo (class: so reference); `Equals` virtual theo kiểu runtime. Hai `object` chứa "hello" tạo khác nhau: `==` False, `Equals` True. → [17](#17-so-sánh-nhanh-chọn-cái-nào)
8. **Override `Equals` thì cần làm gì nữa?** Override `GetHashCode` cho nhất quán (bằng nhau → cùng hash), nên implement `IEquatable<T>`; hoặc dùng `record`. → [17](#17-so-sánh-nhanh-chọn-cái-nào)
9. **`const` và `readonly` khác nhau thế nào?** `const` compile-time, chép thẳng vào assembly gọi tới; `readonly` gán ở khai báo / constructor, đọc lúc runtime. Đổi `public const` mà không build lại caller → caller giữ giá trị cũ. → [5](#5-kiểu-dựng-sẵn-var-const-ép-kiểu-enum)
10. **`ref`, `out`, `in`? Gán `p = new ...` trong method thì caller có thấy không?** `ref` đọc / ghi, phải gán trước; `out` method bắt buộc gán; `in` chỉ đọc. Mặc định by value: sửa `p.X` caller thấy, gán `p = new ...` caller không thấy (trừ `ref`). → [4](#4-truyền-tham-số-by-value-ref-out-in)
11. **Generic constraint nào hay dùng? Vì sao `where T : struct, new()` lỗi?** `class`, `struct`, `notnull`, `new()`, base class / interface. `new()` không dùng chung với `struct` vì struct đã ngầm có constructor không tham số. → [8](#8-generics-và-constraint)
12. **`int?` và `string?` khác nhau thế nào? NRT có chặn được NRE không?** `int?` là kiểu thật `Nullable<int>`; `string?` chỉ là annotation compile-time. Không chặn tuyệt đối: `!` chỉ tắt cảnh báo, vẫn cần guard. → [9](#9-nullable)
13. **Vì sao string immutable? Khi nào dùng `StringBuilder`?** An toàn khi dùng chung, thread-safe, làm key được, có interning. Nối nhiều lần trong vòng lặp → `StringBuilder`. → [10](#10-string)
14. **`throw;` và `throw ex;` khác nhau thế nào?** `throw;` giữ stack trace gốc; `throw ex;` reset về dòng hiện tại. Muốn thêm ngữ cảnh: bọc, gốc trong `InnerException`. → [12](#12-exception)
15. **GC hoạt động thế nào? Generation và LOH?** Tìm object không còn tham chiếu từ root; Gen0 dọn thường xuyên, Gen2 ít; LOH cho object ≥ 85.000 byte, dọn cùng Gen2. → [13](#13-bộ-nhớ-gc-và-idisposable)
16. **Có GC rồi sao còn cần `IDisposable`? Dispose khác finalizer?** GC chỉ lo bộ nhớ managed; handle, connection phải `Dispose()` ngay (`using`). Finalizer do GC gọi lúc không xác định, chỉ khi giữ unmanaged handle trực tiếp. → [13](#13-bộ-nhớ-gc-và-idisposable)
17. **Delegate và event khác nhau? Event gây leak ra sao?** Event chỉ cho bên ngoài `+=` / `-=`, chỉ owner raise. Publisher sống lâu mà subscriber quên `-=` → publisher giữ subscriber, GC không thu được. → [14](#14-delegate-lambda-event)
18. **`for (int i...) actions.Add(() => Console.Write(i))` in gì?** `333`: lambda capture biến `i`, không phải giá trị. Sửa: copy ra biến local; `foreach` từ C# 5 mỗi vòng biến mới. → [14](#14-delegate-lambda-event)
19. **IL, JIT, CLR là gì? Native AOT khác gì?** Compile ra IL, CLR nạp, JIT dịch sang mã máy lúc method gọi lần đầu. Native AOT dịch sẵn lúc publish: khởi động nhanh, đổi lại hạn chế reflection. → [1](#1-nền-tảng-net-clr-il-jit)

## 20. Nguồn

- C# language reference — value types: https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/builtin-types/value-types · reference types: https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/keywords/reference-types
- Boxing và unboxing: https://learn.microsoft.com/en-us/dotnet/csharp/programming-guide/types/boxing-and-unboxing
- Chọn class hay struct (design guidelines): https://learn.microsoft.com/en-us/dotnet/standard/design-guidelines/choosing-between-class-and-struct
- `readonly struct`, `in` và defensive copy: https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/builtin-types/struct · https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/keywords/method-parameters
- Record: https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/builtin-types/record
- Generic constraints: https://learn.microsoft.com/en-us/dotnet/csharp/programming-guide/generics/constraints-on-type-parameters
- Nullable reference types: https://learn.microsoft.com/en-us/dotnet/csharp/nullable-references · nullable value types: https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/builtin-types/nullable-value-types
- GC fundamentals và LOH: https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/fundamentals · https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/large-object-heap
- Implement Dispose: https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/implementing-dispose
- Pattern matching: https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/functional/pattern-matching
- What's new in C# 14: https://learn.microsoft.com/en-us/dotnet/csharp/whats-new/csharp-14
- Chính sách hỗ trợ .NET (LTS / STS): https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core
