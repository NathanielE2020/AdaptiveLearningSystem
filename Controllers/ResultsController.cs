using System.Security.Claims;
using AdaptiveLearningSystem.Core;
using AdaptiveLearningSystem.Data;
using AdaptiveLearningSystem.Models;
using AdaptiveLearningSystem.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AdaptiveLearningSystem.Controllers
{
    [Authorize]
    public class ResultsController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<ResultsController> _logger;

        public ResultsController(ApplicationDbContext context, ILogger<ResultsController> logger)
        {
            _context = context;
            _logger = logger;
        }

        public async Task<IActionResult> Index(CancellationToken cancellationToken)
        {
            var attemptsQuery = _context.QuizAttempts.AsNoTracking().AsQueryable();

            if (!User.IsInRole(ApplicationRoles.Admin))
            {
                var userId = CurrentUserId();
                attemptsQuery = attemptsQuery.Where(attempt =>
                    attempt.StudentId == userId &&
                    attempt.Quiz != null &&
                    attempt.Quiz.PdfDocument != null &&
                    attempt.Quiz.PdfDocument.UploadedById == userId);
            }

            var attempts = await attemptsQuery
                .OrderByDescending(attempt => attempt.SubmittedAt)
                .Take(100)
                .Select(attempt => new QuizAttempt
                {
                    Id = attempt.Id,
                    QuizId = attempt.QuizId,
                    StudentId = attempt.StudentId,
                    Score = attempt.Score,
                    TotalMarks = attempt.TotalMarks,
                    Percentage = attempt.Percentage,
                    CorrectAnswers = attempt.CorrectAnswers,
                    WrongAnswers = attempt.WrongAnswers,
                    PerformanceLevel = attempt.PerformanceLevel,
                    SubmittedAt = attempt.SubmittedAt,
                    Quiz = attempt.Quiz == null ? null : new Quiz
                    {
                        Id = attempt.Quiz.Id,
                        Title = attempt.Quiz.Title
                    },
                    Student = attempt.Student == null ? null : new UserProfile
                    {
                        FullName = attempt.Student.FullName
                    },
                    Result = attempt.Result == null ? null : new Result
                    {
                        AverageScore = attempt.Result.AverageScore,
                        RecommendedDifficulty = attempt.Result.RecommendedDifficulty
                    }
                })
                .ToListAsync(cancellationToken);

            return View(attempts);
        }

        public async Task<IActionResult> Details(int id, CancellationToken cancellationToken)
        {
            var query = _context.QuizAttempts
                .AsNoTracking()
                .Where(item => item.Id == id);

            if (!User.IsInRole(ApplicationRoles.Admin))
            {
                var userId = CurrentUserId();
                query = query.Where(item =>
                    item.StudentId == userId &&
                    item.Quiz != null &&
                    item.Quiz.PdfDocument != null &&
                    item.Quiz.PdfDocument.UploadedById == userId);
            }

            var attempt = await query
                .Include(item => item.Quiz)
                .Include(item => item.Result)
                .Include(item => item.StudentAnswers)
                    .ThenInclude(answer => answer.Question)
                .Include(item => item.StudentAnswers)
                    .ThenInclude(answer => answer.SelectedAnswerOption)
                .FirstOrDefaultAsync(cancellationToken);

            if (attempt == null)
            {
                if (!User.IsInRole(ApplicationRoles.Admin) &&
                    await _context.QuizAttempts.AnyAsync(item => item.Id == id, cancellationToken))
                {
                    _logger.LogWarning(
                        "Unauthorized result access blocked. AttemptId={AttemptId}, UserId={UserId}",
                        id,
                        CurrentUserId());
                    return Forbid();
                }

                return NotFound();
            }

            return View(new QuizResultViewModel
            {
                Attempt = attempt,
                Recommendation = attempt.Result?.Recommendation ??
                    BuildFallbackRecommendation(attempt.Percentage)
            });
        }

        private static string BuildFallbackRecommendation(decimal percentage)
        {
            var difficulty = percentage < 50 ? "Easy" : percentage <= 80 ? "Medium" : "Hard";
            return $"Your attempt was saved. Adaptive analysis is temporarily unavailable. Continue with {difficulty} questions and review the answers marked incorrect below.";
        }

        private int CurrentUserId()
        {
            return int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "0");
        }
    }
}
