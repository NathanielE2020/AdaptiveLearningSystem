using System.Text.Json;
using System.Threading.Channels;
using System.Collections.Concurrent;
using AdaptiveLearningSystem.Core;
using AdaptiveLearningSystem.Data;
using AdaptiveLearningSystem.Models;
using Microsoft.EntityFrameworkCore;

namespace AdaptiveLearningSystem.Services
{
    public interface IPdfProcessingQueue
    {
        bool Enqueue(int pdfDocumentId);
    }

    public sealed class PdfProcessingBackgroundService : BackgroundService, IPdfProcessingQueue
    {
        private const int MaximumQueuedPdfs = 20;
        private static readonly TimeSpan RecoveryScanInterval = TimeSpan.FromSeconds(15);
        private readonly Channel<int> _queue = Channel.CreateBounded<int>(new BoundedChannelOptions(MaximumQueuedPdfs)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false
        });
        private readonly ConcurrentDictionary<int, byte> _scheduled = new();
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<PdfProcessingBackgroundService> _logger;

        public PdfProcessingBackgroundService(
            IServiceScopeFactory scopeFactory,
            ILogger<PdfProcessingBackgroundService> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        public bool Enqueue(int pdfDocumentId)
        {
            if (pdfDocumentId <= 0)
            {
                return false;
            }

            if (!_scheduled.TryAdd(pdfDocumentId, 0))
            {
                return true;
            }

            if (_queue.Writer.TryWrite(pdfDocumentId))
            {
                return true;
            }

            _scheduled.TryRemove(pdfDocumentId, out _);
            return false;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            var scanner = ScanForPendingUploadsAsync(stoppingToken);
            var consumer = ConsumeAsync(stoppingToken);
            await Task.WhenAll(scanner, consumer);
        }

        private async Task ScanForPendingUploadsAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(RecoveryScanInterval);
            do
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                    var pendingIds = await context.PdfDocuments
                        .AsNoTracking()
                        .Where(pdf => pdf.Status == PdfStatuses.Uploaded)
                        .OrderBy(pdf => pdf.UploadedAt)
                        .Select(pdf => pdf.Id)
                        .Take(MaximumQueuedPdfs)
                        .ToListAsync(stoppingToken);

                    foreach (var pdfId in pendingIds)
                    {
                        Enqueue(pdfId);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Pending PDF processing scan failed; it will retry.");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }

        private async Task ConsumeAsync(CancellationToken stoppingToken)
        {
            await foreach (var pdfId in _queue.Reader.ReadAllAsync(stoppingToken))
            {
                try
                {
                    await ProcessAsync(pdfId, stoppingToken);
                }
                finally
                {
                    _scheduled.TryRemove(pdfId, out _);
                }
            }
        }

        private async Task ProcessAsync(int pdfId, CancellationToken stoppingToken)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var aiService = scope.ServiceProvider.GetRequiredService<IAiService>();
                var pdf = await context.PdfDocuments
                    .AsNoTracking()
                    .Where(item => item.Id == pdfId && item.Status == PdfStatuses.Uploaded)
                    .Select(item => new PdfDocument
                    {
                        Id = item.Id,
                        FileName = item.FileName,
                        FileData = item.FileData
                    })
                    .FirstOrDefaultAsync(stoppingToken);

                if (pdf == null)
                {
                    return;
                }

                var extraction = await aiService.ExtractTextAsync(
                    pdf.FileData,
                    pdf.FileName,
                    stoppingToken);
                var extractedText = string.IsNullOrWhiteSpace(extraction.Text)
                    ? null
                    : extraction.Text.Trim();
                var metadata = JsonSerializer.Serialize(new
                {
                    extraction.PageCount,
                    extraction.Engine,
                    extraction.Headings,
                    extraction.Paragraphs,
                    extraction.Topics
                });
                var status = extraction.Success && extractedText != null
                    ? PdfStatuses.Processed
                    : PdfStatuses.ExtractionFailed;

                await context.PdfDocuments
                    .Where(item => item.Id == pdfId && item.Status == PdfStatuses.Uploaded)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(item => item.ExtractedText, extractedText)
                            .SetProperty(item => item.ExtractionMetadataJson, metadata)
                            .SetProperty(item => item.Status, status),
                        stoppingToken);

                if (status == PdfStatuses.Processed)
                {
                    _logger.LogInformation("PDF text extraction completed. PdfId={PdfId}", pdfId);
                }
                else
                {
                    _logger.LogWarning("PDF text extraction returned no readable text. PdfId={PdfId}", pdfId);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                _logger.LogInformation(
                    "PDF processing stopped during application shutdown; PdfId={PdfId} remains queued for recovery.",
                    pdfId);
            }
            catch (AiServiceException ex)
            {
                await MarkFailedAsync(pdfId, stoppingToken);
                _logger.LogWarning(ex, "Python PDF extraction failed. PdfId={PdfId}", pdfId);
            }
            catch (Exception ex)
            {
                await MarkFailedAsync(pdfId, stoppingToken);
                _logger.LogError(ex, "Unexpected PDF processing failure. PdfId={PdfId}", pdfId);
            }
        }

        private async Task MarkFailedAsync(int pdfId, CancellationToken stoppingToken)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                await context.PdfDocuments
                    .Where(item => item.Id == pdfId && item.Status == PdfStatuses.Uploaded)
                    .ExecuteUpdateAsync(
                        setters => setters.SetProperty(item => item.Status, PdfStatuses.ExtractionFailed),
                        stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Could not update failed PDF processing status. PdfId={PdfId}", pdfId);
            }
        }
    }
}
