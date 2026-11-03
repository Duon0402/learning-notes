namespace LinqAsync
{
    public static class Demo01_LinqExecution
    {
        public static void Run()
        {
            Console.WriteLine("=================================================");
            Console.WriteLine(" 1. KIỂM CHỨNG DEFERRED EXECUTION TRONG LINQ");
            Console.WriteLine("=================================================");

            var numbers = new List<int> { 1, 2, 3, 4, 5 };

            // 1. Định nghĩa truy vấn Deferred: Chưa có tính toán nào chạy ở đây!
            int executionCount = 0;
            var query = numbers.Where(n =>
            {
                executionCount++;
                return n % 2 == 0;
            });

            Console.WriteLine($"Sau khi định nghĩa query: executionCount = {executionCount} (Vẫn là 0)");
        }
    }
}
