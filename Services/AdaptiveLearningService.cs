using AdaptiveLearningSystem.Data;
using AdaptiveLearningSystem.Services.Dtos;
using Microsoft.EntityFrameworkCore;

namespace AdaptiveLearningSystem.Services
{
    public class AdaptiveLearningService : IAdaptiveLearningService
    {
        private readonly ApplicationDbContext _context;

        public AdaptiveLearningService(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<AdaptiveLearningAnalysis> AnalyzeStudentAsync(
            int studentId,
            CancellationToken cancellationToken = default)
        {
            var scores = await _context.QuizAttempts
                .AsNoTracking()
                .Where(attempt =>
                    attempt.StudentId == studentId &&
                    attempt.Quiz != null &&
                    attempt.Quiz.PdfDocument != null &&
                    attempt.Quiz.PdfDocument.UploadedById == studentId)
                .Select(attempt => attempt.Percentage)
                .ToListAsync(cancellationToken);

            var answerHistory = await _context.StudentAnswers
                .AsNoTracking()
                .Where(answer =>
                    answer.Attempt!.StudentId == studentId &&
                    answer.Attempt.Quiz != null &&
                    answer.Attempt.Quiz.PdfDocument != null &&
                    answer.Attempt.Quiz.PdfDocument.UploadedById == studentId)
                .Select(answer => new
                {
                    Topic = answer.Question!.Topic,
                    answer.IsCorrect
                })
                .ToListAsync(cancellationToken);

            var averageScore = scores.Count == 0 ? 0 : Math.Round(scores.Average(), 2);
            var topicPerformance = answerHistory
                .Where(answer => !string.IsNullOrWhiteSpace(answer.Topic))
                .GroupBy(answer => answer.Topic!.Trim(), StringComparer.OrdinalIgnoreCase)
                .Select(group => new
                {
                    Topic = group.Key,
                    Accuracy = group.Count() == 0
                        ? 0
                        : (decimal)group.Count(answer => answer.IsCorrect) / group.Count() * 100
                })
                .ToList();

            var weakTopics = topicPerformance
                .Where(item => item.Accuracy < 50)
                .OrderBy(item => item.Accuracy)
                .Select(item => item.Topic)
                .ToList();
            var strongTopics = topicPerformance
                .Where(item => item.Accuracy >= 70)
                .OrderByDescending(item => item.Accuracy)
                .Select(item => item.Topic)
                .ToList();
            var recommendedDifficulty = GetRecommendedDifficulty(averageScore);

            return new AdaptiveLearningAnalysis
            {
                AttemptCount = scores.Count,
                CorrectAnswerCount = answerHistory.Count(answer => answer.IsCorrect),
                WrongAnswerCount = answerHistory.Count(answer => !answer.IsCorrect),
                AverageScore = averageScore,
                RecommendedDifficulty = recommendedDifficulty,
                WeakTopics = weakTopics,
                StrongTopics = strongTopics,
                Recommendation = BuildRecommendation(recommendedDifficulty, weakTopics, strongTopics, scores.Count)
            };
        }

        private static string GetRecommendedDifficulty(decimal averageScore)
        {
            return averageScore switch
            {
                < 50 => "Easy",
                <= 80 => "Medium",
                _ => "Hard"
            };
        }

        private static string BuildRecommendation(
            string difficulty,
            IReadOnlyCollection<string> weakTopics,
            IReadOnlyCollection<string> strongTopics,
            int attemptCount)
        {
            if (attemptCount == 0)
            {
                return "Start with an Easy quiz so the system can establish your learning level.";
            }

            var parts = new List<string>
            {
                $"Continue with {difficulty} questions based on your average score."
            };
            if (weakTopics.Count > 0)
            {
                parts.Add($"Review these weak topics: {string.Join(", ", weakTopics)}.");
            }
            if (strongTopics.Count > 0)
            {
                parts.Add($"Your strong topics are: {string.Join(", ", strongTopics)}.");
            }
            if (weakTopics.Count == 0)
            {
                parts.Add("No weak topic has been identified yet; continue practicing to build more evidence.");
            }

            return string.Join(" ", parts);
        }
    }
}
