using EFCoreBasics.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EFCoreBasics.Data.Configurations
{
    public class PostConfiguration : IEntityTypeConfiguration<Post>
    {
        public void Configure(EntityTypeBuilder<Post> builder)
        {
            // 1. Chỉ định tên bảng
            builder.ToTable("Posts");

            // 2. Cấu hình Khóa chính
            builder.HasKey(p => p.Id);

            // 3. Ràng buộc các thuộc tính
            builder.Property(p => p.Title)
                .IsRequired()
                .HasMaxLength(200);

            builder.Property(p => p.Content)
            .IsRequired();

            // 4. Thiết lập Quan hệ 1-N (User - Posts)
            builder.HasOne(p => p.User)
                .WithMany(u => u.Posts)
                .HasForeignKey(p => p.UserId)
                .OnDelete(DeleteBehavior.Cascade); // Xóa User sẽ tự động xóa các Posts liên quan
        }
    }
}
