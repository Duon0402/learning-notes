# Mục 1: C# Nền Tảng (Data Types, Class vs Struct, Generics, Nullable)

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → Learn the Basics of C# · Kế hoạch TECH: buổi #1
>
> Tra nhanh: [CHEATSHEET.md](CHEATSHEET.md)

## 1. Mục tiêu bài học (Why & What)
- **Vấn đề giải quyết**: Làm chủ 4 cơ chế gốc rễ của ngôn ngữ C#: cơ chế lưu trữ Stack vs Heap, quy tắc sao chép dữ liệu, thiết kế struct hiệu năng cao,trừu tượng hóa an toàn kiểu với Generics, và loại trừ lỗi ném ngoại lệ `NullReferenceException`.
- **Vị trí trong lộ trình (aspnet-core.pdf)**: Là nhánh bắt buộc tiên quyết (*C# Basics*). Đây là nền tảng trực tiếp để hiểu cách ASP.NET Core truyền nhận dữ liệu qua Middleware/Controller, đăng ký vòng đời đối tượng trong Dependency Injection, và tối ưu hóa GC Allocation trong các ứng dụng web chịu tải lớn.

---

## 2. Bản chất kỹ thuật & Cơ chế bên dưới (Under the hood)

### A. Value Types vs Reference Types
- **Value Types**: Kế thừa gián tiếp từ `System.ValueType`. Lưu trữ trực tiếp dữ liệu trên Stack (khi là biến cục bộ) hoặc inline bên trong đối tượng chứa nó trên Heap. Mang ngữ nghĩa giá trị (**Value Semantics**): khi gán hoặc truyền vào phương thức, hệ thống thực hiện sao chép toàn bộ bit dữ liệu sang ô nhớ mới; hai biến hoạt động độc lập.
- **Reference Types**: Kế thừa trực tiếp từ `System.Object`. Dữ liệu thực thể luôn cấp phát trên Managed Heap và được dọn dẹp bởi Garbage Collector (GC). Biến cục bộ trên Stack chỉ nắm giữ địa chỉ con trỏ tham chiếu (4 bytes trên 32-bit, 8 bytes trên 64-bit). Phép gán sao chép con trỏ tham chiếu (**Reference Semantics**); hai biến cùng trỏ vào một vùng nhớ trên Heap.

### B. Boxing & Unboxing
- **Boxing**: Quá trình chuyển đổi ngầm định một kiểu giá trị thành `object` hoặc một `interface`. CLR cấp phát một khối nhớ mới trên Heap (kèm Object Header) và copy dữ liệu nguyên thủy vào. Việc boxing liên tục trong luồng xử lý sẽ gây nghẽn hiệu năng do kích hoạt GC Gen 0 dọn dẹp.
- **Unboxing**: Trích xuất tường minh giá trị từ đối tượng bọc trên Heap trở về Stack. Bắt buộc phải ép đúng 100% kiểu nguyên thủy ban đầu, nếu ép sai kiểu sẽ ném `System.InvalidCastException` ở runtime.

### C. Class vs Struct & Tối ưu hóa `readonly struct`
- **Quy chuẩn lựa chọn (Microsoft Guidelines)**: Mặc định luôn chọn `class`. Chỉ chọn `struct` khi: (1) Đại diện giá trị logic đơn lẻ; (2) Kích thước nhỏ dưới 16 bytes; (3) Bất biến (**Immutable**); (4) Không bị boxing thường xuyên.
- **Defensive Copy & `readonly struct`**: Khi truyền struct qua tham chiếu chỉ đọc `in`, nếu struct không được khai báo `readonly struct`, trình biên dịch buộc phải âm thầm tạo bản sao phòng vệ (*defensive copy*) trước mỗi lời gọi hàm để bảo đảm struct gốc không bị đột biến. Đánh dấu `readonly struct` giúp loại bỏ hoàn toàn chi phí này.

### D. Generics & Type Parameter Constraints (`where T : ...`)
- **Lợi ích**: Bảo đảm an toàn kiểu (Compile-time Type Safety), tái sử dụng mã nguồn và **triệt tiêu hoàn toàn chi phí Boxing/Unboxing** cho các kiểu giá trị khi làm việc với Collection.
- **Ràng buộc phổ biến**:
  - `where T : struct`: Bắt buộc là kiểu giá trị không nullable.
  - `where T : class`: Bắt buộc là kiểu tham chiếu.
  - `where T : notnull`: Bắt buộc không được mang giá trị null.
  - `where T : new()`: Bắt buộc có constructor công khai không tham số (luôn đứng cuối cùng).
  - `where T : Interface / BaseClass`: Bắt buộc kế thừa hoặc triển khai kiểu chỉ định.

### E. Hệ thống Nullable: Value Types vs Reference Types
- **Nullable Value Types (`Nullable<T>` / `T?`)**: Struct gồm giá trị `T Value` và cờ boolean `bool HasValue`. Cơ chế boxing đặc biệt: nếu `HasValue == false`, boxing trả về con trỏ `null` thuần túy, hoàn toàn không tạo object trên Heap.
- **Nullable Reference Types (NRT)**: Cơ chế phân tích tĩnh ở thời điểm biên dịch (Compile-time Static Flow Analysis) ra đời từ C# 8.0. Không thay đổi kích thước bộ nhớ hay mã máy ở runtime. Giúp cảnh báo sớm các nguy cơ dereference trên biến `maybe-null`.

---

## 3. Code thực hành & Kiểm chứng (Code & Verify)
Bao gồm 5 file thực hành độc lập được gọi từ `Program.cs`.

## 4. Bẫy thường gặp & Best Practices (Gotchas)
1. **Tránh Mutable Struct**: Không bao giờ tạo struct có thể thay đổi trạng thái (chứa các setter công khai), vì khi truyền struct qua các hàm hoặc property, bạn đang thao tác trên bản sao mà không làm đổi bản gốc, gây lỗi logic tiềm ẩn.
2. **Không dùng Collection cũ**: Tuyệt đối không dùng `ArrayList`, `Hashtable`. Luôn dùng Generic Collection (`List<T>`, `Dictionary<TKey, TValue>`).
3. **Cẩn trọng với toán tử Null-forgiving (`!`)**: Không lạm dụng `!` chỉ để tắt cảnh báo của compiler. Chỉ dùng khi có logic bảo đảm chắc chắn đối tượng đã được khởi tạo.

---

## 5. Câu hỏi tự vấn kiểm tra (Self-Check Q&A)
- [ ] Khi khai báo `int[] arr = new int[1000];`, mảng `arr` nằm ở đâu và 1000 phần tử nằm ở đâu? *(Đáp án: Mảng là Reference Type nên nằm trên Heap; 1000 phần tử kiểu giá trị nằm inline liên tục bên trong khối nhớ của mảng trên Heap)*.
- [ ] Tại sao không được viết `where T : struct, new()`? *(Đáp án: Mọi struct mặc định đã có sẵn constructor không tham số, việc thêm `new()` là dư thừa và bị compiler cấm)*.
- [ ] Nullable Reference Types (`string?`) có làm tăng kích thước đối tượng trên Heap không? *(Đáp án: Không, NRT chỉ là metadata ở compile-time)*.