using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace AdaptiveLearningSystem.Models
{
    [Table("UserProgress", Schema = "dbo")]
    public class UserProgress
    {
        public int Id { get; set; }

        public int UserId { get; set; }
        public UserProfile? User { get; set; }

        public int TopicId { get; set; }
        public Topic? Topic { get; set; }

        public int? VideoLessonId { get; set; }
        public VideoLesson? VideoLesson { get; set; }

        [Range(0, 100)]
        public decimal CompletionPercentage { get; set; }

        [Required, StringLength(30)]
        public string Status { get; set; } = "NotStarted";

        public DateTime LastAccessedAt { get; set; } = DateTime.UtcNow;
        public DateTime? CompletedAt { get; set; }
    }
}
