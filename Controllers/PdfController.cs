using System.Security.Claims;
using System.Text.Json;
using AdaptiveLearningSystem.Core;
using AdaptiveLearningSystem.Data;
using AdaptiveLearningSystem.Models;
using AdaptiveLearningSystem.Services;
using AdaptiveLearningSystem.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace AdaptiveLearningSystem.Controllers
{
    [Authorize]
    public class PdfController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly IAiService _aiService;
        private readonly IPdfProcessingQueue _pdfProcessingQueue;
        private readonly ILogger<PdfController> _logger;

        public PdfController(
            ApplicationDbContext context,
            IAiService aiService,
            IPdfProcessingQueue pdfProcessingQueue,
            ILogger<PdfController> logger)
        {
            _context = context;
            _aiService = aiService;
            _pdfProcessingQueue = pdfProcessingQueue;
            _logger = logger;
        }


        public async Task<IActionResult> Index(CancellationToken cancellationToken)
        {
            var pdfsQuery = _context.PdfDocuments
                .AsNoTracking();

            if (!User.IsInRole(ApplicationRoles.Admin))
            {
                var userId = CurrentUserId();
                pdfsQuery = pdfsQuery.Where(pdf => pdf.UploadedById == userId);
            }

            var pdfs = await pdfsQuery
                .OrderByDescending(pdf => pdf.UploadedAt)
                .Take(100)
                .Select(pdf => new PdfDocument
                {
                    Id = pdf.Id,
                    Title = pdf.Title,
                    Course = pdf.Course,
                    FileName = pdf.FileName,
                    Status = pdf.Status,
                    UploadedById = pdf.UploadedById,
                    UploadedAt = pdf.UploadedAt,
                    UploadedBy = pdf.UploadedBy == null
                        ? null
                        : new UserProfile { FullName = pdf.UploadedBy.FullName }
                })
                .ToListAsync(cancellationToken);

            return View(pdfs);
        }

        public async Task<IActionResult> Details(int id, CancellationToken cancellationToken)
        {
            var pdf = await _context.PdfDocuments
                .AsNoTracking()
                .Where(item => item.Id == id)
                .Select(item => new PdfDocument
                {
                    Id = item.Id,
                    Title = item.Title,
                    Course = item.Course,
                    Description = item.Description,
                    FileName = item.FileName,
                    ContentType = item.ContentType,
                    ExtractedText = item.ExtractedText,
                    Status = item.Status,
                    UploadedAt = item.UploadedAt,
                    UploadedById = item.UploadedById,
                    Quizzes = item.Quizzes
                        .OrderByDescending(quiz => quiz.CreatedAt)
                        .Select(quiz => new Quiz
                        {
                            Id = quiz.Id,
                            Title = quiz.Title,
                            CreatedAt = quiz.CreatedAt
                        })
                        .ToList()
                })
                .AsSplitQuery()
                .FirstOrDefaultAsync(cancellationToken);

            if (pdf == null)
            {
                return NotFound();
            }

            if (!CanAccess(pdf))
            {
                return Forbid();
            }

            ViewData["VideoCount"] = await _context.VideoLessons
                .CountAsync(video => video.PdfDocumentId == pdf.Id, cancellationToken);

            return View(pdf);
        }

        [HttpGet]
        [Authorize(Roles = ApplicationRoles.Student)]
        public IActionResult Upload()
        {
            return View(new PdfUploadViewModel());
        }

        [HttpPost]
        [Authorize(Roles = ApplicationRoles.Student)]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Upload(PdfUploadViewModel model, CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var file = model.PdfFile!;
            await using var memoryStream = new MemoryStream();
            await file.CopyToAsync(memoryStream, cancellationToken);

            var pdf = new PdfDocument
            {
                Title = model.Title.Trim(),
                Course = model.Course.Trim(),
                Description = string.IsNullOrWhiteSpace(model.Description) ? null : model.Description.Trim(),
                FileName = NormalizeFileName(file.FileName),
                ContentType = NormalizeContentType(file.ContentType),
                FileData = memoryStream.ToArray(),
                Status = PdfStatuses.Uploaded,
                UploadedAt = DateTime.UtcNow,
                UploadedById = CurrentUserId()
            };

            _context.PdfDocuments.Add(pdf);
            await _context.SaveChangesAsync(cancellationToken);

            if (!_pdfProcessingQueue.Enqueue(pdf.Id))
            {
                _logger.LogWarning(
                    "PDF was saved but could not be placed on the processing queue; recovery scan will retry. PdfId={PdfId}, UserId={UserId}",
                    pdf.Id,
                    pdf.UploadedById);
            }

            _logger.LogInformation("PDF uploaded and queued for processing. PdfId={PdfId}, UserId={UserId}", pdf.Id, pdf.UploadedById);
            TempData["Message"] = "Study material uploaded. Text extraction is running in the background; refresh this page in a moment.";

            return RedirectToAction(nameof(Details), new { id = pdf.Id });
        }

        public async Task<IActionResult> Download(int id, CancellationToken cancellationToken)
        {
            var pdf = await _context.PdfDocuments
                .AsNoTracking()
                .Where(item => item.Id == id)
                .Select(item => new PdfDocument
                {
                    Id = item.Id,
                    FileName = item.FileName,
                    ContentType = item.ContentType,
                    FileData = item.FileData,
                    UploadedById = item.UploadedById
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (pdf == null)
            {
                return NotFound();
            }

            if (!CanAccess(pdf))
            {
                return Forbid();
            }

            return File(pdf.FileData, pdf.ContentType, pdf.FileName);
        }

        [HttpGet]
        public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
        {
            var pdf = await _context.PdfDocuments
                .AsNoTracking()
                .Where(item => item.Id == id)
                .Select(item => new PdfDeleteViewModel
                {
                    Id = item.Id,
                    Title = item.Title,
                    Course = item.Course,
                    UploadedById = item.UploadedById,
                    QuizCount = item.Quizzes.Count,
                    VideoCount = item.VideoLessons.Count
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (pdf == null)
            {
                return NotFound();
            }

            return User.IsInRole(ApplicationRoles.Admin) || pdf.UploadedById == CurrentUserId()
                ? View(pdf)
                : Forbid();
        }

        [HttpPost, ActionName(nameof(Delete))]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id, CancellationToken cancellationToken)
        {
            var pdf = await _context.PdfDocuments
                .AsNoTracking()
                .Where(item => item.Id == id)
                .Select(item => new PdfDocument
                {
                    Id = item.Id,
                    Title = item.Title,
                    Course = item.Course,
                    UploadedById = item.UploadedById
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (pdf == null)
            {
                return NotFound();
            }

            if (!CanManage(pdf))
            {
                return Forbid();
            }

            var hasLinkedRecords = await _context.Quizzes
                .AnyAsync(quiz => quiz.PdfDocumentId == pdf.Id, cancellationToken) ||
                await _context.VideoLessons
                    .AnyAsync(video => video.PdfDocumentId == pdf.Id, cancellationToken);
            if (hasLinkedRecords)
            {
                TempData["Error"] = "This PDF cannot be deleted because learning records are linked to it. An administrator may use the policy-removal workflow when the material violates policy.";
                return RedirectToAction(nameof(Details), new { id });
            }

            await _context.PdfDocuments
                .Where(item => item.Id == pdf.Id)
                .ExecuteDeleteAsync(cancellationToken);
            _logger.LogInformation("Academic PDF deleted. PdfId={PdfId}, FileName={FileName}, UserId={UserId}", pdf.Id, pdf.FileName, CurrentUserId());
            TempData["Message"] = "Academic PDF deleted successfully.";
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        [Authorize(Roles = ApplicationRoles.Admin)]
        public async Task<IActionResult> RemoveProhibited(int id, CancellationToken cancellationToken)
        {
            var model = await BuildProhibitedRemovalModelAsync(id, cancellationToken);
            return model == null ? NotFound() : View(model);
        }

        [HttpPost]
        [Authorize(Roles = ApplicationRoles.Admin)]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RemoveProhibited(
            ProhibitedContentRemovalViewModel model,
            CancellationToken cancellationToken)
        {
            var current = await BuildProhibitedRemovalModelAsync(model.PdfDocumentId, cancellationToken);
            if (current == null)
            {
                return NotFound();
            }

            var reason = model.Reason?.Trim() ?? string.Empty;
            if (reason.Length < 10)
            {
                ModelState.AddModelError(
                    nameof(model.Reason),
                    "Enter at least 10 meaningful characters describing the policy violation.");
            }

            if (!ModelState.IsValid)
            {
                current.Reason = model.Reason ?? string.Empty;
                return View(current);
            }

            var pdfId = current.PdfDocumentId;
            var adminId = CurrentUserId();
            var videoMedia = await _context.VideoLessons
                .AsNoTracking()
                .Where(video => video.PdfDocumentId == pdfId)
                .Select(video => new { video.Id, video.VideoUrl })
                .ToListAsync(cancellationToken);

            try
            {
                var strategy = _context.Database.CreateExecutionStrategy();
                await strategy.ExecuteInTransactionAsync(
                    async token =>
                    {
                        _context.ChangeTracker.Clear();
                        var quizIds = await _context.Quizzes
                            .Where(quiz => quiz.PdfDocumentId == pdfId)
                            .Select(quiz => quiz.Id)
                            .ToListAsync(token);
                        var questionIds = await _context.Questions
                            .Where(question => quizIds.Contains(question.QuizId))
                            .Select(question => question.Id)
                            .ToListAsync(token);
                        var optionIds = await _context.AnswerOptions
                            .Where(option => questionIds.Contains(option.QuestionId))
                            .Select(option => option.Id)
                            .ToListAsync(token);
                        var attemptIds = await _context.QuizAttempts
                            .Where(attempt => quizIds.Contains(attempt.QuizId))
                            .Select(attempt => attempt.Id)
                            .ToListAsync(token);
                        var videoIds = videoMedia.Select(video => video.Id).ToList();

                        await _context.StudentAnswers
                            .Where(answer =>
                                attemptIds.Contains(answer.QuizAttemptId) ||
                                questionIds.Contains(answer.QuestionId) ||
                                (answer.SelectedAnswerOptionId.HasValue &&
                                 optionIds.Contains(answer.SelectedAnswerOptionId.Value)))
                            .ExecuteDeleteAsync(token);
                        await _context.Results
                            .Where(result => attemptIds.Contains(result.QuizAttemptId))
                            .ExecuteDeleteAsync(token);
                        await _context.QuizAttempts
                            .Where(attempt => attemptIds.Contains(attempt.Id))
                            .ExecuteDeleteAsync(token);
                        await _context.AnswerOptions
                            .Where(option => optionIds.Contains(option.Id))
                            .ExecuteDeleteAsync(token);
                        await _context.Questions
                            .Where(question => questionIds.Contains(question.Id))
                            .ExecuteDeleteAsync(token);
                        await _context.Quizzes
                            .Where(quiz => quizIds.Contains(quiz.Id))
                            .ExecuteDeleteAsync(token);
                        await _context.UserProgressRecords
                            .Where(progress =>
                                progress.VideoLessonId.HasValue &&
                                videoIds.Contains(progress.VideoLessonId.Value))
                            .ExecuteDeleteAsync(token);
                        await _context.VideoLessons
                            .Where(video => videoIds.Contains(video.Id))
                            .ExecuteDeleteAsync(token);
                        await _context.PdfDocuments
                            .Where(pdf => pdf.Id == pdfId)
                            .ExecuteDeleteAsync(token);

                        var ownerMessage =
                            $"Your study material '{current.Title}' was removed by an administrator because it violated policy. Reason: {reason}";
                        _context.UserNotifications.Add(new UserNotification
                        {
                            UserId = current.UploadedById,
                            Title = "Study material removed",
                            Message = ownerMessage[..Math.Min(ownerMessage.Length, 2000)],
                            Category = "Policy",
                            IsRead = false,
                            CreatedAt = DateTime.UtcNow
                        });

                        var auditDetails =
                            $"Removed prohibited material '{current.Title}' ({current.FileName}) uploaded by {current.UploadedBy}. " +
                            $"Reason: {reason} Removed {current.QuizCount} quiz(es), {current.AttemptCount} attempt(s), and {current.VideoCount} video(s).";
                        _context.ActivityLogs.Add(new ActivityLog
                        {
                            UserId = adminId,
                            Action = "Remove prohibited content",
                            EntityName = nameof(PdfDocument),
                            EntityId = pdfId.ToString(),
                            Details = auditDetails[..Math.Min(auditDetails.Length, 2000)],
                            IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
                            CreatedAt = DateTime.UtcNow
                        });
                        await _context.SaveChangesAsync(token);
                    },
                    async token => !await _context.PdfDocuments
                        .AnyAsync(pdf => pdf.Id == pdfId, token),
                    cancellationToken: cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Prohibited-content removal failed. PdfId={PdfId}, AdminId={AdminId}",
                    pdfId,
                    adminId);
                TempData["Error"] = "The material was not removed. No partial database removal was committed.";
                return RedirectToAction(nameof(Details), new { id = pdfId });
            }

            foreach (var media in videoMedia)
            {
                var mediaFileName = GetMediaFileName(media.VideoUrl);
                if (mediaFileName == null)
                {
                    continue;
                }

                try
                {
                    await _aiService.DeleteVideoAsync(mediaFileName, CancellationToken.None);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(
                        ex,
                        "Prohibited video record was removed but media cleanup failed. VideoId={VideoId}, FileName={FileName}",
                        media.Id,
                        mediaFileName);
                }
            }

            _logger.LogWarning(
                "Administrator removed prohibited material and linked records. PdfId={PdfId}, AdminId={AdminId}, Reason={Reason}",
                pdfId,
                adminId,
                reason);
            TempData["Message"] = "The prohibited material and its linked learning records were removed.";
            return RedirectToAction(nameof(Index));
        }

        private async Task<ProhibitedContentRemovalViewModel?> BuildProhibitedRemovalModelAsync(
            int id,
            CancellationToken cancellationToken)
        {
            return await _context.PdfDocuments
                .AsNoTracking()
                .Where(pdf => pdf.Id == id)
                .Select(pdf => new ProhibitedContentRemovalViewModel
                {
                    PdfDocumentId = pdf.Id,
                    Title = pdf.Title,
                    Course = pdf.Course,
                    FileName = pdf.FileName,
                    UploadedBy = pdf.UploadedBy == null ? "Unknown user" : pdf.UploadedBy.FullName,
                    UploadedById = pdf.UploadedById,
                    QuizCount = pdf.Quizzes.Count,
                    VideoCount = pdf.VideoLessons.Count,
                    AttemptCount = pdf.Quizzes.SelectMany(quiz => quiz.Attempts).Count()
                })
                .FirstOrDefaultAsync(cancellationToken);
        }

        private int CurrentUserId()
        {
            return int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "0");
        }

        private bool CanAccess(PdfDocument pdf)
        {
            return User.IsInRole(ApplicationRoles.Admin) ||
                   pdf.UploadedById == CurrentUserId();
        }

        private bool CanManage(PdfDocument pdf)
        {
            return User.IsInRole(ApplicationRoles.Admin) ||
                   pdf.UploadedById == CurrentUserId();
        }

        private static string NormalizeFileName(string fileName)
        {
            var safeFileName = new string(Path.GetFileName(fileName)
                .Where(character => !char.IsControl(character))
                .ToArray()).Trim();
            if (string.IsNullOrWhiteSpace(safeFileName))
            {
                return "uploaded.pdf";
            }

            if (safeFileName.Length <= 255)
            {
                return safeFileName;
            }

            var extension = Path.GetExtension(safeFileName);
            if (string.IsNullOrWhiteSpace(extension) || extension.Length > 20)
            {
                extension = ".pdf";
            }

            var nameWithoutExtension = Path.GetFileNameWithoutExtension(safeFileName);
            var maxNameLength = Math.Max(1, 255 - extension.Length);
            return $"{nameWithoutExtension[..Math.Min(nameWithoutExtension.Length, maxNameLength)]}{extension}";
        }

        private static string NormalizeContentType(string? contentType)
        {
            if (string.IsNullOrWhiteSpace(contentType) || contentType.Length > 80)
            {
                return "application/pdf";
            }

            return contentType.Trim();
        }

        private static string? GetMediaFileName(string videoUrl)
        {
            if (!Uri.TryCreate(videoUrl, UriKind.Absolute, out var uri))
            {
                return null;
            }

            var fileName = Path.GetFileName(uri.AbsolutePath);
            return fileName.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase)
                ? fileName
                : null;
        }
    }
}
