namespace LinqAsync;

public static class Program
{
    public static async Task Main()
    {
        Console.WriteLine("****************************************************************");
        Console.WriteLine(" MỤC 2: C# NÂNG CAO — LINQ, ENUMERABLE VS QUERYABLE, ASYNC/AWAIT");
        Console.WriteLine("****************************************************************");

        Demo01_LinqExecution.Run();
        //Demo02_EnumerableVsQueryable.Run();
        //await Demo03_AsyncAwaitDeepDive.RunAsync();

        Console.WriteLine("\nHoàn tất chạy kiểm chứng toàn bộ kịch bản Mục 2!");
    }
}