using AdaptiveLearningSystem.Models;

namespace AdaptiveLearningSystem.ViewModels
{
    public class QuizTakeViewModel
    {
        public int QuizId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Difficulty { get; set; } = string.Empty;
        public List<Question> Questions { get; set; } = new();

        public Guid SubmissionToken { get; set; }

        public Dictionary<int, int?> SelectedOptions { get; set; } = new();
        public Dictionary<int, string?> WrittenAnswers { get; set; } = new();
    }
}