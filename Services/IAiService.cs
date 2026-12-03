using AdaptiveLearningSystem.Services.Dtos;

namespace AdaptiveLearningSystem.Services
{
    public interface IAiService
    {
        Task<PdfExtractionResponse> ExtractTextAsync(byte[] pdfBytes, string fileName, CancellationToken cancellationToken = default);
        Task<QuizGenerationResponse> GenerateQuizAsync(string title, string extractedText, string difficulty, CancellationToken cancellationToken = default);
        Task<TextSummaryResponse> SummarizeTextAsync(string text, int sentenceCount = 3, CancellationToken cancellationToken = default);
        Task<LessonScriptResponse> GenerateScriptAsync(LessonScriptRequest request, CancellationToken cancellationToken = default);
        Task<VideoGenerationResponse> GenerateVideoAsync(VideoGenerationRequest request, CancellationToken cancellationToken = default);
        Task<byte[]> DownloadVideoAsync(string videoUrl, CancellationToken cancellationToken = default);
        Task DeleteVideoAsync(string fileName, CancellationToken cancellationToken = default);
    }
}
