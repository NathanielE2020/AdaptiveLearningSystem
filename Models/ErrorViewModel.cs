namespace AdaptiveLearningSystem.Models
{
    public class ErrorViewModel
    {
        public string? RequestId { get; set; }

        public int? StatusCode { get; set; }

        public string Message { get; set; } = "The request could not be completed.";

        public bool ShowRequestId => !string.IsNullOrEmpty(RequestId);
    }
}
