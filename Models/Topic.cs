using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace AdaptiveLearningSystem.Models
{
    [Table("Topic", Schema = "dbo")]
    public class Topic
    {
        public int Id { get; set; }

        [Required, StringLength(200)]
        public string Name { get; set; } = string.Empty;

        [StringLength(1000)]
        public string? Description { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public ICollection<Question> Questions { get; set; } = new List<Question>();
        public ICollection<VideoLesson> VideoLessons { get; set; } = new List<VideoLesson>();
        public ICollection<UserProgress> UserProgressRecords { get; set; } = new List<UserProgress>();
    }
}
