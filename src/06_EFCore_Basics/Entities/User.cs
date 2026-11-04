namespace EFCoreBasics.Entities
{
    public class User
    {
        public int Id { get; set; }

        public string Username { get; set; } = string.Empty;

        public string Email { get; set; } = string.Empty;

        public DateTime CreatedAt { get; set; }

        // Navigation Property: Quan hệ 1-N (1 User có nhiều Posts)
        public ICollection<Post> Posts { get; set; } = new List<Post>();
    }
}
