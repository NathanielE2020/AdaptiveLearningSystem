using System.Security.Claims;
using AdaptiveLearningSystem.Core;
using AdaptiveLearningSystem.Data;
using AdaptiveLearningSystem.Models;
using AdaptiveLearningSystem.Services;
using AdaptiveLearningSystem.Services.Dtos;
using AdaptiveLearningSystem.ViewModels;
using Microsoft.Data.SqlClient;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace AdaptiveLearningSystem.Controllers
{
    [Authorize]
    public class QuizController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly IAiService _aiService;
        private readonly IAdaptiveLearningService _adaptiveLearningService;
        private readonly ILogger<QuizController> _logger;

        public QuizController(
            ApplicationDbContext context,
            IAiService aiService,
            IAdaptiveLearningService adaptiveLearningService,
            ILogger<QuizController> logger)
        {
            _context = context;
            _aiService = aiService;
            _adaptiveLearningService = adaptiveLearningService;
            _logger = logger;
        }

        public async Task<IActionResult> Index(CancellationToken cancellationToken)
        {
            var quizzesQuery = _context.Quizzes.AsNoTracking().AsQueryable();
            decimal averageScore = 0;
            string? recommendedDifficulty = null;

            if (!User.IsInRole(ApplicationRoles.Admin))
            {
                var userId = CurrentUserId();
                var analysis = await _adaptiveLearningService.AnalyzeStudentAsync(userId, cancellationToken);
                recommendedDifficulty = analysis.RecommendedDifficulty;
                averageScore = analysis.AverageScore;
                quizzesQuery = quizzesQuery
                    .Where(quiz =>
                        quiz.PdfDocument != null &&
                        quiz.PdfDocument.UploadedById == userId)
                    .OrderBy(quiz => quiz.Difficulty == recommendedDifficulty ? 0 : 1)
                    .ThenByDescending(quiz => quiz.CreatedAt);
            }
            else
            {
                quizzesQuery = quizzesQuery.OrderByDescending(quiz => quiz.CreatedAt);
            }

            var quizzes = await quizzesQuery
                .Take(100)
                .Select(quiz => new QuizIndexItemViewModel
                {
                    Id = quiz.Id,
                    Title = quiz.Title,
                    Difficulty = quiz.Difficulty,
                    PdfTitle = quiz.PdfDocument == null ? "Unknown" : quiz.PdfDocument.Title,
                    QuestionCount = quiz.Questions.Count,
                    AttemptCount = quiz.Attempts.Count
                })
                .ToListAsync(cancellationToken);

            return View(new QuizIndexViewModel
            {
                Quizzes = quizzes,
                AverageScore = averageScore,
                RecommendedDifficulty = recommendedDifficulty
            });
        }

        public async Task<IActionResult> Details(int id, CancellationToken cancellationToken)
        {
            var quizQuery = _context.Quizzes.AsNoTracking().AsQueryable();

            if (!User.IsInRole(ApplicationRoles.Admin))
            {
                var userId = CurrentUserId();
                quizQuery = quizQuery.Where(item =>
                    item.PdfDocument != null &&
                    item.PdfDocument.UploadedById == userId);
            }

            var quiz = await quizQuery
                .Where(item => item.Id == id)
                .Select(item => new Quiz
                {
                    Id = item.Id,
                    Title = item.Title,
                    Difficulty = item.Difficulty,
                    CreatedAt = item.CreatedAt,
                    PdfDocument = item.PdfDocument == null ? null : new PdfDocument
                    {
                        Id = item.PdfDocument.Id,
                        Title = item.PdfDocument.Title,
                        UploadedById = item.PdfDocument.UploadedById
                    },
                    Questions = item.Questions
                        .OrderBy(question => question.Id)
                        .Select(question => new Question
                        {
                            Id = question.Id,
                            QuestionText = question.QuestionText,
                            QuestionType = question.QuestionType,
                            CorrectAnswer = question.CorrectAnswer,
                            Topic = question.Topic,
                            Marks = question.Marks,
                            AnswerOptions = question.AnswerOptions
                                .OrderBy(option => option.Id)
                                .Select(option => new AnswerOption
                                {
                                    Id = option.Id,
                                    OptionText = option.OptionText,
                                    IsCorrect = option.IsCorrect,
                                    QuestionId = option.QuestionId
                                })
                                .ToList()
                        })
                        .ToList()
                })
                .AsSplitQuery()
                .FirstOrDefaultAsync(cancellationToken);

            if (quiz == null)
            {
                return NotFound();
            }

            ViewData["ShowAnswers"] = User.IsInRole(ApplicationRoles.Admin);
            var attemptCount = await _context.QuizAttempts
                .CountAsync(attempt => attempt.QuizId == quiz.Id, cancellationToken);

            return View(new QuizDetailsViewModel
            {
                Quiz = quiz,
                AttemptCount = attemptCount
            });
        }

        [HttpGet]
        [Authorize(Roles = ApplicationRoles.Admin)]
        public async Task<IActionResult> Delete(
            int id,
            CancellationToken cancellationToken)
        {
            var quiz = await _context.Quizzes
                .AsNoTracking()
                .Where(item => item.Id == id)
                .Select(item => new ContentDeletionViewModel
                {
                    ContentId = item.Id,
                    Title = item.Title,
                    OwnerName = item.PdfDocument == null || item.PdfDocument.UploadedBy == null
                        ? "Unknown user"
                        : item.PdfDocument.UploadedBy.FullName,
                    OwnerId = item.PdfDocument == null ? 0 : item.PdfDocument.UploadedById,
                    IsAdminRemoval = true,
                    LinkedRecordCount = item.Attempts.Count
                })
                .FirstOrDefaultAsync(cancellationToken);
            if (quiz == null)
            {
                return NotFound();
            }

            return View(quiz);
        }

        [HttpPost, ActionName(nameof(Delete))]
        [Authorize(Roles = ApplicationRoles.Admin)]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(
            int id,
            ContentDeletionViewModel model,
            CancellationToken cancellationToken)
        {
            var quiz = await _context.Quizzes
                .AsNoTracking()
                .Where(item => item.Id == id)
                .Select(item => new ContentDeletionViewModel
                {
                    ContentId = item.Id,
                    Title = item.Title,
                    OwnerName = item.PdfDocument == null || item.PdfDocument.UploadedBy == null
                        ? "Unknown user"
                        : item.PdfDocument.UploadedBy.FullName,
                    OwnerId = item.PdfDocument == null ? 0 : item.PdfDocument.UploadedById,
                    IsAdminRemoval = true,
                    LinkedRecordCount = item.Attempts.Count
                })
                .FirstOrDefaultAsync(cancellationToken);
            if (quiz == null)
            {
                return NotFound();
            }

            var reason = model.Reason?.Trim() ?? string.Empty;
            if (reason.Length < 10)
            {
                ModelState.AddModelError(
                    nameof(model.Reason),
                    "Enter at least 10 meaningful characters explaining why this quiz is being removed.");
            }

            if (!ModelState.IsValid)
            {
                var deletionModel = quiz;
                deletionModel.Reason = model.Reason;
                return View(nameof(Delete), deletionModel);
            }

            var questionIds = await _context.Questions
                .Where(question => question.QuizId == id)
                .Select(question => question.Id)
                .ToListAsync(cancellationToken);
            var optionIds = await _context.AnswerOptions
                .Where(option => questionIds.Contains(option.QuestionId))
                .Select(option => option.Id)
                .ToListAsync(cancellationToken);
            var attemptIds = await _context.QuizAttempts
                .Where(attempt => attempt.QuizId == id)
                .Select(attempt => attempt.Id)
                .ToListAsync(cancellationToken);
            var ownerId = quiz.OwnerId;

            try
            {
                var strategy = _context.Database.CreateExecutionStrategy();
                await strategy.ExecuteInTransactionAsync(
                    async token =>
                    {
                        _context.ChangeTracker.Clear();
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
                            .Where(item => item.Id == id)
                            .ExecuteDeleteAsync(token);

                        var notificationMessage =
                            $"Your quiz '{quiz.Title}' was removed by an administrator. Reason: {reason}";
                        _context.UserNotifications.Add(new UserNotification
                        {
                            UserId = ownerId,
                            Title = "Quiz removed",
                            Message = notificationMessage[..Math.Min(notificationMessage.Length, 2000)],
                            Category = "Administration",
                            IsRead = false,
                            CreatedAt = DateTime.UtcNow
                        });
                        var auditDetails =
                            $"Removed quiz '{quiz.Title}' owned by {quiz.OwnerName}. " +
                            $"Reason: {reason} Removed {questionIds.Count} question(s) and {attemptIds.Count} attempt(s).";
                        _context.ActivityLogs.Add(new ActivityLog
                        {
                            UserId = CurrentUserId(),
                            Action = "Remove user quiz",
                            EntityName = nameof(Quiz),
                            EntityId = id.ToString(),
                            Details = auditDetails[..Math.Min(auditDetails.Length, 2000)],
                            IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
                            CreatedAt = DateTime.UtcNow
                        });
                        await _context.SaveChangesAsync(token);
                    },
                    async token => !await _context.Quizzes
                        .AnyAsync(item => item.Id == id, token),
                    cancellationToken: cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Administrator quiz removal failed. QuizId={QuizId}, AdminId={AdminId}",
                    id,
                    CurrentUserId());
                TempData["Error"] = "The quiz was not removed. No partial deletion was committed.";
                return RedirectToAction(nameof(Details), new { id });
            }

            _logger.LogInformation(
                "Quiz removed by administrator. QuizId={QuizId}, OwnerId={OwnerId}, AdminId={AdminId}",
                id,
                ownerId,
                CurrentUserId());
            TempData["Message"] = "Quiz removed and its owner notified.";
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        [Authorize(Roles = ApplicationRoles.Student)]
        public async Task<IActionResult> Generate(int? pdfDocumentId, CancellationToken cancellationToken)
        {
            var processedPdfs = await LoadProcessedPdfsAsync(cancellationToken);
            var selectedPdf = pdfDocumentId.HasValue
                ? processedPdfs.FirstOrDefault(pdf => pdf.Id == pdfDocumentId.Value)
                : processedPdfs.FirstOrDefault();

            return View(new QuizGenerateViewModel
            {
                PdfDocumentId = selectedPdf?.Id ?? 0,
                Title = selectedPdf == null ? string.Empty : $"{selectedPdf.Title} Quiz",
                Difficulty = "Medium",
                AvailablePdfs = processedPdfs
            });
        }

        [HttpPost]
        [Authorize(Roles = ApplicationRoles.Student)]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Generate(QuizGenerateViewModel model, CancellationToken cancellationToken)
        {
            var pdfQuery = _context.PdfDocuments
                .AsNoTracking()
                .AsQueryable();

            var userId = CurrentUserId();
            var pdf = await pdfQuery
                .Where(item => item.Id == model.PdfDocumentId &&
                               item.UploadedById == userId &&
                               item.Status == PdfStatuses.Processed)
                .Select(item => new PdfDocument
                {
                    Id = item.Id,
                    ExtractedText = item.ExtractedText
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (pdf == null)
            {
                ModelState.AddModelError(nameof(model.PdfDocumentId), "Select a valid PDF.");
            }
            else if (string.IsNullOrWhiteSpace(pdf.ExtractedText))
            {
                ModelState.AddModelError(nameof(model.PdfDocumentId), "This material is not ready for quiz generation yet.");
            }

            if (!ModelState.IsValid)
            {
                model.AvailablePdfs = await LoadProcessedPdfsAsync(cancellationToken);
                return View(model);
            }

            try
            {
                var generatedQuiz = await _aiService.GenerateQuizAsync(
                    model.Title.Trim(),
                    pdf!.ExtractedText!,
                    model.Difficulty,
                    cancellationToken);

                if (!generatedQuiz.Success ||
                    generatedQuiz.Questions == null ||
                    generatedQuiz.Questions.Count == 0 ||
                    generatedQuiz.Questions.Any(question => !IsValidGeneratedQuestion(question)))
                {
                    ModelState.AddModelError(
                        string.Empty,
                        "The learning service did not return a complete, valid quiz. Try again or use a different study document.");
                    model.AvailablePdfs = await LoadProcessedPdfsAsync(cancellationToken);
                    return View(model);
                }

                var quiz = new Quiz
                {
                    Title = string.IsNullOrWhiteSpace(generatedQuiz.QuizTitle)
                        ? model.Title.Trim()
                        : generatedQuiz.QuizTitle.Trim()[..Math.Min(generatedQuiz.QuizTitle.Trim().Length, 200)],
                    Difficulty = model.Difficulty,
                    PdfDocumentId = pdf.Id
                };
                var generationMethod = generatedQuiz.GenerationMethod ?? "unknown";

                var requestedTopics = generatedQuiz.Questions
                    .Select(question => NormalizeTopicName(question.Topic))
                    .Where(topic => topic != null)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                var topicCache = (await _context.Topics
                        .Where(topic => requestedTopics.Contains(topic.Name))
                        .ToListAsync(cancellationToken))
                    .ToDictionary(topic => topic.Name, StringComparer.OrdinalIgnoreCase);

                foreach (var generatedQuestion in generatedQuiz.Questions)
                {
                    var options = (generatedQuestion.Options ?? new List<string>())
                        .Where(option => !string.IsNullOrWhiteSpace(option))
                        .Select(option => option.Trim())
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();

                    var questionType = NormalizeQuestionType(generatedQuestion.Type, options.Count > 0);
                    var correctAnswer = generatedQuestion.CorrectAnswer?.Trim() ?? string.Empty;
                    var topicName = NormalizeTopicName(generatedQuestion.Topic);
                    Topic? topicEntity = null;
                    if (topicName != null && !topicCache.TryGetValue(topicName, out topicEntity))
                    {
                        topicEntity = new Topic { Name = topicName };
                        topicCache.Add(topicName, topicEntity);
                    }

                    var question = new Question
                    {
                        QuestionText = generatedQuestion.Question.Trim(),
                        QuestionType = questionType!,
                        CorrectAnswer = correctAnswer,
                        Topic = topicName,
                        TopicEntity = topicEntity,
                        Marks = IsObjectiveQuestion(questionType) ? 1 : 2
                    };

                    foreach (var option in options)
                    {
                        question.AnswerOptions.Add(new AnswerOption
                        {
                            OptionText = option,
                            IsCorrect = AnswerMatches(option, correctAnswer)
                        });
                    }

                    quiz.Questions.Add(question);
                }

                if (quiz.Questions.Count == 0)
                {
                    ModelState.AddModelError(string.Empty, "No quiz questions could be created from this material.");
                    model.AvailablePdfs = await LoadProcessedPdfsAsync(cancellationToken);
                    return View(model);
                }

                _context.Quizzes.Add(quiz);
                await _context.SaveChangesAsync(cancellationToken);

                _logger.LogInformation(
                    "Quiz generated. QuizId={QuizId}, PdfId={PdfId}, Difficulty={Difficulty}, QuestionCount={QuestionCount}, GenerationMethod={GenerationMethod}",
                    quiz.Id,
                    pdf.Id,
                    quiz.Difficulty,
                    quiz.Questions.Count,
                    generationMethod);
                TempData["Message"] = generationMethod.ToLowerInvariant() switch
                {
                    "groq" or "ai" => "Quiz created with AI-generated questions based on your study material.",
                    "rule-based" or "fallback" => "Quiz created with source-based fallback questions because AI generation was unavailable or returned unusable questions.",
                    _ => "Quiz created successfully. The learning service did not identify the generation method."
                };
                return RedirectToAction(nameof(Take), new { id = quiz.Id });
            }
            catch (AiServiceException ex)
            {
                _logger.LogWarning(ex, "Python AI quiz generation failed. PdfId={PdfId}", model.PdfDocumentId);
                ModelState.AddModelError(string.Empty, "Quiz generation could not be completed. Make sure the learning service is running and try again.");
                model.AvailablePdfs = await LoadProcessedPdfsAsync(cancellationToken);
                return View(model);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected quiz generation error. PdfId={PdfId}", model.PdfDocumentId);
                ModelState.AddModelError(string.Empty, "Quiz generation could not be completed.");
                model.AvailablePdfs = await LoadProcessedPdfsAsync(cancellationToken);
                return View(model);
            }
        }

        [HttpGet]
        public async Task<IActionResult> Take(int id, CancellationToken cancellationToken)
        {
            var quizQuery = _context.Quizzes
                .AsNoTracking()
                .Include(item => item.Questions)
                    .ThenInclude(question => question.AnswerOptions)
                .AsSplitQuery()
                .AsQueryable();

            if (!User.IsInRole(ApplicationRoles.Admin))
            {
                var userId = CurrentUserId();
                quizQuery = quizQuery.Where(item =>
                    item.PdfDocument != null &&
                    item.PdfDocument.UploadedById == userId);
            }

            var quiz = await quizQuery.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);

            if (quiz == null)
            {
                return NotFound();
            }

            return View(BuildTakeViewModel(quiz, Guid.NewGuid()));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Submit(QuizSubmitViewModel model, CancellationToken cancellationToken)
        {
            var quizQuery = _context.Quizzes
                .AsNoTracking()
                .Include(item => item.Questions)
                    .ThenInclude(question => question.AnswerOptions)
                .AsSplitQuery()
                .AsQueryable();

            if (!User.IsInRole(ApplicationRoles.Admin))
            {
                var userId = CurrentUserId();
                quizQuery = quizQuery.Where(item =>
                    item.PdfDocument != null &&
                    item.PdfDocument.UploadedById == userId);
            }

            var quiz = await quizQuery.FirstOrDefaultAsync(
                item => item.Id == model.QuizId,
                cancellationToken);

            if (quiz == null)
            {
                return NotFound();
            }

            model.SelectedOptions ??= new Dictionary<int, int?>();
            model.WrittenAnswers ??= new Dictionary<int, string?>();
            var studentId = CurrentUserId();

            if (model.SubmissionToken != Guid.Empty)
            {
                var existingAttemptId = await _context.QuizAttempts
                    .AsNoTracking()
                    .Where(attempt =>
                        attempt.SubmissionToken == model.SubmissionToken &&
                        attempt.StudentId == studentId &&
                        attempt.QuizId == quiz.Id)
                    .Select(attempt => (int?)attempt.Id)
                    .FirstOrDefaultAsync(cancellationToken);

                if (existingAttemptId.HasValue)
                {
                    return RedirectToAction("Details", "Results", new { id = existingAttemptId.Value });
                }
            }
            else
            {
                ModelState.AddModelError(
                    nameof(model.SubmissionToken),
                    "This quiz session expired. Your answers are preserved; submit them again using the refreshed session token.");
            }

            if (quiz.Questions.Count == 0)
            {
                ModelState.AddModelError(string.Empty, "This quiz has no questions and cannot be submitted.");
            }

            foreach (var question in quiz.Questions)
            {
                if (IsObjectiveQuestion(question.QuestionType))
                {
                    model.SelectedOptions.TryGetValue(question.Id, out var selectedOptionId);
                    if (!selectedOptionId.HasValue || question.AnswerOptions.All(option => option.Id != selectedOptionId.Value))
                    {
                        ModelState.AddModelError(string.Empty, $"Select a valid answer for: {question.QuestionText}");
                    }
                }
                else
                {
                    model.WrittenAnswers.TryGetValue(question.Id, out var writtenAnswer);
                    if (string.IsNullOrWhiteSpace(writtenAnswer))
                    {
                        ModelState.AddModelError(string.Empty, $"Enter an answer for: {question.QuestionText}");
                    }
                    else if (writtenAnswer.Length > 1000)
                    {
                        ModelState.AddModelError(string.Empty, $"Short answer is too long for: {question.QuestionText}");
                    }
                }
            }

            if (!ModelState.IsValid)
            {
                var retryToken = model.SubmissionToken == Guid.Empty
                    ? Guid.NewGuid()
                    : model.SubmissionToken;
                return View("Take", BuildTakeViewModel(
                    quiz,
                    retryToken,
                    model.SelectedOptions,
                    model.WrittenAnswers));
            }

            var attempt = new QuizAttempt
            {
                QuizId = quiz.Id,
                StudentId = studentId,
                SubmissionToken = model.SubmissionToken,
                TotalMarks = quiz.Questions.Sum(question => Math.Max(0, question.Marks))
            };

            foreach (var question in quiz.Questions)
            {
                var isObjective = IsObjectiveQuestion(question.QuestionType);
                model.SelectedOptions.TryGetValue(question.Id, out var selectedOptionId);
                model.WrittenAnswers.TryGetValue(question.Id, out var writtenAnswer);

                var selectedOption = isObjective && selectedOptionId.HasValue
                    ? question.AnswerOptions.FirstOrDefault(option => option.Id == selectedOptionId.Value)
                    : null;

                var isCorrect = isObjective
                    ? selectedOption?.IsCorrect == true
                    : AnswerMatches(writtenAnswer, question.CorrectAnswer);

                var marksAwarded = isCorrect ? Math.Max(0, question.Marks) : 0;
                attempt.Score += marksAwarded;
                if (isCorrect)
                {
                    attempt.CorrectAnswers++;
                }
                else
                {
                    attempt.WrongAnswers++;
                }
                attempt.StudentAnswers.Add(new StudentAnswer
                {
                    QuestionId = question.Id,
                    SelectedAnswerOptionId = isObjective ? selectedOptionId : null,
                    WrittenAnswer = isObjective ? null : writtenAnswer?.Trim(),
                    IsCorrect = isCorrect,
                    MarksAwarded = marksAwarded
                });
            }

            attempt.Percentage = attempt.TotalMarks == 0
                ? 0
                : Math.Round(attempt.Score / attempt.TotalMarks * 100, 2);
            attempt.PerformanceLevel = GetPerformanceLevel(attempt.Percentage);

            _context.QuizAttempts.Add(attempt);
            try
            {
                // One SaveChanges keeps the attempt and its answers atomic. The
                // unique token also lets us recover if the commit acknowledgement
                // is lost after SQL Server has persisted the rows.
                await _context.SaveChangesAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Quiz attempt save failed; checking whether the token was already committed. QuizId={QuizId}, StudentId={StudentId}, SubmissionToken={SubmissionToken}",
                    quiz.Id,
                    studentId,
                    model.SubmissionToken);

                var recoveredAttemptId = await RecoverAttemptIdAsync(
                    model.SubmissionToken,
                    studentId,
                    quiz.Id);
                if (recoveredAttemptId.HasValue)
                {
                    _logger.LogInformation(
                        "Quiz attempt recovered after a save error. AttemptId={AttemptId}, QuizId={QuizId}, StudentId={StudentId}",
                        recoveredAttemptId.Value,
                        quiz.Id,
                        studentId);
                    return RedirectToAction("Details", "Results", new { id = recoveredAttemptId.Value });
                }

                ModelState.AddModelError(
                    string.Empty,
                    IsSubmissionTokenConflict(ex)
                        ? "This quiz session token has already been used. Open a new quiz session to submit another attempt."
                        : "We could not confirm whether this submission was saved. Your answers are preserved. Resubmit this same page to safely check the result.");
                Response.StatusCode = IsSubmissionTokenConflict(ex)
                    ? StatusCodes.Status409Conflict
                    : StatusCodes.Status503ServiceUnavailable;
                return View("Take", BuildTakeViewModel(
                    quiz,
                    model.SubmissionToken,
                    model.SelectedOptions,
                    model.WrittenAnswers));
            }

            try
            {
                var analysis = await _adaptiveLearningService.AnalyzeStudentAsync(
                    studentId,
                    cancellationToken);
                _context.Results.Add(new Result
                {
                    QuizAttemptId = attempt.Id,
                    Recommendation = analysis.Recommendation,
                    AverageScore = analysis.AverageScore,
                    RecommendedDifficulty = analysis.RecommendedDifficulty,
                    WeakTopics = JoinTopics(analysis.WeakTopics),
                    StrongTopics = JoinTopics(analysis.StrongTopics)
                });
                await _context.SaveChangesAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "Quiz attempt was saved, but adaptive analysis or result creation failed. AttemptId={AttemptId}, QuizId={QuizId}, StudentId={StudentId}",
                    attempt.Id,
                    quiz.Id,
                    studentId);
            }

            _logger.LogInformation("Quiz submitted. AttemptId={AttemptId}, QuizId={QuizId}, StudentId={StudentId}, Percentage={Percentage}", attempt.Id, quiz.Id, attempt.StudentId, attempt.Percentage);
            return RedirectToAction("Details", "Results", new { id = attempt.Id });
        }

        private static QuizTakeViewModel BuildTakeViewModel(
            Quiz quiz,
            Guid submissionToken,
            Dictionary<int, int?>? selectedOptions = null,
            Dictionary<int, string?>? writtenAnswers = null)
        {
            return new QuizTakeViewModel
            {
                QuizId = quiz.Id,
                Title = quiz.Title,
                Difficulty = quiz.Difficulty,
                Questions = quiz.Questions.OrderBy(question => question.Id).ToList(),
                SubmissionToken = submissionToken,
                SelectedOptions = selectedOptions ?? new Dictionary<int, int?>(),
                WrittenAnswers = writtenAnswers ?? new Dictionary<int, string?>()
            };
        }

        private async Task<int?> RecoverAttemptIdAsync(Guid submissionToken, int studentId, int quizId)
        {
            _context.ChangeTracker.Clear();
            try
            {
                return await _context.QuizAttempts
                    .AsNoTracking()
                    .Where(attempt =>
                        attempt.SubmissionToken == submissionToken &&
                        attempt.StudentId == studentId &&
                        attempt.QuizId == quizId)
                    .Select(attempt => (int?)attempt.Id)
                    .FirstOrDefaultAsync(CancellationToken.None);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Could not confirm quiz attempt persistence. QuizId={QuizId}, StudentId={StudentId}, SubmissionToken={SubmissionToken}",
                    quizId,
                    studentId,
                    submissionToken);
                return null;
            }
        }

        private static bool IsSubmissionTokenConflict(Exception exception)
        {
            for (var current = exception; current != null; current = current.InnerException)
            {
                if (current is SqlException sqlException &&
                    sqlException.Errors.Cast<SqlError>().Any(error => error.Number is 2601 or 2627))
                {
                    return true;
                }
            }

            return false;
        }

        private int CurrentUserId()
        {
            return int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "0");
        }

        private async Task<List<PdfDocument>> LoadProcessedPdfsAsync(CancellationToken cancellationToken = default)
        {
            var userId = CurrentUserId();
            var pdfsQuery = _context.PdfDocuments
                .AsNoTracking()
                .Where(pdf =>
                    pdf.UploadedById == userId &&
                    pdf.Status == PdfStatuses.Processed &&
                    pdf.ExtractedText != null &&
                    pdf.ExtractedText != string.Empty)
                .AsQueryable();

            return await pdfsQuery
                .OrderByDescending(pdf => pdf.UploadedAt)
                .Take(100)
                .Select(pdf => new PdfDocument
                {
                    Id = pdf.Id,
                    Title = pdf.Title,
                    Course = pdf.Course,
                    FileName = pdf.FileName,
                    Status = pdf.Status,
                    UploadedAt = pdf.UploadedAt,
                    UploadedById = pdf.UploadedById
                })
                .ToListAsync(cancellationToken);
        }

        private static bool IsValidGeneratedQuestion(GeneratedQuestionDto? question)
        {
            if (question == null ||
                string.IsNullOrWhiteSpace(question.Question) ||
                question.Question.Trim().Length > 1000 ||
                string.IsNullOrWhiteSpace(question.CorrectAnswer) ||
                question.CorrectAnswer.Trim().Length > 1000)
            {
                return false;
            }

            var options = (question.Options ?? new List<string>())
                .Where(option => !string.IsNullOrWhiteSpace(option))
                .Select(option => option.Trim())
                .ToList();
            var type = NormalizeQuestionType(question.Type, options.Count > 0);
            if (type == "MCQ")
            {
                return options.Count == 4 &&
                       options.All(option => option.Length <= 500) &&
                       options.Distinct(StringComparer.OrdinalIgnoreCase).Count() == 4 &&
                       options.Count(option => AnswerMatches(option, question.CorrectAnswer)) == 1;
            }

            if (type == "TrueFalse")
            {
                return options.Count == 2 &&
                       options.Any(option => option.Equals("True", StringComparison.OrdinalIgnoreCase)) &&
                       options.Any(option => option.Equals("False", StringComparison.OrdinalIgnoreCase)) &&
                       (question.CorrectAnswer.Equals("True", StringComparison.OrdinalIgnoreCase) ||
                        question.CorrectAnswer.Equals("False", StringComparison.OrdinalIgnoreCase));
            }

            return type == "ShortAnswer" && options.Count == 0;
        }

        private static string? NormalizeQuestionType(string? questionType, bool hasOptions)
        {
            if (questionType?.Equals("MCQ", StringComparison.OrdinalIgnoreCase) == true ||
                questionType?.Equals("MultipleChoice", StringComparison.OrdinalIgnoreCase) == true)
            {
                return "MCQ";
            }

            if (questionType?.Equals("TrueFalse", StringComparison.OrdinalIgnoreCase) == true ||
                questionType?.Equals("True/False", StringComparison.OrdinalIgnoreCase) == true)
            {
                return "TrueFalse";
            }

            if (!hasOptions &&
                (questionType?.Equals("ShortAnswer", StringComparison.OrdinalIgnoreCase) == true ||
                 questionType?.Equals("Short Answer", StringComparison.OrdinalIgnoreCase) == true))
            {
                return "ShortAnswer";
            }

            return null;
        }

        private static bool IsObjectiveQuestion(string? questionType)
        {
            return questionType?.Equals("MCQ", StringComparison.OrdinalIgnoreCase) == true ||
                   questionType?.Equals("TrueFalse", StringComparison.OrdinalIgnoreCase) == true;
        }

        private static bool AnswerMatches(string? first, string? second)
        {
            return NormalizeAnswer(first) == NormalizeAnswer(second);
        }

        private static string NormalizeAnswer(string? value)
        {
            return string.Join(' ', (value ?? string.Empty)
                .Trim()
                .ToLowerInvariant()
                .Split(' ', StringSplitOptions.RemoveEmptyEntries));
        }

        private static string? NormalizeTopicName(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            var topic = value.Trim();
            return topic[..Math.Min(topic.Length, 200)];
        }

        private static string GetPerformanceLevel(decimal percentage)
        {
            return percentage switch
            {
                >= 80 => "Excellent",
                >= 60 => "Good",
                >= 40 => "Average",
                _ => "Needs Improvement"
            };
        }

        private static string? JoinTopics(IReadOnlyCollection<string> topics)
        {
            var value = string.Join(", ", topics);
            return value.Length == 0 ? null : value[..Math.Min(value.Length, 1000)];
        }
    }
}
