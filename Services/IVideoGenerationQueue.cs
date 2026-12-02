namespace AdaptiveLearningSystem.Services
{
    public interface IVideoGenerationQueue
    {
        Guid? Enqueue(
            int pdfDocumentId,
            int studentId,
            string title,
            string? subtopic,
            string voice,
            int durationMinutes);

        VideoGenerationJobSnapshot? GetJob(Guid jobId);

        IReadOnlyList<VideoGenerationJobSnapshot> GetJobs(int? studentId = null);
    }

    public sealed record VideoGenerationJobSnapshot(
        Guid Id,
        int StudentId,
        int PdfDocumentId,
        string Title,
        string State,
        string Message,
        string? VideoUrl,
        int? VideoId);
}
