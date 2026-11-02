namespace CSharpBasics
{
    public interface IEntity<TId>
    {
        TId Id { get; set; }
    }

    // Minh họa kết hợp đa ràng buộc: class, interface, new()
    public class GenericRepository<TEntity, TId>
        where TEntity : class, IEntity<TId>, new()
        where TId : struct // Bắt buộc ID là kiểu giá trị không null (int, Guid...)
    {
        private readonly List<TEntity> _storage = new();

        public TEntity CreateAndPersist(TId id)
        {
            TEntity entity = new TEntity(); // Hợp lệ nhờ ràng buộc new()
            entity.Id = id;                 // Hợp lệ nhờ ràng buộc IEntity<TId>
            _storage.Add(entity);
            return entity;
        }

        public int Count => _storage.Count;
    }

    public class Product : IEntity<int>
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    public static class Demo04_GenericsConstraints
    {
        public static void Run()
        {
            Console.WriteLine("\n--- [Minh họa 4]: Generics & Ràng Buộc Tham Số Kiểu ---");
            var repo = new GenericRepository<Product, int>();
            var p = repo.CreateAndPersist(101);
            p.Name = "Bàn phím cơ Custom";

            Console.WriteLine($"Đã khởi tạo thực thể: Id = {p.Id}, Name = {p.Name} (Tổng: {repo.Count})");
        }
    }
}
