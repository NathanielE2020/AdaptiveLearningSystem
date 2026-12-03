
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace AdaptiveLearningSystem.Models
{
    [Table("VideoLesson", Schema = "dbo")]
    public class VideoLesson
    {
        public int Id { get; set; }

        [Required, StringLength(200)]
        public string Title { get; set; } = string.Empty;

        [StringLength(1000)]
        public string? Description { get; set; }

        [Required, StringLength(500)]
        public string VideoUrl { get; set; } = string.Empty;

        [Column(TypeName = "varbinary(max)")]
        public byte[]? VideoData { get; set; }

        [Range(0, 1440)]
        public int DurationMinutes { get; set; }

        public bool IsPublished { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public int TopicId { get; set; }
        public Topic? Topic { get; set; }

        public int CreatedById { get; set; }
        public UserProfile? CreatedBy { get; set; }

        public int? PdfDocumentId { get; set; }
        public PdfDocument? PdfDocument { get; set; }

        public ICollection<UserProgress> UserProgressRecords { get; set; }
            = new List<UserProgress>();
    }
}
