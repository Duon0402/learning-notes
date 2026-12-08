# C# nền tảng — Sổ tay tra cứu (Mục 01)

> Ôn nhanh: lý thuyết ngắn, cú pháp, ví dụ, sơ đồ. Bài học chi tiết và thực hành: [README.md](README.md).
>
> Phiên bản tham chiếu: .NET 10 / C# 14.

## Mục lục
- [1. Nền tảng .NET](#1-nền-tảng-net)
- [2. Hệ thống kiểu](#2-hệ-thống-kiểu)
- [3. Class, struct, record](#3-class-struct-record)
- [4. OOP](#4-oop)
- [5. Generics](#5-generics)
- [6. Nullable](#6-nullable)
- [7. String](#7-string)
- [8. Collections](#8-collections)
- [9. Exception](#9-exception)
- [10. Bộ nhớ, GC và IDisposable](#10-bộ-nhớ-gc-và-idisposable)
- [11. Delegate, lambda, event](#11-delegate-lambda-event)
- [12. Tính năng ngôn ngữ hiện đại](#12-tính-năng-ngôn-ngữ-hiện-đại)
- [13. So sánh nhanh](#13-so-sánh-nhanh)
- [14. Bẫy hay gặp](#14-bẫy-hay-gặp)
- [15. Câu hỏi phỏng vấn hay gặp](#15-câu-hỏi-phỏng-vấn-hay-gặp)

---

## 1. Nền tảng .NET

### 1.1 .NET hiện đại vs .NET Framework
| | .NET Framework | .NET (5+, trước là .NET Core) |
| :--- | :--- | :--- |
| Nền tảng | Chỉ Windows | Windows, Linux, macOS |
| Phiên bản | Dừng ở 4.8.x, chỉ bảo trì | Mỗi năm 1 bản (tháng 11) |
| Mã nguồn | Đóng (phần lớn) | Open source |
| Dùng khi | Bảo trì hệ thống cũ | Mọi project mới |

- **LTS** (bản chẵn: 8, 10): hỗ trợ 3 năm. **STS** (bản lẻ: 9, 11): hỗ trợ 2 năm (từ .NET 9).
- Library cần chạy cả .NET Framework 4.8 lẫn .NET hiện đại → target `netstandard2.0`.

### 1.2 Từ code đến mã máy: IL, JIT, CLR
C# được Roslyn compile thành **IL** (Intermediate Language) trong file `.dll`. Lúc chạy, **CLR** nạp assembly, **JIT** biên dịch từng method sang mã máy ở **lần gọi đầu tiên**, rồi cache lại. CLR còn lo GC, type safety, exception, thread.

```mermaid
flowchart LR
    A["Code C# .cs"] --> B["Roslyn compiler"]
    B --> C["Assembly .dll chứa IL + metadata"]
    C --> D["CLR nạp assembly"]
    D --> E["JIT: IL sang mã máy khi method được gọi lần đầu"]
    E --> F["CPU thực thi"]
```

- **Tiered compilation**: JIT nhanh trước (tier 0), method gọi nhiều được JIT lại tối ưu hơn (tier 1).
- **Native AOT**: biên dịch sẵn sang mã máy lúc publish → khởi động nhanh, ít RAM; đổi lại hạn chế reflection động, không nạp assembly lúc runtime, phải trim-safe.

### 1.3 CTS, BCL, assembly, namespace
| Khái niệm | Ý nghĩa |
| :--- | :--- |
| CTS | Common Type System: quy tắc kiểu chung, `int` trong C# = `System.Int32` |
| BCL | Base Class Library: `System.*` (collection, IO, LINQ, HTTP…) |
| Assembly | Đơn vị deploy (`.dll`/`.exe`), chứa IL + metadata + manifest |
| Namespace | Nhóm logic tên kiểu, không liên quan tới file vật lý |

---

## 2. Hệ thống kiểu

### 2.1 Kiểu dựng sẵn hay dùng
| C# | .NET | Kích thước | Ghi chú |
| :--- | :--- | :--- | :--- |
| `bool` | `Boolean` | 1 byte | `true`/`false` |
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

### 2.2 Value type vs Reference type
Value type chứa dữ liệu trực tiếp, gán = copy toàn bộ. Reference type chứa reference tới object trên heap, gán = copy reference (hai biến cùng trỏ 1 object).

| | Value type | Reference type |
| :--- | :--- | :--- |
| Ví dụ | `int`, `bool`, `decimal`, `struct`, `enum`, `int?`, `record struct` | `class`, `string`, array, `delegate`, `record` |
| Biến chứa | Dữ liệu | Reference |
| Gán / truyền tham số | Copy giá trị | Copy reference |
| Nằm ở đâu | Nơi khai báo: local → stack; field của class / phần tử array / bị box → heap | Luôn trên managed heap |
| Giá trị mặc định | `0`, `false`… | `null` |

```csharp
struct PointVal { public int X; }
class PointRef { public int X; }

var v1 = new PointVal { X = 10 };
var v2 = v1;  v2.X = 999;   // v1.X == 10  (copy)
var r1 = new PointRef { X = 10 };
var r2 = r1;  r2.X = 999;   // r1.X == 999 (cùng object)
```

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

### 2.3 Boxing / Unboxing
**Boxing**: value type → `object`/interface, cấp phát object mới trên heap và copy giá trị vào. **Unboxing**: lấy giá trị ra, phải cast **đúng kiểu gốc**, sai → `InvalidCastException`.

```csharp
int original = 23;
object boxed = original;         // boxing: cấp phát trên heap
int unboxed = (int)boxed;        // OK
long wrong = (long)boxed;        // InvalidCastException
long ok = (long)(int)boxed;      // unbox về int rồi mới convert
```
- Tránh boxing: dùng generic (`List<int>`) thay vì `ArrayList`/`object`; tránh gọi interface trên struct trong vòng lặp nóng.

### 2.4 Truyền tham số: by value, `ref`, `out`, `in`
Mặc định C# truyền **by value** (với reference type là copy reference). `ref`/`out`/`in` truyền chính biến.

| Từ khóa | Phải gán trước khi truyền | Method phải gán | Method được sửa | Dùng khi |
| :--- | :--- | :--- | :--- | :--- |
| (không) | Có | — | Sửa bản copy | Mặc định |
| `ref` | Có | Không | Có | Cần sửa biến của caller |
| `out` | Không | **Bắt buộc** | Có | Trả thêm giá trị (`TryParse`) |
| `in` | Có | Không | Không (read-only) | Truyền struct lớn không copy |

```csharp
void Reset(PointRef p) { p = new PointRef(); }  // không ảnh hưởng caller
void Change(PointRef p) { p.X = 1; }            // caller thấy X = 1
void Swap(ref int a, ref int b) => (a, b) = (b, a);

if (int.TryParse("42", out var n)) Console.WriteLine(n); // 42
```

### 2.5 `var`, `dynamic`, `const`, `readonly`
| | Kiểm tra kiểu | Ghi chú |
| :--- | :--- | :--- |
| `var` | Compile-time | Compiler suy ra kiểu, vẫn static typing |
| `dynamic` | Runtime | Bỏ kiểm tra compile, lỗi mới lộ khi chạy |
| `const` | Compile-time | Giá trị được **chép vào** assembly gọi tới; chỉ kiểu nguyên thủy/string |
| `readonly` | Runtime | Gán trong khai báo hoặc constructor; mọi kiểu |
| `static readonly` | Runtime | Hằng "mềm" dùng chung, đổi giá trị không cần build lại caller |

- Bẫy: đổi `public const` trong library mà không build lại app gọi → app vẫn dùng giá trị cũ.

### 2.6 Ép kiểu và kiểm tra kiểu
```csharp
object o = "hello";
string s1 = (string)o;          // cast: sai kiểu → InvalidCastException
string? s2 = o as string;       // sai kiểu → null (chỉ dùng cho reference/nullable)
if (o is string s3) Console.WriteLine(s3.Length);   // pattern: kiểm tra + gán
int n = Convert.ToInt32("12");  // convert giữa kiểu
int p = int.Parse("12");        // sai định dạng → FormatException
bool okParse = int.TryParse("x", out int r); // false, r = 0
```

### 2.7 Enum
```csharp
enum OrderStatus { Pending = 0, Paid = 1, Shipped = 2 }

[Flags]
enum Permission { None = 0, Read = 1, Write = 2, Delete = 4 }

var p = Permission.Read | Permission.Write;
Console.WriteLine(p.HasFlag(Permission.Write)); // True
Console.WriteLine(p);                           // Read, Write
var st = Enum.Parse<OrderStatus>("Paid");       // OrderStatus.Paid
```
- Enum là value type, kiểu nền mặc định `int`. Cast số bất kỳ vào enum vẫn hợp lệ → validate bằng `Enum.IsDefined`.

---

## 3. Class, struct, record

### 3.1 Class
Reference type, hỗ trợ kế thừa, là lựa chọn **mặc định**.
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

### 3.2 Struct và `readonly struct`
Value type, không kế thừa (chỉ implement interface). Chọn `struct` khi: một giá trị logic, nhỏ (≤ ~16 byte), **bất biến**, ít bị box.
```csharp
public readonly struct Vector2D
{
    public double X { get; }
    public double Y { get; }
    public Vector2D(double x, double y) { X = x; Y = y; }

    // in: truyền reference chỉ đọc; readonly struct → không có defensive copy
    public double DistanceTo(in Vector2D other)
        => Math.Sqrt(Math.Pow(X - other.X, 2) + Math.Pow(Y - other.Y, 2));
}
```
- **Defensive copy**: gọi method trên struct thường qua `in`/`readonly` field → compiler tạo bản copy để bảo vệ. `readonly struct` bỏ được chi phí này.

### 3.3 Record
Kiểu dữ liệu so sánh **theo giá trị**, có sẵn `Equals`/`GetHashCode`/`ToString`, hỗ trợ `with` (copy và sửa). Hợp cho DTO, value object, message.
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

### 3.4 So sánh class / struct / record
| | `class` | `struct` | `record` (class) | `record struct` |
| :--- | :--- | :--- | :--- | :--- |
| Loại | Reference | Value | Reference | Value |
| `==` mặc định | So reference | Không có (phải tự định nghĩa) | So giá trị | So giá trị |
| Kế thừa | Có | Không | Có (giữa record) | Không |
| `with` | Không | Có (C# 10+) | Có | Có |
| Dùng khi | Entity, service, có hành vi | Giá trị nhỏ bất biến | DTO, value object | Value object nhỏ |

### 3.5 Constructor, object initializer, primary constructor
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
- Tham số primary constructor của `class` **không** tự thành property (khác `record`); nó là biến captured, có thể bị gán lại.

### 3.6 `static`, `partial`, `sealed`, `abstract`
| Từ khóa | Trên class | Trên member |
| :--- | :--- | :--- |
| `static` | Không tạo instance, chỉ chứa member static (utility, extension) | Thuộc về kiểu, dùng chung |
| `abstract` | Không `new` được, làm base | Không có thân, lớp con bắt buộc `override` |
| `sealed` | Không cho kế thừa (JIT tối ưu gọi hàm tốt hơn) | Chặn override tiếp ở lớp con |
| `partial` | Chia class ra nhiều file (code generator) | `partial` method |

---

## 4. OOP

### 4.1 Bốn tính chất
| Tính chất | Ý nghĩa ngắn | Trong C# |
| :--- | :--- | :--- |
| Encapsulation | Ẩn dữ liệu, chỉ lộ thao tác hợp lệ | `private` field + property/method |
| Inheritance | Tái sử dụng, quan hệ "is-a" | `class Dog : Animal` |
| Polymorphism | Cùng lời gọi, hành vi theo kiểu thực | `virtual`/`override`, interface |
| Abstraction | Chỉ lộ cái cần, giấu chi tiết | `abstract class`, `interface` |

### 4.2 Kế thừa và đa hình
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

### 4.3 `override` vs `new` (method hiding)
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

### 4.4 Interface vs abstract class
| | Interface | Abstract class |
| :--- | :--- | :--- |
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

### 4.5 Access modifiers
| Modifier | Truy cập từ |
| :--- | :--- |
| `public` | Mọi nơi |
| `private` | Chỉ trong kiểu đó (**mặc định cho member**) |
| `protected` | Kiểu đó + lớp con |
| `internal` | Cùng assembly (**mặc định cho class top-level**) |
| `protected internal` | Cùng assembly **hoặc** lớp con |
| `private protected` | Lớp con **và** cùng assembly |
| `file` (C# 11) | Chỉ trong file đó (kiểu top-level) |

### 4.6 Extension method
Thêm method "giả" vào kiểu có sẵn mà không sửa/kế thừa. Là method `static` → chỉ thấy member `public`/`internal`, không thấy `private`. Nếu kiểu đã có instance method cùng chữ ký → instance method được ưu tiên.
```csharp
public static class StringExtensions
{
    public static bool IsBlank(this string? s) => string.IsNullOrWhiteSpace(s);
}
Console.WriteLine("  ".IsBlank()); // True
```

---

## 5. Generics

### 5.1 Generic type và method
Viết code một lần cho nhiều kiểu, **type-safe ở compile-time** và không boxing với value type.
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

### 5.2 Constraints
| Constraint | Nghĩa |
| :--- | :--- |
| `where T : struct` | Value type không nullable |
| `where T : class` | Reference type (`class?` cho phép nullable) |
| `where T : notnull` | Không nullable (value hoặc reference) |
| `where T : new()` | Có constructor public không tham số → viết được `new T()`; luôn đứng **cuối** |
| `where T : BaseClass` | Là / kế thừa `BaseClass` |
| `where T : IInterface` | Implement interface |
| `where T : U` | T là / kế thừa tham số kiểu U |

```csharp
public static T Create<T>() where T : class, new() => new T();
// where T : struct, new()  → lỗi: struct đã ngầm có new()
```

### 5.3 Covariance / contravariance
| | Từ khóa | Hướng | Ví dụ |
| :--- | :--- | :--- | :--- |
| Covariance | `out T` | T chỉ là **đầu ra** → kiểu con gán sang kiểu cha | `IEnumerable<string>` → `IEnumerable<object>` |
| Contravariance | `in T` | T chỉ là **đầu vào** → kiểu cha gán sang kiểu con | `Action<object>` → `Action<string>` |

```csharp
IEnumerable<object> objs = new List<string> { "a" };   // OK (out T)
Action<object> printAny = o => Console.WriteLine(o);
Action<string> printStr = printAny;                     // OK (in T)
// List<object> l = new List<string>();  → lỗi: List<T> không variant
```

---

## 6. Nullable

### 6.1 Nullable value type (`int?`)
`int?` là `Nullable<int>`: một struct gồm `HasValue` + `Value`. Box một `int?` không có giá trị → ra `null`, không cấp phát.
```csharp
int? age = null;
Console.WriteLine(age.HasValue);           // False
Console.WriteLine(age.GetValueOrDefault()); // 0
int real = age ?? 18;                      // 18
// age.Value khi null → InvalidOperationException
```

### 6.2 Nullable reference type (NRT)
Bật `<Nullable>enable</Nullable>` → compiler phân tích luồng và **cảnh báo** khả năng null. Chỉ là metadata compile-time, **runtime không đổi gì**.
```csharp
string name = "An";      // không được null
string? nick = null;     // có thể null
Console.WriteLine(nick.Length);    // cảnh báo CS8602
if (nick is not null) Console.WriteLine(nick.Length);  // OK sau khi kiểm tra
Console.WriteLine(nick!.Length);   // '!' tắt cảnh báo, null thật vẫn ném NRE
```

### 6.3 Toán tử null
| Toán tử | Ví dụ | Ý nghĩa |
| :--- | :--- | :--- |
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

---

## 7. String

### 7.1 Immutable và các cách tạo chuỗi
`string` là reference type **immutable**: mọi thao tác "sửa" tạo chuỗi mới. Có **string interning** cho literal.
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

### 7.2 Method hay dùng
| Method | Ví dụ → kết quả |
| :--- | :--- |
| `Split` | `"a,b,c".Split(',')` → `["a","b","c"]` |
| `string.Join` | `string.Join("-", ["a","b"])` → `"a-b"` |
| `Substring` | `"Hello".Substring(1, 3)` → `"ell"` |
| Range | `"Hello"[1..4]` → `"ell"`, `"Hello"[^1]` → `'o'` |
| `Contains` / `StartsWith` | `"Hello".StartsWith("He")` → `True` |
| `Replace` | `"a-b".Replace("-", "+")` → `"a+b"` |
| `Trim` / `ToUpper` | `" x ".Trim()` → `"x"` |
| `IsNullOrWhiteSpace` | `string.IsNullOrWhiteSpace(" ")` → `True` |
| So sánh không phân biệt hoa thường | `string.Equals(a, b, StringComparison.OrdinalIgnoreCase)` |

### 7.3 StringBuilder
Nối chuỗi nhiều lần trong vòng lặp → dùng `StringBuilder` (sửa trên buffer, không tạo chuỗi mới mỗi lần).
```csharp
var sb = new StringBuilder();
for (int i = 0; i < 3; i++) sb.Append(i).Append(',');
Console.WriteLine(sb.ToString());   // 0,1,2,
```

### 7.4 Equality với string
```csharp
string a = "hello";
string b = new string("hello".ToCharArray());
Console.WriteLine(a == b);            // True  (string overload ==, so nội dung)
object oa = a, ob = b;
Console.WriteLine(oa == ob);          // False (object ==, so reference)
Console.WriteLine(oa.Equals(ob));     // True  (Equals là virtual)
```

---

## 8. Collections

### 8.1 Chọn collection
| Kiểu | Đặc điểm | Truy cập | Dùng khi |
| :--- | :--- | :--- | :--- |
| `T[]` | Kích thước cố định | O(1) theo index | Dữ liệu cố định, hiệu năng |
| `List<T>` | Mảng động | O(1) index, Add O(1) trung bình | Mặc định |
| `Dictionary<TKey,TValue>` | Hash table | O(1) theo key | Tra cứu theo key |
| `HashSet<T>` | Tập không trùng | O(1) `Contains` | Loại trùng, kiểm tra tồn tại |
| `Queue<T>` / `Stack<T>` | FIFO / LIFO | O(1) | Hàng đợi, undo |
| `LinkedList<T>` | Danh sách liên kết | O(n) tìm | Chèn/xóa giữa nhiều |
| `ConcurrentDictionary` | Thread-safe | O(1) | Dùng chung giữa nhiều thread |
| `IReadOnlyList<T>` / `IReadOnlyCollection<T>` | Interface chỉ đọc | — | Kiểu trả về public API |

```csharp
var ages = new Dictionary<string, int> { ["An"] = 20 };
ages["Binh"] = 25;                               // thêm hoặc ghi đè
if (ages.TryGetValue("An", out var a)) Console.WriteLine(a);  // 20
// ages["X"] khi không có key → KeyNotFoundException
// ages.Add("An", 30) khi trùng key → ArgumentException

int[] nums = [1, 2, 3];                          // collection expression (C# 12)
List<int> more = [..nums, 4];                    // spread → 1,2,3,4
```

### 8.2 Hierarchy interface
```mermaid
flowchart BT
    L["List of T"] --> IL["IList of T"]
    L --> IRL["IReadOnlyList of T"]
    IL --> IC["ICollection of T"]
    IRL --> IRC["IReadOnlyCollection of T"]
    IC --> IE["IEnumerable of T"]
    IRC --> IE
```
- Tham số method: nhận kiểu **rộng nhất** đủ dùng (`IEnumerable<T>`). Kiểu trả về: `IReadOnlyList<T>` để caller không sửa được.

---

## 9. Exception

### 9.1 try / catch / finally / when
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
- Đặt `catch (Exception)` **trước** `catch (IOException)` → lỗi compile CS0160.

### 9.2 `throw;` vs `throw ex;` vs wrap
| Cách | Stack trace |
| :--- | :--- |
| `throw;` | Giữ nguyên gốc → **dùng cái này** |
| `throw ex;` | Reset về dòng hiện tại → mất vị trí gốc |
| `throw new AppException("msg", ex);` | Bọc lại, gốc nằm trong `InnerException` |

### 9.3 Custom exception và nguyên tắc
```csharp
public class OrderNotFoundException(Guid id)
    : Exception($"Order {id} not found");
```
- Chỉ bắt exception khi xử lý được; không nuốt lỗi (`catch {}` rỗng).
- Không dùng exception cho luồng logic bình thường (dùng `TryXxx`, kết quả trả về).
- Exception hay gặp: `ArgumentNullException`, `ArgumentException`, `InvalidOperationException`, `KeyNotFoundException`, `NullReferenceException`, `OperationCanceledException`.

---

## 10. Bộ nhớ, GC và IDisposable

### 10.1 Stack vs Heap
| | Stack | Managed heap |
| :--- | :--- | :--- |
| Chứa | Local variable, tham số, frame của method | Object của reference type, value type bị box |
| Thu hồi | Tự động khi method return | Garbage Collector |
| Tốc độ | Rất nhanh | Cấp phát nhanh, thu hồi tốn chi phí GC |

### 10.2 Garbage Collector và generation
GC tìm object không còn được tham chiếu (từ root: biến local, static, register) và thu hồi. Chia **generation** vì đa số object chết trẻ.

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
- Không gọi `GC.Collect()` trong code ứng dụng.

### 10.3 IDisposable và using
GC chỉ quản lý **bộ nhớ managed**. Tài nguyên khác (file handle, connection, socket) phải giải phóng chủ động qua `Dispose()`.
```csharp
using (var conn = new SqlConnection(cs))   // dạng block
{
    conn.Open();
}                                          // Dispose() ở đây, kể cả khi có exception

using var stream = File.OpenRead(path);    // using declaration (C# 8)
// Dispose() khi ra khỏi scope bao ngoài (cuối method/block)

await using var db = new AppDbContext();   // IAsyncDisposable → DisposeAsync()
```

### 10.4 Dispose vs Finalizer
| | `Dispose()` | Finalizer `~MyClass()` |
| :--- | :--- | :--- |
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

---

## 11. Delegate, lambda, event

### 11.1 Delegate, Func, Action, Predicate
Delegate = kiểu "con trỏ hàm" type-safe. Dùng sẵn `Func`/`Action` thay vì tự khai báo.

| Kiểu | Chữ ký | Ví dụ |
| :--- | :--- | :--- |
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

### 11.2 Lambda và closure
Lambda capture **biến** (không phải giá trị tại thời điểm tạo).
```csharp
var actions = new List<Action>();
for (int i = 0; i < 3; i++) actions.Add(() => Console.Write(i));
actions.ForEach(a => a());        // 333 (cùng một biến i)

for (int i = 0; i < 3; i++) { int copy = i; actions.Add(() => Console.Write(copy)); }
foreach (var x in new[] { 0, 1, 2 }) { /* foreach: mỗi vòng biến mới (C# 5+) → OK */ }
```
- `static` lambda (`static x => x * 2`) cấm capture, tránh cấp phát ngầm.

### 11.3 Event
`event` là delegate được bảo vệ: bên ngoài chỉ `+=`/`-=`, chỉ class sở hữu được **raise** hoặc gán đè.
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
- Quên `-=` khi publisher sống lâu hơn subscriber → **memory leak** (publisher giữ reference tới subscriber).

| | Field delegate `public` | `event` |
| :--- | :--- | :--- |
| Bên ngoài gán `=` | Được (xóa hết handler khác) | Không |
| Bên ngoài gọi | Được | Không |
| Bên ngoài `+=`/`-=` | Được | Được |

---

## 12. Tính năng ngôn ngữ hiện đại

### 12.1 Pattern matching và switch expression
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

### 12.2 Tuple và deconstruction
```csharp
(int Min, int Max) Range(int[] xs) => (xs.Min(), xs.Max());
var (min, max) = Range([3, 1, 9]);       // min = 1, max = 9
var t = (Name: "An", Age: 20);
Console.WriteLine(t.Name);
(a, b) = (b, a);                          // swap
```

### 12.3 Cú pháp gọn khác
| Tính năng | Ví dụ |
| :--- | :--- |
| File-scoped namespace (C# 10) | `namespace Shop.Core;` |
| Global using (C# 10) | `global using System.Text;` |
| Top-level statements (C# 9) | `Program.cs` không cần `class Program`/`Main` |
| Target-typed `new` (C# 9) | `List<int> xs = new();` |
| Expression-bodied member | `public int Double(int x) => x * 2;` |
| Index / Range (C# 8) | `arr[^1]`, `arr[1..3]` |
| Collection expression (C# 12) | `int[] a = [1, 2, 3];` |
| `required` member (C# 11) | `public required string Name { get; init; }` |
| Raw string literal (C# 11) | `"""..."""` |
| `nameof` | `nameof(order.Id)` → `"Id"` |
| `field` keyword (C# 14) | `public string Name { get; set => field = value.Trim(); }` |

### 12.4 Attribute và reflection (mức đọc hiểu)
Attribute gắn metadata lên code; framework đọc lại bằng reflection (ASP.NET Core routing, validation, xUnit…).
```csharp
public class CreateUserDto
{
    [Required, MaxLength(100)] public string Name { get; set; } = "";
}
var props = typeof(CreateUserDto).GetProperties();   // reflection: chậm, tránh trong hot path
```

---

## 13. So sánh nhanh

| Cặp | Khác biệt cốt lõi |
| :--- | :--- |
| `==` vs `Equals()` | `==` là operator (static, theo kiểu khai báo, mặc định so reference với class); `Equals` virtual (theo kiểu runtime). `string`, `record` override cả hai để so giá trị |
| `class` vs `struct` | Reference vs value; struct cho giá trị nhỏ bất biến |
| `record` vs `class` | Record có equality theo giá trị, `with`, `ToString` sẵn |
| `abstract class` vs `interface` | State + 1 base vs hợp đồng + đa implement |
| `override` vs `new` | Đa hình theo runtime vs che giấu theo kiểu khai báo |
| `const` vs `readonly` | Compile-time, nhúng vào caller vs runtime, gán ở constructor |
| `var` vs `dynamic` | Static typing suy luận vs kiểm tra lúc runtime |
| `ref` vs `out` vs `in` | Đọc+ghi / bắt buộc gán / chỉ đọc |
| `is` vs `as` vs cast | Kiểm tra (+gán) / trả null nếu sai / ném exception nếu sai |
| `throw` vs `throw ex` | Giữ vs mất stack trace gốc |
| `Dispose` vs Finalizer | Chủ động, ngay lập tức vs GC gọi, không xác định |
| `int?` vs `string?` | Kiểu thật `Nullable<int>` vs chỉ là annotation compile-time |
| `Func` vs `Action` | Có kiểu trả về (tham số cuối) vs trả `void` |
| delegate field vs `event` | Ai cũng gọi/gán đè vs chỉ owner raise |
| `IEnumerable<T>` vs `IReadOnlyList<T>` (kiểu trả về) | Chỉ duyệt, có thể lazy vs đã materialize, có `Count` và index |

---

## 14. Bẫy hay gặp
- **Mutable struct** — struct có setter, sửa qua property/collection chỉ sửa bản copy → làm struct bất biến (`readonly struct`) ([README 4](README.md#4-bẫy-thường-gặp--best-practices-gotchas)).
- **Collection cũ** — `ArrayList`, `Hashtable` gây boxing, mất type-safety → `List<T>`, `Dictionary<TKey,TValue>` ([README 4](README.md#4-bẫy-thường-gặp--best-practices-gotchas)).
- **Lạm dụng `!`** — chỉ tắt cảnh báo, null thật vẫn ném `NullReferenceException` → kiểm tra null hoặc sửa thiết kế ([README 4](README.md#4-bẫy-thường-gặp--best-practices-gotchas)).
- **Unbox sai kiểu** — `(long)boxedInt` ném `InvalidCastException` → `(long)(int)boxed`.
- **"Value type luôn trên stack"** — sai: field của class, phần tử array, value bị box nằm trên heap.
- **So sánh `object` chứa string bằng `==`** — so reference → dùng `Equals` hoặc ép về `string`.
- **`throw ex;`** — mất stack trace → `throw;`.
- **Nuốt exception** — `catch { }` rỗng che lỗi → log và ném lại, hoặc chỉ bắt exception xử lý được.
- **Thứ tự catch** — catch chung trước catch cụ thể → lỗi compile; luôn cụ thể trước.
- **Quên Dispose** — connection/stream không `using` → rò rỉ handle, cạn connection pool → luôn `using`/`await using`.
- **Lambda capture biến vòng `for`** — tất cả closure thấy giá trị cuối → copy ra biến local trong vòng.
- **Quên `-=` event** — subscriber không được GC → hủy đăng ký khi không dùng.
- **Nối chuỗi trong vòng lặp** — tạo nhiều chuỗi rác → `StringBuilder` hoặc `string.Join`.
- **`double` cho tiền** — sai số làm tròn → `decimal`.
- **Đổi `public const` trong library** — caller vẫn giữ giá trị cũ cho tới khi build lại → `static readonly`.
- **Tràn số im lặng** — `int.MaxValue + 1` ra số âm → `checked` hoặc dùng `long`.
- **`Dictionary[key]` khi chưa chắc có key** — `KeyNotFoundException` → `TryGetValue`.
- **Không bật analyzer** — lỗi style/null lọt vào code → bật `<Nullable>enable</Nullable>`, analyzer (StyleCop) và `TreatWarningsAsErrors` trong CI; chỉnh severity rule trong `.editorconfig`.

---

## 15. Câu hỏi phỏng vấn hay gặp

**Câu 1: Value type và reference type khác nhau thế nào? Value type có luôn nằm trên stack không?**
- Value type chứa dữ liệu trực tiếp, gán là copy giá trị. Reference type chứa reference tới object trên heap, gán là copy reference.
- Không. Value type nằm "nơi khai báo": biến local → stack; field của class, phần tử array, giá trị bị box → heap.
- Reference type luôn trên managed heap. → xem [mục 2](#2-hệ-thống-kiểu)

**Câu 2: Boxing và unboxing là gì? Vì sao nên tránh?**
- Boxing: value type → `object`/interface, cấp phát object mới trên heap và copy giá trị vào. Unboxing: lấy giá trị ra, phải cast đúng kiểu gốc.
- Tốn cấp phát và tạo rác cho GC. Unbox sai kiểu (`(long)boxedInt`) ném `InvalidCastException`.
- Tránh bằng generic (`List<int>` thay `ArrayList`). → xem [mục 2](#2-hệ-thống-kiểu)

**Câu 3: Class, struct, record khác nhau thế nào? Khi nào dùng struct?**
- `class`: reference, so sánh `==` theo reference, có kế thừa → lựa chọn mặc định (entity, service).
- `struct`: value, không kế thừa. Dùng cho giá trị nhỏ (≤ ~16 byte), bất biến, ít bị box.
- `record`: so sánh theo giá trị, có sẵn `Equals`/`ToString`/`with` → DTO, value object, message. → xem [mục 3](#3-class-struct-record)

**Câu 4: Interface và abstract class khác nhau thế nào? Khi nào chọn cái nào?**
- Interface: hợp đồng "can-do", một class implement nhiều interface, không có instance field. Hợp cho DI, mock test.
- Abstract class: khung chung "is-a", có field, constructor, chỉ kế thừa được 1. Hợp khi các lớp con cùng họ cần chia sẻ code + state.
- Từ C# 8 interface có default implementation, nhưng vẫn không có state. → xem [mục 4](#4-oop)

**Câu 5: `override` và `new` trên method khác nhau thế nào?**
- `override` (method base phải `virtual`/`abstract`): đa hình thật, gọi theo kiểu runtime.
- `new`: che giấu method base, gọi theo kiểu khai báo.
- `Base b = new Derived();` → `b.Hi()` (override) ra "Derived", `b.Name()` (new) ra "Base". → xem [mục 4](#4-oop)

**Câu 6: `==` và `Equals()` khác nhau thế nào?**
- `==` là operator static, chọn theo kiểu khai báo; với class mặc định so reference.
- `Equals` là virtual, chạy theo kiểu runtime.
- Bẫy: hai `object` cùng chứa chuỗi "hello" (tạo khác nhau) → `oa == ob` là False, `oa.Equals(ob)` là True. `string` và `record` override cả hai để so giá trị. → xem [mục 13](#13-so-sánh-nhanh)

**Câu 7: `const` và `readonly` khác nhau thế nào?**
- `const`: compile-time, chỉ kiểu nguyên thủy/string, giá trị được chép thẳng vào assembly gọi tới.
- `readonly`: gán lúc khai báo hoặc trong constructor, mọi kiểu, đọc lúc runtime.
- Bẫy: đổi `public const` trong library mà không build lại app gọi → app vẫn dùng giá trị cũ. Hằng dùng chung nên là `static readonly`. → xem [mục 2](#2-hệ-thống-kiểu)

**Câu 8: `ref`, `out`, `in` khác nhau thế nào? Truyền object vào method rồi gán `p = new ...` thì caller có thấy không?**
- `ref`: phải gán trước, method đọc/ghi được. `out`: không cần gán trước, method bắt buộc gán (`TryParse`). `in`: chỉ đọc, dùng để truyền struct lớn không copy.
- Mặc định là by value: với reference type là copy reference. Sửa `p.X` thì caller thấy, gán `p = new ...` thì caller không thấy (trừ khi dùng `ref`). → xem [mục 2](#2-hệ-thống-kiểu)

**Câu 9: Vì sao string là immutable? Khi nào dùng `StringBuilder`?**
- Mọi thao tác "sửa" string đều tạo chuỗi mới. Lợi: an toàn khi dùng chung, thread-safe, dùng được làm key, có interning cho literal.
- Nối chuỗi nhiều lần trong vòng lặp → tạo nhiều chuỗi rác → dùng `StringBuilder` (sửa trên buffer) hoặc `string.Join`. → xem [mục 7](#7-string)

**Câu 10: `throw;` và `throw ex;` khác nhau thế nào?**
- `throw;` ném lại, giữ nguyên stack trace gốc → nên dùng.
- `throw ex;` reset stack trace về dòng hiện tại → mất vị trí lỗi gốc.
- Muốn thêm ngữ cảnh: `throw new AppException("msg", ex);`, lỗi gốc nằm trong `InnerException`. → xem [mục 9](#9-exception)

**Câu 11: GC hoạt động thế nào? Generation và LOH là gì?**
- GC tìm object không còn được tham chiếu từ root (biến local, static, register) và thu hồi.
- Chia Gen0/Gen1/Gen2 vì đa số object chết trẻ: Gen0 dọn thường xuyên, rẻ; Gen2 chứa object sống lâu, dọn ít, đắt.
- LOH: object ≥ 85.000 byte, chỉ dọn cùng Gen2, mặc định không compact → tránh cấp phát mảng lớn liên tục (dùng `ArrayPool<T>`). Không gọi `GC.Collect()` trong code ứng dụng. → xem [mục 10](#10-bộ-nhớ-gc-và-idisposable)

**Câu 12: Đã có GC rồi thì sao còn cần `IDisposable`? `Dispose` khác finalizer thế nào?**
- GC chỉ quản lý bộ nhớ managed. File handle, DB connection, socket phải giải phóng chủ động qua `Dispose()` (`using`/`await using`).
- `Dispose`: code gọi, chạy ngay, deterministic. Finalizer: GC gọi, thời điểm không xác định, object sống thêm 1 vòng GC; chỉ cần khi giữ trực tiếp unmanaged handle (hiếm).
- Quên `using` với connection → rò rỉ handle, cạn connection pool. → xem [mục 10](#10-bộ-nhớ-gc-và-idisposable)

**Câu 13: Delegate và event khác nhau thế nào? Event gây memory leak ra sao?**
- `event` là delegate được bảo vệ: bên ngoài chỉ `+=`/`-=`, chỉ class sở hữu được raise hoặc gán đè. Field delegate `public` thì ai cũng gọi được và gán `=` xóa hết handler khác.
- Leak: publisher sống lâu hơn subscriber mà quên `-=` → publisher giữ reference tới subscriber, GC không thu hồi được. → xem [mục 11](#11-delegate-lambda-event)

**Câu 14: Đoạn code này in ra gì? Vì sao?**
```csharp
var actions = new List<Action>();
for (int i = 0; i < 3; i++) actions.Add(() => Console.Write(i));
actions.ForEach(a => a());
```
- In `333`. Lambda capture biến `i` (không phải giá trị lúc tạo), cả 3 closure dùng chung một `i` đã thành 3.
- Sửa: copy ra biến local trong vòng (`int copy = i;`). `foreach` từ C# 5 mỗi vòng là biến mới nên không bị. → xem [mục 11](#11-delegate-lambda-event)

**Câu 15: `int?` và `string?` khác nhau thế nào? Bật nullable reference type có chặn được `NullReferenceException` không?**
- `int?` là kiểu thật `Nullable<int>` (struct có `HasValue` + `Value`).
- `string?` chỉ là annotation compile-time: compiler cảnh báo khả năng null, runtime không đổi gì.
- Nên không chặn tuyệt đối: `!` chỉ tắt cảnh báo, null thật vẫn ném NRE. Vẫn cần guard (`ArgumentNullException.ThrowIfNull`). → xem [mục 6](#6-nullable)
