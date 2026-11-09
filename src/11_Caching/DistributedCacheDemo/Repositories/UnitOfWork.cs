using DistributedCacheDemo.Data;

namespace DistributedCacheDemo.Repositories
{
    // Bọc AppDbContext để service không phụ thuộc EF Core.
    // AppDbContext là Scoped → cùng instance với các repository trong một request → một SaveChanges lưu hết.
    public class UnitOfWork : IUnitOfWork
    {
        private readonly AppDbContext _db;

        public UnitOfWork(AppDbContext db)
        {
            _db = db;
        }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            return _db.SaveChangesAsync(cancellationToken);
        }
    }
}
