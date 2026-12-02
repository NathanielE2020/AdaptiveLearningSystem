namespace AdaptiveLearningSystem.Services.Dtos
{
    public class QuizGenerationRequest
    {
        public string Title { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
        public string Difficulty { get; set; } = "Medium";
        public int McqCount { get; set; } = 5;
        public int TrueFalseCount { get; set; } = 3;
        public int ShortAnswerCount { get; set; } = 3;
    }

    public class TextSummaryRequest
    {
        public string Text { get; set; } = string.Empty;
        public int SentenceCount { get; set; } = 3;
    }

    public class LessonScriptRequest
    {
        public string Title { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
        public string? Subtopic { get; set; }
        public int MaxScenes { get; set; } = 6;
        public int TargetDurationMinutes { get; set; } = 2;
    }

    public class VideoGenerationRequest
    {
        public string Title { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
        public string? Subtopic { get; set; }
        public string Voice { get; set; } = "en-US-JennyNeural";
        public string Rate { get; set; } = "-8%";
        public string Volume { get; set; } = "+8%";
        public string Pitch { get; set; } = "+0Hz";
        public int MaxScenes { get; set; } = 6;
        public int TargetDurationMinutes { get; set; } = 2;
    }
}
