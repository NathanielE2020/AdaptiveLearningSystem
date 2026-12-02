using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Security.Claims;
using System.Net.Http.Headers;
using AdaptiveLearningSystem.Core;
using AdaptiveLearningSystem.Data;
using AdaptiveLearningSystem.Models;
using AdaptiveLearningSystem.Services;
using AdaptiveLearningSystem.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AdaptiveLearningSystem.Controllers
{
    [Authorize]
    public sealed class VideoController : Controller
    {
        private const string RandomSubtopicValue = "__random__";
        private const string OverviewSubtopicValue = "__overview__";
        private static readonly ConcurrentDictionary<string, string> LastRandomSubtopics = new();

        private readonly ApplicationDbContext _context;
        private readonly IVideoGenerationQueue _videoQueue;
        private readonly IAiService _aiService;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IConfiguration _configuration;
        private readonly IWebHostEnvironment _environment;
        private readonly ILogger<VideoController> _logger;

        public VideoController(
            ApplicationDbContext context,
            IVideoGenerationQueue videoQueue,
            IAiService aiService,
            IHttpClientFactory httpClientFactory,
            IConfiguration configuration,
            IWebHostEnvironment environment,
            ILogger<VideoController> logger)
        {
            _context = context;
            _videoQueue = videoQueue;
            _aiService = aiService;
            _httpClientFactory = httpClientFactory;
            _configuration = configuration;
            _environment = environment;
            _logger = logger;
        }

        public async Task<IActionResult> Index(CancellationToken cancellationToken)
        {
            var query = _context.VideoLessons
                .AsNoTracking()
                .AsQueryable();

            if (!User.IsInRole(ApplicationRoles.Admin))
            {
                var userId = CurrentUserId();
                query = query.Where(video =>
                    video.IsPublished &&
                    video.CreatedById == userId);
            }

            var videos = await query
                .OrderByDescending(video => video.CreatedAt)
                .Take(100)
                .Select(video => new VideoLesson
                {
                    Id = video.Id,
                    Title = video.Title,
                    CreatedById = video.CreatedById,
                    IsPublished = video.IsPublished,
                    CreatedAt = video.CreatedAt
                })
                .ToListAsync(cancellationToken);
            var activeJobs = _videoQueue
                .GetJobs(User.IsInRole(ApplicationRoles.Admin) ? null : CurrentUserId())
                .Where(job =>
                    string.Equals(job.State, "Queued", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(job.State, "Processing", StringComparison.OrdinalIgnoreCase))
                .ToList();

            return View(new VideoIndexViewModel
            {
                Videos = videos,
                ActiveJobs = activeJobs
            });
        }

        [HttpGet]
        [Authorize(Roles = ApplicationRoles.Student)]
        public async Task<IActionResult> Generate(int? pdfDocumentId, CancellationToken cancellationToken)
        {
            var pdfs = await LoadPreparedPdfsAsync(cancellationToken);
            var selectedPdf = pdfDocumentId.HasValue
                ? pdfs.FirstOrDefault(pdf => pdf.Id == pdfDocumentId.Value)
                : pdfs.FirstOrDefault();

            return View(new VideoGenerateViewModel
            {
                PdfDocumentId = selectedPdf?.Id ?? 0,
                Title = selectedPdf == null ? string.Empty : BuildVideoTitle(selectedPdf.Title, null),
                AvailablePdfs = pdfs,
                AvailableSubtopicsByPdf = BuildSubtopicMap(pdfs)
            });
        }

        [HttpPost]
        [Authorize(Roles = ApplicationRoles.Student)]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Generate(
            VideoGenerateViewModel model,
            CancellationToken cancellationToken)
        {
            var userId = CurrentUserId();
            var pdf = await _context.PdfDocuments
                .AsNoTracking()
                .Where(item => item.Id == model.PdfDocumentId &&
                               item.UploadedById == userId &&
                               item.Status == PdfStatuses.Processed &&
                               item.ExtractedText != null &&
                               item.ExtractedText != string.Empty)
                .Select(item => new PdfDocument
                {
                    Id = item.Id,
                    Title = item.Title,
                    Course = item.Course,
                    ExtractedText = item.ExtractedText,
                    ExtractionMetadataJson = item.ExtractionMetadataJson
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (pdf == null)
            {
                ModelState.AddModelError(nameof(model.PdfDocumentId), "Select a prepared PDF.");
            }
            else
            {
                var availableSubtopics = GetSubtopics(pdf);
                string? selectedSubtopic;
                if (string.Equals(model.Subtopic, OverviewSubtopicValue, StringComparison.Ordinal))
                {
                    selectedSubtopic = null;
                }
                else if (string.Equals(model.Subtopic, RandomSubtopicValue, StringComparison.Ordinal))
                {
                    selectedSubtopic = SelectRandomSubtopic(
                        availableSubtopics,
                        userId,
                        pdf.Id);
                }
                else
                {
                    selectedSubtopic = availableSubtopics.FirstOrDefault(
                        topic => string.Equals(topic, model.Subtopic, StringComparison.OrdinalIgnoreCase));
                    if (selectedSubtopic == null)
                    {
                        ModelState.AddModelError(
                            nameof(model.Subtopic),
                            "Select an available lesson focus.");
                    }
                }

                model.Title = BuildVideoTitle(pdf.Title, selectedSubtopic);
                ModelState.Remove(nameof(model.Title));
                if (ModelState.IsValid)
                {
                    model.Subtopic = selectedSubtopic ?? OverviewSubtopicValue;
                }
            }

            if (!ModelState.IsValid)
            {
                model.AvailablePdfs = await LoadPreparedPdfsAsync(cancellationToken);
                model.AvailableSubtopicsByPdf = BuildSubtopicMap(model.AvailablePdfs);
                return View(model);
            }

            var queuedSubtopic = string.Equals(
                model.Subtopic,
                OverviewSubtopicValue,
                StringComparison.Ordinal)
                ? null
                : model.Subtopic;
            var jobId = _videoQueue.Enqueue(
                pdf!.Id,
                userId,
                model.Title,
                queuedSubtopic,
                model.Voice,
                model.DurationMinutes);
            if (!jobId.HasValue)
            {
                _logger.LogWarning(
                    "Video generation queue is full. PdfId={PdfId}, StudentId={StudentId}",
                    pdf!.Id,
                    userId);
                TempData["Error"] = "The video service is busy. Wait for a current job to finish, then try again.";
                return RedirectToAction(nameof(Index));
            }

            _logger.LogInformation(
                "Video generation queued. JobId={JobId}, PdfId={PdfId}, StudentId={StudentId}, Subtopic={Subtopic}",
                jobId.Value,
                pdf.Id,
                userId,
                queuedSubtopic ?? "Overview");
            return RedirectToAction(nameof(Status), new { id = jobId.Value });
        }

        [HttpGet]
        public IActionResult Status(Guid id)
        {
            var job = _videoQueue.GetJob(id);
            if (job == null)
            {
                return NotFound();
            }

            if (!User.IsInRole(ApplicationRoles.Admin) && job.StudentId != CurrentUserId())
            {
                return Forbid();
            }

            return View(new VideoJobStatusViewModel
            {
                JobId = job.Id,
                PdfDocumentId = job.PdfDocumentId,
                Title = job.Title
            });
        }

        [HttpGet]
        public IActionResult StatusData(Guid id)
        {
            var job = _videoQueue.GetJob(id);
            if (job == null)
            {
                return NotFound();
            }

            if (!User.IsInRole(ApplicationRoles.Admin) && job.StudentId != CurrentUserId())
            {
                return Forbid();
            }

            return Json(new
            {
                job.State,
                job.Message,
                job.VideoUrl,
                WatchUrl = job.VideoId.HasValue
                    ? Url.Action(nameof(Watch), new { id = job.VideoId.Value })
                    : null,
                DownloadUrl = job.VideoId.HasValue
                    ? Url.Action(nameof(Download), new { id = job.VideoId.Value })
                    : null
            });
        }

        [HttpGet]
        public async Task<IActionResult> Watch(int id, CancellationToken cancellationToken)
        {
            var query = _context.VideoLessons
                .AsNoTracking()
                .Include(video => video.Topic)
                .Where(video => video.Id == id);

            if (!User.IsInRole(ApplicationRoles.Admin))
            {
                var userId = CurrentUserId();
                query = query.Where(video =>
                    video.IsPublished &&
                    video.CreatedById == userId);
            }

            var video = await query.FirstOrDefaultAsync(cancellationToken);
            return video == null ? NotFound() : View(video);
        }

        [HttpGet]
        public async Task<IActionResult> Stream(int id, CancellationToken cancellationToken)
        {
            var query = _context.VideoLessons
                .AsNoTracking()
                .Where(video => video.Id == id);

            if (!User.IsInRole(ApplicationRoles.Admin))
            {
                var userId = CurrentUserId();
                query = query.Where(video =>
                    video.IsPublished &&
                    video.CreatedById == userId);
            }

            var video = await query.FirstOrDefaultAsync(cancellationToken);
            return video == null
                ? NotFound()
                : await StreamVideoAsync(video, download: false, cancellationToken);
        }

        [HttpGet]
        public async Task<IActionResult> Download(int id, CancellationToken cancellationToken)
        {
            var query = _context.VideoLessons
                .AsNoTracking()
                .Where(video => video.Id == id);

            if (!User.IsInRole(ApplicationRoles.Admin))
            {
                var userId = CurrentUserId();
                query = query.Where(video =>
                    video.IsPublished &&
                    video.CreatedById == userId);
            }

            var video = await query.FirstOrDefaultAsync(cancellationToken);
            return video == null
                ? NotFound()
                : await StreamVideoAsync(video, download: true, cancellationToken);
        }

        private async Task<IActionResult> StreamVideoAsync(
            VideoLesson video,
            bool download,
            CancellationToken cancellationToken)
        {
            var fileName = GetMediaFileName(video.VideoUrl);
            if (fileName == null ||
                !Guid.TryParseExact(
                    Path.GetFileNameWithoutExtension(fileName),
                    "N",
                    out _))
            {
                return NotFound();
            }

            // Preserve local playback when the Python service shares this filesystem.
            var localPath = GetMediaPath(video.VideoUrl);
            if (localPath != null)
            {
                return new PhysicalFileResult(localPath, "video/mp4")
                {
                    EnableRangeProcessing = true,
                    FileDownloadName = download ? $"{video.Title}.mp4" : null,
                };
            }

            var baseUrl = _configuration["AiService:BaseUrl"];
            if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var serviceUri))
            {
                _logger.LogError("The Python AI service BaseUrl is invalid.");
                return StatusCode(StatusCodes.Status503ServiceUnavailable);
            }

            var remoteUri = new Uri(
                serviceUri,
                "/videos/" + Uri.EscapeDataString(fileName));

            using var request = new HttpRequestMessage(HttpMethod.Get, remoteUri);

            // Forward browser byte-range requests so playback can seek.
            if (Request.Headers.TryGetValue("Range", out var range))
            {
                request.Headers.TryAddWithoutValidation("Range", range.ToString());
            }

            if (Request.Headers.TryGetValue("If-Range", out var ifRange))
            {
                request.Headers.TryAddWithoutValidation("If-Range", ifRange.ToString());
            }

            try
            {
                var client = _httpClientFactory.CreateClient();
                client.Timeout = System.Threading.Timeout.InfiniteTimeSpan;
                using var upstreamResponse = await client.SendAsync(
                    request,
                    HttpCompletionOption.ResponseHeadersRead,
                    cancellationToken);

                if (upstreamResponse.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                    return NotFound();
                }

                if (!upstreamResponse.IsSuccessStatusCode &&
                    (int)upstreamResponse.StatusCode != 416)
                {
                    _logger.LogWarning(
                        "Python video server returned HTTP {StatusCode} for video {VideoId}.",
                        (int)upstreamResponse.StatusCode,
                        video.Id);

                    return StatusCode(StatusCodes.Status502BadGateway);
                }

                Response.StatusCode = (int)upstreamResponse.StatusCode;
                Response.ContentType =
                    upstreamResponse.Content.Headers.ContentType?.ToString() ?? "video/mp4";

                Response.Headers["Accept-Ranges"] =
                    upstreamResponse.Headers.AcceptRanges.Any()
                        ? string.Join(", ", upstreamResponse.Headers.AcceptRanges)
                        : "bytes";

                if (upstreamResponse.Content.Headers.ContentRange != null)
                {
                    Response.Headers["Content-Range"] =
                        upstreamResponse.Content.Headers.ContentRange.ToString();
                }

                if (upstreamResponse.Content.Headers.ContentLength.HasValue)
                {
                    Response.ContentLength =
                        upstreamResponse.Content.Headers.ContentLength.Value;
                }

                var safeTitle = Path.GetFileName(video.Title);
                if (string.IsNullOrWhiteSpace(safeTitle))
                {
                    safeTitle = "learning-video";
                }

                var downloadName = safeTitle.EndsWith(
                    ".mp4",
                    StringComparison.OrdinalIgnoreCase)
                    ? safeTitle
                    : safeTitle + ".mp4";

                var disposition = new ContentDispositionHeaderValue(
                    download ? "attachment" : "inline")
                {
                    FileNameStar = downloadName
                };

                Response.Headers["Content-Disposition"] = disposition.ToString();
                Response.Headers["X-Content-Type-Options"] = "nosniff";

                await upstreamResponse.Content.CopyToAsync(
                    Response.Body,
                    cancellationToken);

                return new EmptyResult();
            }
            catch (HttpRequestException exception)
            {
                _logger.LogError(
                    exception,
                    "Could not retrieve video {VideoId} from the Python AI service.",
                    video.Id);

                return StatusCode(StatusCodes.Status502BadGateway);
            }
        }

        [HttpGet]
        public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
        {
            var video = await _context.VideoLessons
                .AsNoTracking()
                .Where(item => item.Id == id)
                .Select(item => new ContentDeletionViewModel
                {
                    ContentId = item.Id,
                    Title = item.Title,
                    OwnerName = item.CreatedBy == null ? "Unknown user" : item.CreatedBy.FullName,
                    OwnerId = item.CreatedById,
                    LinkedRecordCount = item.UserProgressRecords.Count
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (video == null)
            {
                return NotFound();
            }

            video.IsAdminRemoval = User.IsInRole(ApplicationRoles.Admin);
            return User.IsInRole(ApplicationRoles.Admin) || video.OwnerId == CurrentUserId()
                ? View(video)
                : Forbid();
        }

        [HttpPost, ActionName(nameof(Delete))]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(
            int id,
            ContentDeletionViewModel model,
            CancellationToken cancellationToken)
        {
            var video = await _context.VideoLessons
                .Include(item => item.UserProgressRecords)
                .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);

            if (video == null)
            {
                return NotFound();
            }

            if (!CanManage(video))
            {
                return Forbid();
            }

            var isAdminRemoval = User.IsInRole(ApplicationRoles.Admin);
            var ownerName = await _context.Users
                .AsNoTracking()
                .Where(user => user.Id == video.CreatedById)
                .Select(user => user.FullName)
                .FirstOrDefaultAsync(cancellationToken) ?? "Unknown user";
            var reason = model.Reason?.Trim() ?? string.Empty;
            if (isAdminRemoval && reason.Length < 10)
            {
                ModelState.AddModelError(
                    nameof(model.Reason),
                    "Enter at least 10 meaningful characters explaining why this video is being removed.");
            }

            if (!ModelState.IsValid)
            {
                var deletionModel = BuildDeletionModel(video);
                deletionModel.OwnerName = ownerName;
                deletionModel.Reason = model.Reason;
                return View(nameof(Delete), deletionModel);
            }

            if (!isAdminRemoval && video.UserProgressRecords.Count > 0)
            {
                TempData["Error"] = "This video cannot be deleted because learning progress is linked to it.";
                return RedirectToAction(nameof(Watch), new { id });
            }

            var mediaFileName = GetMediaFileName(video.VideoUrl);
            if (isAdminRemoval)
            {
                _context.UserProgressRecords.RemoveRange(video.UserProgressRecords);
                var notificationMessage =
                    $"Your video lesson '{video.Title}' was removed by an administrator. Reason: {reason}";
                _context.UserNotifications.Add(new UserNotification
                {
                    UserId = video.CreatedById,
                    Title = "Video lesson removed",
                    Message = notificationMessage[..Math.Min(notificationMessage.Length, 2000)],
                    Category = "Administration",
                    IsRead = false,
                    CreatedAt = DateTime.UtcNow
                });
                var auditDetails =
                    $"Removed video lesson '{video.Title}' owned by {ownerName}. " +
                    $"Reason: {reason} Removed {video.UserProgressRecords.Count} linked progress record(s).";
                _context.ActivityLogs.Add(new ActivityLog
                {
                    UserId = CurrentUserId(),
                    Action = "Remove user video",
                    EntityName = nameof(VideoLesson),
                    EntityId = video.Id.ToString(),
                    Details = auditDetails[..Math.Min(auditDetails.Length, 2000)],
                    IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
                    CreatedAt = DateTime.UtcNow
                });
            }

            _context.VideoLessons.Remove(video);
            await _context.SaveChangesAsync(cancellationToken);

            if (mediaFileName != null)
            {
                try
                {
                    await _aiService.DeleteVideoAsync(mediaFileName, cancellationToken);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(
                        ex,
                        "Video database record was deleted but media cleanup failed. VideoId={VideoId}, FileName={FileName}",
                        video.Id,
                        mediaFileName);
                }
            }

            _logger.LogInformation(
                "Video lesson deleted. VideoId={VideoId}, UserId={UserId}",
                video.Id,
                CurrentUserId());
            TempData["Message"] = "Video lesson deleted successfully.";
            return RedirectToAction(nameof(Index));
        }

        private ContentDeletionViewModel BuildDeletionModel(VideoLesson video)
        {
            return new ContentDeletionViewModel
            {
                ContentId = video.Id,
                Title = video.Title,
                OwnerId = video.CreatedById,
                IsAdminRemoval = User.IsInRole(ApplicationRoles.Admin),
                LinkedRecordCount = video.UserProgressRecords.Count
            };
        }

        private Task<List<PdfDocument>> LoadPreparedPdfsAsync(CancellationToken cancellationToken)
        {
            var userId = CurrentUserId();
            return _context.PdfDocuments
                .AsNoTracking()
                .Where(pdf => pdf.Status == PdfStatuses.Processed &&
                              pdf.UploadedById == userId &&
                              pdf.ExtractedText != null &&
                              pdf.ExtractedText != string.Empty)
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
                    UploadedById = pdf.UploadedById,
                    ExtractedText = pdf.ExtractedText,
                    ExtractionMetadataJson = pdf.ExtractionMetadataJson
                })
                .ToListAsync(cancellationToken);
        }

        private int CurrentUserId()
        {
            return int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "0");
        }

        private bool CanManage(VideoLesson video)
        {
            return User.IsInRole(ApplicationRoles.Admin) ||
                   video.CreatedById == CurrentUserId();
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

        private string? GetMediaPath(string videoUrl)
        {
            var fileName = GetMediaFileName(videoUrl);
            if (fileName == null ||
                !Guid.TryParseExact(
                    Path.GetFileNameWithoutExtension(fileName),
                    "N",
                    out _))
            {
                return null;
            }

            var configuredDirectory =
                _configuration["AiService:ServiceDirectory"] ?? "python_ai_service";
            var serviceDirectory = Path.IsPathRooted(configuredDirectory)
                ? configuredDirectory
                : Path.Combine(_environment.ContentRootPath, configuredDirectory);
            var videoDirectory = Path.GetFullPath(
                Path.Combine(serviceDirectory, "adaptive_data", "generated_videos"));
            var mediaPath = Path.GetFullPath(Path.Combine(videoDirectory, fileName));
            if (!string.Equals(
                    Path.GetDirectoryName(mediaPath),
                    videoDirectory,
                    StringComparison.OrdinalIgnoreCase) ||
                !System.IO.File.Exists(mediaPath))
            {
                return null;
            }

            return mediaPath;
        }

        private static Dictionary<int, List<string>> BuildSubtopicMap(IEnumerable<PdfDocument> pdfs)
        {
            return pdfs.ToDictionary(pdf => pdf.Id, PdfSectionTopics.GetTopics);
        }

        private static List<string> GetSubtopics(PdfDocument pdf)
        {
            return PdfSectionTopics.GetTopics(pdf);
        }

        private static string? SelectRandomSubtopic(
            IReadOnlyList<string> subtopics,
            int studentId,
            int pdfDocumentId)
        {
            if (subtopics.Count == 0)
            {
                return null;
            }

            var key = $"{studentId}:{pdfDocumentId}";
            LastRandomSubtopics.TryGetValue(key, out var lastSubtopic);
            var choices = subtopics
                .Where(topic =>
                    subtopics.Count == 1 ||
                    !string.Equals(topic, lastSubtopic, StringComparison.OrdinalIgnoreCase))
                .ToList();
            var selected = choices[RandomNumberGenerator.GetInt32(choices.Count)];
            LastRandomSubtopics[key] = selected;
            return selected;
        }

        private static string BuildVideoTitle(string pdfTitle, string? subtopic)
        {
            const string suffix = " Video Lesson";
            var title = string.IsNullOrWhiteSpace(subtopic)
                ? pdfTitle.Trim()
                : $"{pdfTitle.Trim()}: {subtopic.Trim()}";
            var maxSourceLength = 200 - suffix.Length;
            return $"{title[..Math.Min(title.Length, maxSourceLength)]}{suffix}";
        }
    }
}
