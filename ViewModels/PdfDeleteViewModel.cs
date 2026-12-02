namespace AdaptiveLearningSystem.ViewModels
{
    public sealed class PdfDeleteViewModel
    {
        public int Id { get; init; }
        public string Title { get; init; } = string.Empty;
        public string Course { get; init; } = string.Empty;
        public int UploadedById { get; init; }
        public int QuizCount { get; init; }
        public int VideoCount { get; init; }
    }
}
