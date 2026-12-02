namespace AdaptiveLearningSystem.Services.Dtos
{
    public class QuizGenerationResponse
    {
        public bool Success { get; set; }
        public string QuizTitle { get; set; } = string.Empty;
        public string Difficulty { get; set; } = string.Empty;
        public string Summary { get; set; } = string.Empty;
        public string GenerationMethod { get; set; } = "unknown";
        public List<GeneratedQuestionDto> Questions { get; set; } = new();
    }

    public class GeneratedQuestionDto
    {
        public string Type { get; set; } = "MCQ";
        public string Question { get; set; } = string.Empty;
        public List<string> Options { get; set; } = new();
        public string CorrectAnswer { get; set; } = string.Empty;
        public string? Topic { get; set; }
    }
}
