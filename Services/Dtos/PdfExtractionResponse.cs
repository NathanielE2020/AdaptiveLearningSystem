namespace AdaptiveLearningSystem.Services.Dtos
{
    public class PdfExtractionResponse
    {
        public bool Success { get; set; }
        public string Text { get; set; } = string.Empty;
        public string? Message { get; set; }
        public int PageCount { get; set; }
        public string Engine { get; set; } = string.Empty;
        public List<ExtractedHeadingDto> Headings { get; set; } = new();
        public List<ExtractedParagraphDto> Paragraphs { get; set; } = new();
        public List<string> Topics { get; set; } = new();
    }

    public class ExtractedHeadingDto
    {
        public string Text { get; set; } = string.Empty;
        public int Page { get; set; }
        public int Level { get; set; }
    }

    public class ExtractedParagraphDto
    {
        public string Text { get; set; } = string.Empty;
        public int Page { get; set; }
    }
}
