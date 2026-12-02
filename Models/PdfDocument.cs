using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace AdaptiveLearningSystem.Models
{
    [Table("PdfDocument", Schema = "dbo")]
    public class PdfDocument
    {
        public int Id { get; set; }

        [Required, StringLength(200)]
        public string Title { get; set; } = string.Empty;

        [Required, StringLength(150)]
        public string Course { get; set; } = "General";

        [StringLength(1000)]
        public string? Description { get; set; }

        [Required, StringLength(255)]
        public string FileName { get; set; } = string.Empty;

        [Required, StringLength(80)]
        public string ContentType { get; set; } = "application/pdf";

        public byte[] FileData { get; set; } = Array.Empty<byte>();

        public string? ExtractedText { get; set; }

        public string? ExtractionMetadataJson { get; set; }

        [StringLength(30)]
        public string Status { get; set; } = "Uploaded";

        public DateTime UploadedAt { get; set; } = DateTime.UtcNow;

        public int UploadedById { get; set; }
        public UserProfile? UploadedBy { get; set; }

        public ICollection<Quiz> Quizzes { get; set; } = new List<Quiz>();
        public ICollection<VideoLesson> VideoLessons { get; set; } = new List<VideoLesson>();
    }
}
