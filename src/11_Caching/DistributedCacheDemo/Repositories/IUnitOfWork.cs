namespace DistributedCacheDemo.Repositories
{
    // Unit of Work: lưu mọi thay đổi của một nghiệp vụ trong một transaction.
    // Service gọi SaveChangesAsync() một lần ở cuối nghiệp vụ — repository không bao giờ tự lưu (buổi 27).
    public interface IUnitOfWork
    {
        Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
    }
}
