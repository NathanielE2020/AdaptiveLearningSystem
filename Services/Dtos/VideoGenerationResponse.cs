namespace AdaptiveLearningSystem.Services.Dtos
{
    public class LessonSceneDto
    {
        public int Order { get; set; }
        public string Heading { get; set; } = string.Empty;
        public string Narration { get; set; } = string.Empty;
        public string OnScreenText { get; set; } = string.Empty;
        public decimal DurationSeconds { get; set; }
        public string VisualType { get; set; } = string.Empty;
        public List<string> VisualKeywords { get; set; } = new();
    }

    public class LessonScriptResponse
    {
        public bool Success { get; set; }
        public string Title { get; set; } = string.Empty;
        public string SelectedSubtopic { get; set; } = string.Empty;
        public string Summary { get; set; } = string.Empty;
        public List<LessonSceneDto> Scenes { get; set; } = new();
        public decimal EstimatedDurationSeconds { get; set; }
    }

    public class VideoGenerationResponse
    {
        public bool Success { get; set; }
        public string? Message { get; set; }
        public string VideoUrl { get; set; } = string.Empty;
        public string Filename { get; set; } = string.Empty;
        public int SceneCount { get; set; }
        public decimal DurationSeconds { get; set; }
        public string Voice { get; set; } = string.Empty;
        public string NarrationProvider { get; set; } = string.Empty;
        public string SelectedSubtopic { get; set; } = string.Empty;
        public string Summary { get; set; } = string.Empty;
        public List<LessonSceneDto> LessonScript { get; set; } = new();
    }

    public class VideoJobSubmissionResponse
    {
        public bool Success { get; set; }
        public string JobId { get; set; } = string.Empty;
        public string State { get; set; } = string.Empty;
        public string? Message { get; set; }
    }

    public class VideoJobStatusResponse
    {
        public bool Success { get; set; }
        public string JobId { get; set; } = string.Empty;
        public string State { get; set; } = string.Empty;
        public string? Message { get; set; }
        public VideoGenerationResponse? Video { get; set; }
    }

    public class AiErrorResponse
    {
        public bool Success { get; set; }
        public string? Message { get; set; }
        public string? Error { get; set; }
    }

    public class VideoDeleteResponse
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
    }
}
