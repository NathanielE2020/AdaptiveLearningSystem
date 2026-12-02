using AdaptiveLearningSystem.Models;

namespace AdaptiveLearningSystem.ViewModels
{
    public class QuizResultViewModel
    {
        public QuizAttempt Attempt { get; set; } = new();
        public string Recommendation { get; set; } = string.Empty;

        public decimal AverageScore => Attempt.Result?.AverageScore ?? Attempt.Percentage;

        public string RecommendedDifficulty => Attempt.Result?.RecommendedDifficulty ??
            (Attempt.Percentage < 50 ? "Easy" : Attempt.Percentage <= 80 ? "Medium" : "Hard");

        public IReadOnlyList<string> WeakTopics => SplitTopics(Attempt.Result?.WeakTopics);

        public IReadOnlyList<string> StrongTopics => SplitTopics(Attempt.Result?.StrongTopics);

        private static IReadOnlyList<string> SplitTopics(string? topics) =>
            (topics ?? string.Empty)
                .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    }
}
