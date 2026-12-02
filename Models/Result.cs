using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace AdaptiveLearningSystem.Models
{
    [Table("Result", Schema = "dbo")]
    public class Result
    {
        public int Id { get; set; }
        public int QuizAttemptId { get; set; }
        public QuizAttempt? QuizAttempt { get; set; }

        public string Recommendation { get; set; } = string.Empty;

        public decimal AverageScore { get; set; }

        [Required, StringLength(30)]
        public string RecommendedDifficulty { get; set; } = "Easy";

        [StringLength(1000)]
        public string? WeakTopics { get; set; }

        [StringLength(1000)]
        public string? StrongTopics { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
