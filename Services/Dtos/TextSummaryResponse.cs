namespace AdaptiveLearningSystem.Services.Dtos
{
    public class TextSummaryResponse
    {
        public bool Success { get; set; }
        public string Summary { get; set; } = string.Empty;
        public string? Message { get; set; }
    }
}
