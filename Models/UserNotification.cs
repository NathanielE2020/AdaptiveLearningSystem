using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace AdaptiveLearningSystem.Models
{
    [Table("UserNotification", Schema = "dbo")]
    public sealed class UserNotification
    {
        public long Id { get; set; }

        public int UserId { get; set; }
        public UserProfile? User { get; set; }

        [Required, StringLength(200)]
        public string Title { get; set; } = string.Empty;

        [Required, StringLength(2000)]
        public string Message { get; set; } = string.Empty;

        [Required, StringLength(30)]
        public string Category { get; set; } = "General";

        public bool IsRead { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? ReadAt { get; set; }
    }
}
