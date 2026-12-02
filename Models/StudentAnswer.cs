using System.ComponentModel.DataAnnotations.Schema;

namespace AdaptiveLearningSystem.Models
{
    [Table("StudentAnswer", Schema = "dbo")]
    public class StudentAnswer
    {
        public int Id { get; set; }

        public int QuizAttemptId { get; set; }
        public QuizAttempt? Attempt { get; set; }

        public int QuestionId { get; set; }
        public Question? Question { get; set; }

        public int? SelectedAnswerOptionId { get; set; }
        public AnswerOption? SelectedAnswerOption { get; set; }

        public string? WrittenAnswer { get; set; }

        public bool IsCorrect { get; set; }

        public decimal MarksAwarded { get; set; }
    }
}
