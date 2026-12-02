using System.ComponentModel.DataAnnotations;

namespace AdaptiveLearningSystem.ViewModels
{
    public sealed class ProhibitedContentRemovalViewModel
    {
        public int PdfDocumentId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Course { get; set; } = string.Empty;
        public string FileName { get; set; } = string.Empty;
        public string UploadedBy { get; set; } = string.Empty;
        public int UploadedById { get; set; }
        public int QuizCount { get; set; }
        public int VideoCount { get; set; }
        public int AttemptCount { get; set; }

        [Required(ErrorMessage = "Enter the policy reason for removing this material.")]
        [StringLength(1000, MinimumLength = 10)]
        [Display(Name = "Policy reason")]
        public string Reason { get; set; } = string.Empty;
    }
}
