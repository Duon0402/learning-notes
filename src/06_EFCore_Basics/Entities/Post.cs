namespace EFCoreBasics.Entities
{
    public class Post
    {
        public int Id { get; set; }

        public string Title { get; set; } = string.Empty;

        public string Content { get; set; } = string.Empty;

        public bool IsPublished { get; set; }

        // Foreign Key
        public int UserId { get; set; }

        // Navigation Property trỏ về User
        public User User { get; set; } = null!;
    }
}
