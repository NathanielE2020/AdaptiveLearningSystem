using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace AdaptiveLearningSystem.Models
{
    [Table("ActivityLog", Schema = "dbo")]
    public class ActivityLog
    {
        public long Id { get; set; }

        public int? UserId { get; set; }
        public UserProfile? User { get; set; }

        [Required, StringLength(100)]
        public string Action { get; set; } = string.Empty;

        [StringLength(100)]
        public string? EntityName { get; set; }

        [StringLength(50)]
        public string? EntityId { get; set; }

        [StringLength(2000)]
        public string? Details { get; set; }

        [StringLength(45)]
        public string? IpAddress { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
