using CSharpBasics;
using System.Text;

Console.OutputEncoding = Encoding.UTF8;
Console.InputEncoding = Encoding.UTF8;

Console.WriteLine("==================================================================");
Console.WriteLine("   MỤC 1: C# NỀN TẢNG (KIỂU DỮ LIỆU, STRUCT, GENERICS, NULLABLE)  ");
Console.WriteLine("==================================================================");

Demo01_ValueVsReference.Run();
Demo02_BoxingUnboxing.Run();
Demo03_ClassVsStruct.Run();
Demo04_GenericsConstraints.Run();
Demo05_NullableSafety.Run();

Console.WriteLine("\nHoàn tất chạy kiểm chứng 5 đoạn code minh họa!");