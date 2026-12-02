namespace AdaptiveLearningSystem.ViewModels
{
    public sealed class QuizIndexViewModel
    {
        public List<QuizIndexItemViewModel> Quizzes { get; init; } = new();
        public decimal AverageScore { get; init; }
        public string? RecommendedDifficulty { get; init; }
    }

    public sealed class QuizIndexItemViewModel
    {
        public int Id { get; init; }
        public string Title { get; init; } = string.Empty;
        public string Difficulty { get; init; } = string.Empty;
        public string PdfTitle { get; init; } = string.Empty;
        public int QuestionCount { get; init; }
        public int AttemptCount { get; init; }
    }

    public sealed class QuizDetailsViewModel
    {
        public Models.Quiz Quiz { get; init; } = new();
        public int AttemptCount { get; init; }
    }
}
