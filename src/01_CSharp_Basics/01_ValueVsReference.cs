namespace CSharpBasics
{
    public struct PointVal
    {
        public int X;
        public int Y;
    }

    public class PointRef
    {
        public int X;
        public int Y;
    }

    public static class Demo01_ValueVsReference
    {
        public static void Run()
        {
            Console.WriteLine("--- [Minh họa 1]: Value Semantics vs Reference Semantics ---");

            // Value Semantics: Copy dữ liệu vào ô nhớ độc lập
            PointVal v1 = new PointVal { X = 10, Y = 20 };
            PointVal v2 = v1;
            v2.X = 999;
            Console.WriteLine($"Value Type -> v1.X: {v1.X} (Vẫn là 10), v2.X: {v2.X}");

            // Reference Semantics: Copy con trỏ tham chiếu
            PointRef r1 = new PointRef { X = 10, Y = 20 };
            PointRef r2 = r1;
            r2.X = 999;
            Console.WriteLine($"Ref Type   -> r1.X: {r1.X} (Đã đổi thành 999 vì cùng trỏ 1 đối tượng), r2.X: {r2.X}");
        }
    }
}
