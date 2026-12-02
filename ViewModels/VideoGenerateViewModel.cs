using System.ComponentModel.DataAnnotations;
using AdaptiveLearningSystem.Models;
using AdaptiveLearningSystem.Services;

namespace AdaptiveLearningSystem.ViewModels
{
    public sealed class VideoGenerateViewModel
    {
        [Range(1, int.MaxValue, ErrorMessage = "Select a prepared PDF.")]
        public int PdfDocumentId { get; set; }

        [StringLength(200)]
        public string Title { get; set; } = string.Empty;

        [Required, StringLength(100)]
        public string Voice { get; set; } = "en-US-JennyNeural";

        [Range(1, 3, ErrorMessage = "Choose a video duration.")]
        [Display(Name = "Lesson duration")]
        public int DurationMinutes { get; set; } = 2;

        [Required, StringLength(160)]
        [Display(Name = "Lesson focus")]
        public string Subtopic { get; set; } = "__random__";

        public List<PdfDocument> AvailablePdfs { get; set; } = new();
        public Dictionary<int, List<string>> AvailableSubtopicsByPdf { get; set; } = new();
    }

    public sealed class VideoJobStatusViewModel
    {
        public Guid JobId { get; init; }
        public int PdfDocumentId { get; init; }
        public string Title { get; init; } = string.Empty;
    }

    public sealed class VideoIndexViewModel
    {
        public List<VideoLesson> Videos { get; init; } = new();
        public IReadOnlyList<VideoGenerationJobSnapshot> ActiveJobs { get; init; } =
            Array.Empty<VideoGenerationJobSnapshot>();
    }
}
