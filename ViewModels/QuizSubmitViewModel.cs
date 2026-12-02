namespace AdaptiveLearningSystem.ViewModels
{
    public class QuizSubmitViewModel
    {
        public int QuizId { get; set; }

        public Guid SubmissionToken { get; set; }

        public Dictionary<int, int?> SelectedOptions { get; set; } = new();

        public Dictionary<int, string?> WrittenAnswers { get; set; } = new();
    }
}