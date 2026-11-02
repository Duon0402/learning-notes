namespace CSharpBasics
{
    public static class Demo02_BoxingUnboxing
    {
        public static void Run()
        {
            Console.WriteLine("\n--- [Minh họa 2]: Boxing, Unboxing & Bẫy Ép Sai Kiểu ---");

            int original = 23;

            // Boxing: Cấp phát một Object bọc trên Managed Heap
            object boxed = original;
            Console.WriteLine($"Đã box int vào object trên Heap: {boxed}");

            // Unboxing hợp lệ: Trích xuất chính xác kiểu dữ liệu gốc ra Stack
            int unboxed = (int)boxed;
            Console.WriteLine($"Unbox thành công: {unboxed}");

            // Bẫy lỗi: Unbox sai kiểu nguyên thủy ban đầu
            try
            {
                short wrongCast = (short)boxed; // Ném ngoại lệ System.InvalidCastException
            }
            catch (InvalidCastException ex)
            {
                Console.WriteLine($"Bắt lỗi Unboxing sai kiểu: {ex.GetType().Name} - {ex.Message}");
            }
        }
    }
}
