namespace AdaptiveLearningSystem.Services.Dtos
{
    public class AdaptiveLearningAnalysis
    {
        public int AttemptCount { get; set; }
        public int CorrectAnswerCount { get; set; }
        public int WrongAnswerCount { get; set; }
        public decimal AverageScore { get; set; }
        public string RecommendedDifficulty { get; set; } = "Easy";
        public List<string> WeakTopics { get; set; } = new();
        public List<string> StrongTopics { get; set; } = new();
        public string Recommendation { get; set; } = string.Empty;
    }
}
