namespace CSharpBasics
{
    // Struct bất biến: Kích thước 16 bytes (2 double * 8 bytes)
    public readonly struct Vector2D
    {
        public double X { get; }
        public double Y { get; }


        public Vector2D(double x, double y)
        {
            X = x;
            Y = y;
        }

        // Tham số 'in' truyền tham chiếu tránh copy dữ liệu; 'readonly struct' ngăn ngừa defensive copy
        public readonly double DistanceTo(in Vector2D other)
        {
            double dx = other.X - X;
            double dy = other.Y - Y;
            return Math.Sqrt(dx * dx + dy * dy);
        }
    }

    public static class Demo03_ClassVsStruct
    {
        public static void Run()
        {
            Console.WriteLine("\n--- [Minh họa 3]: Readonly Struct & Tối ưu hóa Tham chiếu 'in' ---");
            var v1 = new Vector2D(3.0, 4.0);
            var v2 = new Vector2D(6.0, 8.0);

            double dist = v1.DistanceTo(in v2);
            Console.WriteLine($"Khoảng cách tính toán: {dist:F2}");
        }
    }
}
