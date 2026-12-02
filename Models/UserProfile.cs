using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace AdaptiveLearningSystem.Models
{
    [Table("UserProfile", Schema = "dbo")]
    public class UserProfile
    {
        public int Id { get; set; }

        [Required, StringLength(120)]
        public string FullName { get; set; } = string.Empty;

        [Required, EmailAddress, StringLength(150)]
        public string Email { get; set; } = string.Empty;

        [Required, StringLength(512)]
        public string PasswordHash { get; set; } = string.Empty;

        [Required, StringLength(36)]
        public string SecurityStamp { get; set; } = Guid.NewGuid().ToString("N");

        [StringLength(64)]
        public string? PasswordResetTokenHash { get; set; }

        public DateTime? PasswordResetTokenExpiresAt { get; set; }

        [Required, StringLength(30)]
        public string Role { get; set; } = "Student";

        public int? RoleId { get; set; }
        public Role? RoleEntity { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public string? Institution { get; set; }
        public string? Department { get; set; }

        public ICollection<PdfDocument> UploadedPdfs { get; set; } = new List<PdfDocument>();
        public ICollection<QuizAttempt> QuizAttempts { get; set; } = new List<QuizAttempt>();
        public ICollection<VideoLesson> CreatedVideoLessons { get; set; } = new List<VideoLesson>();
        public ICollection<UserProgress> ProgressRecords { get; set; } = new List<UserProgress>();
        public ICollection<ActivityLog> ActivityLogs { get; set; } = new List<ActivityLog>();
        public ICollection<UserNotification> Notifications { get; set; } = new List<UserNotification>();
    }
}
