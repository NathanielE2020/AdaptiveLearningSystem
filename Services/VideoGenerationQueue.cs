using System.Collections.Concurrent;
using System.Threading.Channels;
using AdaptiveLearningSystem.Data;
using AdaptiveLearningSystem.Models;
using AdaptiveLearningSystem.Services.Dtos;
using Microsoft.EntityFrameworkCore;

namespace AdaptiveLearningSystem.Services
{
    public sealed class VideoGenerationQueue : BackgroundService, IVideoGenerationQueue
    {
        private const int MaximumQueuedJobs = 20;
        private static readonly TimeSpan RetainedCompletedJobAge = TimeSpan.FromHours(24);
        private readonly Channel<VideoGenerationWorkItem> _queue =
            Channel.CreateBounded<VideoGenerationWorkItem>(new BoundedChannelOptions(MaximumQueuedJobs)
            {
                FullMode = BoundedChannelFullMode.Wait,
                SingleReader = true,
                SingleWriter = false
            });
        private readonly ConcurrentDictionary<Guid, VideoGenerationJob> _jobs = new();
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<VideoGenerationQueue> _logger;

        public VideoGenerationQueue(
            IServiceScopeFactory scopeFactory,
            ILogger<VideoGenerationQueue> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        public Guid? Enqueue(
            int pdfDocumentId,
            int studentId,
            string title,
            string? subtopic,
            string voice,
            int durationMinutes)
        {
            var job = new VideoGenerationJob
            {
                Id = Guid.NewGuid(),
                StudentId = studentId,
                PdfDocumentId = pdfDocumentId,
                Title = title,
                State = "Queued",
                Message = "Your video is waiting to be generated."
            };
            RemoveExpiredJobs();
            _jobs[job.Id] = job;
            var accepted = _queue.Writer.TryWrite(
                new VideoGenerationWorkItem(
                    job.Id,
                    pdfDocumentId,
                    studentId,
                    title,
                    subtopic,
                    voice,
                    durationMinutes));
            if (!accepted)
            {
                _jobs.TryRemove(job.Id, out _);
                return null;
            }

            return job.Id;
        }

        public VideoGenerationJobSnapshot? GetJob(Guid jobId)
        {
            if (!_jobs.TryGetValue(jobId, out var job))
            {
                return null;
            }

            lock (job)
            {
                return new VideoGenerationJobSnapshot(
                    job.Id,
                    job.StudentId,
                    job.PdfDocumentId,
                    job.Title,
                    job.State,
                    job.Message,
                    job.VideoUrl,
                    job.VideoId);
            }
        }

        public IReadOnlyList<VideoGenerationJobSnapshot> GetJobs(int? studentId = null)
        {
            var snapshots = new List<VideoGenerationJobSnapshot>();
            foreach (var job in _jobs.Values)
            {
                if (studentId.HasValue && job.StudentId != studentId.Value)
                {
                    continue;
                }

                lock (job)
                {
                    snapshots.Add(new VideoGenerationJobSnapshot(
                        job.Id,
                        job.StudentId,
                        job.PdfDocumentId,
                        job.Title,
                        job.State,
                        job.Message,
                        job.VideoUrl,
                        job.VideoId));
                }
            }

            return snapshots;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await foreach (var workItem in _queue.Reader.ReadAllAsync(stoppingToken))
            {
                await ProcessAsync(workItem, stoppingToken);
            }
        }

        private async Task ProcessAsync(
            VideoGenerationWorkItem workItem,
            CancellationToken stoppingToken)
        {
            UpdateJob(
                workItem.JobId,
                "Processing",
                "Preparing narration and rendering the video. This can take several minutes.");

            try
            {
                using var scope = _scopeFactory.CreateScope();
                var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var aiService = scope.ServiceProvider.GetRequiredService<IAiService>();
                var pdf = await context.PdfDocuments
                    .AsNoTracking()
                    .Where(
                        item => item.Id == workItem.PdfDocumentId &&
                                item.UploadedById == workItem.StudentId &&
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
                    .FirstOrDefaultAsync(
                        stoppingToken)
                    ?? throw new InvalidOperationException("The selected PDF is no longer available.");

                var generatedVideo = await aiService.GenerateVideoAsync(
                    new VideoGenerationRequest
                    {
                        Title = workItem.Title,
                        Text = PdfSectionTopics.GetSectionText(
                            pdf,
                            workItem.Subtopic),
                        Subtopic = workItem.Subtopic,
                        Voice = workItem.Voice,
                        Rate = "-8%",
                        Volume = "+8%",
                        MaxScenes = SceneCountForDuration(workItem.DurationMinutes),
                        TargetDurationMinutes = workItem.DurationMinutes
                    },
                    stoppingToken);

                if (!generatedVideo.Success || string.IsNullOrWhiteSpace(generatedVideo.VideoUrl))
                {
                    throw new AiServiceException("The learning service did not return a valid video.");
                }

                var videoBytes = await aiService.DownloadVideoAsync(
                    generatedVideo.VideoUrl.Trim(),
                    stoppingToken);

                var topicName = NormalizeTopicName(workItem.Subtopic ?? pdf.Course);
                var topic = await context.Topics
                    .FirstOrDefaultAsync(item => item.Name == topicName, stoppingToken);
                if (topic == null)
                {
                    topic = new Topic { Name = topicName };
                }

                var summary = generatedVideo.Summary?.Trim();
                var video = new VideoLesson
                {
                    Title = workItem.Title,
                    Description = string.IsNullOrWhiteSpace(summary)
                        ? $"Video lesson generated from {pdf.Title}."
                        : summary[..Math.Min(summary.Length, 1000)],
                    VideoUrl = generatedVideo.VideoUrl.Trim(),
                    VideoData = videoBytes,
                    DurationMinutes = Math.Max(
                        1,
                        (int)Math.Ceiling(generatedVideo.DurationSeconds / 60m)),
                    IsPublished = true,
                    CreatedAt = DateTime.UtcNow,
                    Topic = topic,
                    CreatedById = workItem.StudentId,
                    PdfDocumentId = pdf.Id
                };

                context.VideoLessons.Add(video);
                await context.SaveChangesAsync(stoppingToken);
                UpdateJob(
                    workItem.JobId,
                    "Completed",
                    "Your video lesson is ready.",
                    video.VideoUrl,
                    video.Id);

                _logger.LogInformation(
                    "Queued video generation completed. JobId={JobId}, VideoId={VideoId}, PdfId={PdfId}, StudentId={StudentId}, NarrationProvider={NarrationProvider}",
                    workItem.JobId,
                    video.Id,
                    pdf.Id,
                    workItem.StudentId,
                    generatedVideo.NarrationProvider);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                UpdateJob(
                    workItem.JobId,
                    "Failed",
                    "Video generation stopped because the application was shut down.");
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Queued video generation failed. JobId={JobId}, PdfId={PdfId}",
                    workItem.JobId,
                    workItem.PdfDocumentId);
                UpdateJob(
                    workItem.JobId,
                    "Failed",
                    FailureMessage(ex));
            }
        }

        private static string FailureMessage(Exception exception)
        {
            if (exception is not AiServiceException aiException)
            {
                return "Video generation failed unexpectedly. Please try again.";
            }

            if (aiException.Message.Contains("timed out", StringComparison.OrdinalIgnoreCase))
            {
                return "Long-video rendering exceeded the server time limit. Please retry after restarting the updated services.";
            }

            if (aiException.Message.Contains("duration", StringComparison.OrdinalIgnoreCase))
            {
                var limitMatch = System.Text.RegularExpressions.Regex.Match(
                    aiException.Message,
                    @"duration cannot exceed\s+(?<seconds>\d+)\s+seconds",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                return limitMatch.Success
                    ? $"The Python video service limited this narration to {limitMatch.Groups["seconds"].Value} seconds. Restart the stale service or choose a shorter lesson."
                    : "The generated narration exceeded the Python service duration limit.";
            }

            if (aiException.Message.Contains("DNS", StringComparison.OrdinalIgnoreCase) ||
                aiException.Message.Contains("network", StringComparison.OrdinalIgnoreCase) ||
                aiException.Message.Contains("could not reach", StringComparison.OrdinalIgnoreCase) ||
                aiException.Message.Contains("could not be reached", StringComparison.OrdinalIgnoreCase) ||
                aiException.Message.Contains("neural voice", StringComparison.OrdinalIgnoreCase))
            {
                return "The selected narrator could not reach the neural speech service after four attempts. Check internet access and retry; no substitute voice was used.";
            }

            return "The learning service could not complete video generation. Check the service logs and try again.";
        }

        private void UpdateJob(
            Guid jobId,
            string state,
            string message,
            string? videoUrl = null,
            int? videoId = null)
        {
            if (!_jobs.TryGetValue(jobId, out var job))
            {
                return;
            }

            lock (job)
            {
                job.State = state;
                job.Message = message;
                job.VideoUrl = videoUrl;
                job.VideoId = videoId;
                job.UpdatedAt = DateTime.UtcNow;
            }
        }

        private void RemoveExpiredJobs()
        {
            var expiration = DateTime.UtcNow - RetainedCompletedJobAge;
            foreach (var pair in _jobs)
            {
                var job = pair.Value;
                lock (job)
                {
                    if (job.UpdatedAt < expiration &&
                        (string.Equals(job.State, "Completed", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(job.State, "Failed", StringComparison.OrdinalIgnoreCase)))
                    {
                        _jobs.TryRemove(pair.Key, out _);
                    }
                }
            }
        }

        private static string NormalizeTopicName(string? value)
        {
            var topic = string.IsNullOrWhiteSpace(value) ? "General" : value.Trim();
            return topic[..Math.Min(topic.Length, 200)];
        }

        private static int SceneCountForDuration(int durationMinutes)
        {
            return durationMinutes switch
            {
                1 => 4,
                2 => 6,
                _ => 8
            };
        }

        private sealed class VideoGenerationJob
        {
            public Guid Id { get; init; }
            public int StudentId { get; init; }
            public int PdfDocumentId { get; init; }
            public string Title { get; init; } = string.Empty;
            public string State { get; set; } = string.Empty;
            public string Message { get; set; } = string.Empty;
            public string? VideoUrl { get; set; }
            public int? VideoId { get; set; }
            public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
        }

        private sealed record VideoGenerationWorkItem(
            Guid JobId,
            int PdfDocumentId,
            int StudentId,
            string Title,
            string? Subtopic,
            string Voice,
            int DurationMinutes);
    }
}
