using System.ComponentModel.DataAnnotations;

namespace AspNetCoreBasics.Models
{
    public class TodoItem
    {
        public int Id { get; set; }

        [Required, MaxLength(200)]
        public string Title { get; set; } = string.Empty;

        public bool IsDone { get; set; }
    }
}
