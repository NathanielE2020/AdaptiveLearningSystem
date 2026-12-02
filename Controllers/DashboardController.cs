using System.Globalization;
using System.Security.Claims;
using AdaptiveLearningSystem.Core;
using AdaptiveLearningSystem.Data;
using AdaptiveLearningSystem.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AdaptiveLearningSystem.Controllers
{
    [Authorize]
    public sealed class DashboardController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<DashboardController> _logger;

        public DashboardController(ApplicationDbContext context, ILogger<DashboardController> logger)
        {
            _context = context;
            _logger = logger;
        }

        public async Task<IActionResult> Index(CancellationToken cancellationToken)
        {
            var isAdmin = User.IsInRole(ApplicationRoles.Admin);
            _logger.LogInformation(
                "{DashboardType} dashboard opened by UserId={UserId}",
                isAdmin ? "Admin" : "Student",
                User.FindFirstValue(ClaimTypes.NameIdentifier));

            if (isAdmin)
            {
                return View(new DashboardViewModel
                {
                    IsAdmin = true,
                    DisplayName = User.Identity?.Name ?? "Administrator",
                    Admin = await BuildAdminDashboardAsync(cancellationToken)
                });
            }

            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var studentId))
            {
                _logger.LogWarning("Dashboard request has an invalid user identifier claim.");
                return Challenge();
            }

            return View(new DashboardViewModel
            {
                DisplayName = User.Identity?.Name ?? "Student",
                Student = await BuildStudentDashboardAsync(studentId, cancellationToken)
            });
        }

        private async Task<StudentDashboardViewModel> BuildStudentDashboardAsync(
            int studentId,
            CancellationToken cancellationToken)
        {
            var eligibleAttempts = _context.QuizAttempts
                .AsNoTracking()
                .Where(attempt =>
                    attempt.StudentId == studentId &&
                    attempt.Quiz != null &&
                    attempt.Quiz.PdfDocument != null &&
                    attempt.Quiz.PdfDocument.UploadedById == studentId);

            var completedQuizCount = await eligibleAttempts.CountAsync(cancellationToken);
            var averageScore = await eligibleAttempts
                .Select(attempt => (decimal?)attempt.Percentage)
                .AverageAsync(cancellationToken);

            var recentScoreHistory = await eligibleAttempts
                .OrderByDescending(attempt => attempt.SubmittedAt)
                .Take(10)
                .Select(attempt => new { attempt.SubmittedAt, attempt.Percentage })
                .ToListAsync(cancellationToken);

            var topicStatistics = await _context.StudentAnswers
                .AsNoTracking()
                .Where(answer =>
                    answer.Attempt != null &&
                    answer.Attempt.StudentId == studentId &&
                    answer.Attempt.Quiz != null &&
                    answer.Attempt.Quiz.PdfDocument != null &&
                    answer.Attempt.Quiz.PdfDocument.UploadedById == studentId)
                .GroupBy(answer => answer.Question != null && answer.Question.TopicEntity != null
                    ? answer.Question.TopicEntity.Name
                    : answer.Question != null && answer.Question.Topic != null
                        ? answer.Question.Topic
                        : "General")
                .Select(group => new
                {
                    Topic = group.Key,
                    Total = group.Count(),
                    Correct = group.Count(answer => answer.IsCorrect)
                })
                .ToListAsync(cancellationToken);

            var weakTopics = topicStatistics
                .GroupBy(topic => topic.Topic, StringComparer.OrdinalIgnoreCase)
                .Select(group =>
                {
                    var correct = group.Sum(topic => topic.Correct);
                    var total = group.Sum(topic => topic.Total);
                    return new DashboardTopicMetric
                    {
                        Topic = group.Key,
                        CorrectAnswers = correct,
                        WrongAnswers = total - correct,
                        Accuracy = total == 0 ? 0 : Math.Round(correct * 100m / total, 2)
                    };
                })
                .Where(topic => topic.Accuracy < 50)
                .OrderBy(topic => topic.Accuracy)
                .ThenBy(topic => topic.Topic)
                .Take(5)
                .ToList();

            var overallProgress = await _context.UserProgressRecords
                .AsNoTracking()
                .Where(progress => progress.UserId == studentId)
                .Select(progress => (decimal?)progress.CompletionPercentage)
                .AverageAsync(cancellationToken);

            recentScoreHistory.Reverse();

            return new StudentDashboardViewModel
            {
                AverageScore = Math.Round(averageScore ?? 0, 2),
                CompletedQuizCount = completedQuizCount,
                OverallProgress = Math.Round(overallProgress ?? 0, 2),
                RecentPdfs = await _context.PdfDocuments
                    .AsNoTracking()
                    .Where(pdf => pdf.UploadedById == studentId)
                    .OrderByDescending(pdf => pdf.UploadedAt)
                    .Take(5)
                    .Select(pdf => new AdaptiveLearningSystem.Models.PdfDocument
                    {
                        Id = pdf.Id,
                        Title = pdf.Title,
                        Course = pdf.Course,
                        UploadedAt = pdf.UploadedAt
                    })
                    .ToListAsync(cancellationToken),
                RecentQuizScores = await _context.QuizAttempts
                    .AsNoTracking()
                    .Include(attempt => attempt.Quiz)
                    .Where(attempt =>
                        attempt.StudentId == studentId &&
                        attempt.Quiz != null &&
                        attempt.Quiz.PdfDocument != null &&
                        attempt.Quiz.PdfDocument.UploadedById == studentId)
                    .OrderByDescending(attempt => attempt.SubmittedAt)
                    .Take(5)
                    .ToListAsync(cancellationToken),
                WeakTopics = weakTopics,
                GeneratedVideos = await _context.VideoLessons
                    .AsNoTracking()
                    .Include(video => video.Topic)
                    .Where(video =>
                        video.IsPublished &&
                        video.CreatedById == studentId)
                    .OrderByDescending(video => video.CreatedAt)
                    .Take(5)
                    .ToListAsync(cancellationToken),
                ProgressChart = recentScoreHistory
                    .Select((item, index) => new DashboardChartPoint
                    {
                        Label = item.SubmittedAt.ToLocalTime().ToString("dd MMM", CultureInfo.InvariantCulture),
                        Value = item.Percentage
                    })
                    .ToList()
            };
        }

        private async Task<AdminDashboardViewModel> BuildAdminDashboardAsync(
            CancellationToken cancellationToken)
        {
            var averageScore = await _context.QuizAttempts
                .AsNoTracking()
                .Select(attempt => (decimal?)attempt.Percentage)
                .AverageAsync(cancellationToken);

            var roleCounts = await _context.Users
                .AsNoTracking()
                .GroupBy(user => user.Role)
                .Select(group => new { Role = group.Key, Count = group.Count() })
                .OrderBy(group => group.Role)
                .ToListAsync(cancellationToken);

            var currentMonthStart = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1);
            var monthStarts = Enumerable.Range(0, 6)
                .Select(offset => currentMonthStart.AddMonths(offset - 5))
                .ToList();

            var monthlyScoreRows = await _context.QuizAttempts
                .AsNoTracking()
                .Where(attempt =>
                    attempt.SubmittedAt >= monthStarts[0] &&
                    attempt.SubmittedAt < currentMonthStart.AddMonths(1))
                .GroupBy(attempt => new { attempt.SubmittedAt.Year, attempt.SubmittedAt.Month })
                .Select(group => new
            {
                    group.Key.Year,
                    group.Key.Month,
                    Average = group.Average(attempt => attempt.Percentage)
                })
                .ToListAsync(cancellationToken);

            var monthlyScoreLookup = monthlyScoreRows.ToDictionary(
                row => (row.Year, row.Month),
                row => row.Average);
            var monthlyScores = monthStarts.Select(month =>
            {
                return new DashboardChartPoint
                {
                    Label = month.ToString("MMM yyyy", CultureInfo.InvariantCulture),
                    Value = monthlyScoreLookup.TryGetValue((month.Year, month.Month), out var average)
                        ? Math.Round(average, 2)
                        : 0
                };
            }).ToList();

            var pdfCount = await _context.PdfDocuments.CountAsync(cancellationToken);
            var videoCount = await _context.VideoLessons.CountAsync(cancellationToken);
            var quizCount = await _context.Quizzes.CountAsync(cancellationToken);

            return new AdminDashboardViewModel
            {
                UserCount = roleCounts.Sum(group => group.Count),
                PdfCount = pdfCount,
                VideoCount = videoCount,
                AverageScore = Math.Round(averageScore ?? 0, 2),
                RecentUsers = await _context.Users
                    .AsNoTracking()
                    .OrderByDescending(user => user.CreatedAt)
                    .Take(6)
                    .Select(user => new AdaptiveLearningSystem.Models.UserProfile
                    {
                        FullName = user.FullName,
                        Email = user.Email,
                        Role = user.Role,
                        CreatedAt = user.CreatedAt
                    })
                    .ToListAsync(cancellationToken),
                UserRoleChart = roleCounts.Select(group => new DashboardChartPoint
                {
                    Label = group.Role,
                    Value = group.Count
                }).ToList(),
                AverageScoreChart = monthlyScores,
                ContentChart = new List<DashboardChartPoint>
                {
                    new() { Label = "PDFs", Value = pdfCount },
                    new() { Label = "Quizzes", Value = quizCount },
                    new() { Label = "Videos", Value = videoCount }
                }
            };
        }
    }
}
