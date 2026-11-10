using Npgsql;
using System.Text;

// Buổi 31 — app chạy trên máy host kết nối PostgreSQL chạy trong container.
// Chạy: dotnet run --project src/12_Docker/PgConnect

Console.OutputEncoding = Encoding.UTF8;

var connectionString = "Host=localhost;Port=5432;Username=postgres;Password=Passw0rd!;Database=postgres";

await using var connection = new NpgsqlConnection(connectionString);
await connection.OpenAsync();

await using var command = new NpgsqlCommand("select version()", connection);
var version = await command.ExecuteScalarAsync();
Console.WriteLine(version);

Console.WriteLine("Kết nối thành công tới PostgreSQL trong container");

await using var countCommand = new NpgsqlCommand("select count(*) from notes", connection);
var count = await countCommand.ExecuteScalarAsync();
Console.WriteLine($"Số dòng trong notes: {count}");