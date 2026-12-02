using AdaptiveLearningSystem.Models;

namespace AdaptiveLearningSystem.ViewModels
{
    public sealed class DashboardViewModel
    {
        public bool IsAdmin { get; init; }
        public string DisplayName { get; init; } = string.Empty;
        public StudentDashboardViewModel? Student { get; init; }
        public AdminDashboardViewModel? Admin { get; init; }
    }

    public sealed class StudentDashboardViewModel
    {
        public decimal AverageScore { get; init; }
        public int CompletedQuizCount { get; init; }
        public decimal OverallProgress { get; init; }
        public List<PdfDocument> RecentPdfs { get; init; } = new();
        public List<QuizAttempt> RecentQuizScores { get; init; } = new();
        public List<DashboardTopicMetric> WeakTopics { get; init; } = new();
        public List<VideoLesson> GeneratedVideos { get; init; } = new();
        public List<DashboardChartPoint> ProgressChart { get; init; } = new();
    }

    public sealed class AdminDashboardViewModel
    {
        public int UserCount { get; init; }
        public int PdfCount { get; init; }
        public int VideoCount { get; init; }
        public decimal AverageScore { get; init; }
        public List<UserProfile> RecentUsers { get; init; } = new();
        public List<DashboardChartPoint> UserRoleChart { get; init; } = new();
        public List<DashboardChartPoint> AverageScoreChart { get; init; } = new();
        public List<DashboardChartPoint> ContentChart { get; init; } = new();
    }

    public sealed class DashboardTopicMetric
    {
        public string Topic { get; init; } = "General";
        public int CorrectAnswers { get; init; }
        public int WrongAnswers { get; init; }
        public decimal Accuracy { get; init; }
    }

    public sealed class DashboardChartPoint
    {
        public string Label { get; init; } = string.Empty;
        public decimal Value { get; init; }
    }
}
