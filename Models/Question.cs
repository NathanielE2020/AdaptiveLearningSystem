using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace AdaptiveLearningSystem.Models
{
    [Table("Question", Schema = "dbo")]
    public class Question
    {
        public int Id { get; set; }

        [Required, StringLength(1000)]
        public string QuestionText { get; set; } = string.Empty;

        [Required, StringLength(30)]
        public string QuestionType { get; set; } = "MCQ";

        [Required, StringLength(1000)]
        public string CorrectAnswer { get; set; } = string.Empty;

        [StringLength(200)]
        public string? Topic { get; set; }

        public int? TopicId { get; set; }
        public Topic? TopicEntity { get; set; }

        public int Marks { get; set; } = 1;

        public int QuizId { get; set; }
        public Quiz? Quiz { get; set; }

        public ICollection<AnswerOption> AnswerOptions { get; set; } = new List<AnswerOption>();
    }
}
