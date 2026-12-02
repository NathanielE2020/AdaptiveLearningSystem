using System.ComponentModel.DataAnnotations.Schema;

namespace AdaptiveLearningSystem.Models
{
    [Table("QuizAttempt", Schema = "dbo")]
    public class QuizAttempt
    {
        public int Id { get; set; }

        public int QuizId { get; set; }
        public Quiz? Quiz { get; set; }

        public int StudentId { get; set; }
        public UserProfile? Student { get; set; }

        public decimal Score { get; set; }

        public int TotalMarks { get; set; }

        public decimal Percentage { get; set; }

        public int CorrectAnswers { get; set; }

        public int WrongAnswers { get; set; }

        public string PerformanceLevel { get; set; } = "Average";

        public DateTime SubmittedAt { get; set; } = DateTime.UtcNow;
        public Guid? SubmissionToken { get; set; }

        public ICollection<StudentAnswer> StudentAnswers { get; set; } = new List<StudentAnswer>();
        public Result? Result { get; set; }
    }
}
