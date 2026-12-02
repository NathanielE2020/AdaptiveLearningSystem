using System.ComponentModel.DataAnnotations;
using AdaptiveLearningSystem.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace AdaptiveLearningSystem.ViewModels
{
    public class QuizGenerateViewModel
    {
        [Required, StringLength(200)]
        public string Title { get; set; } = string.Empty;

        [Required, StringLength(30)]
        [AdaptiveLearningSystem.Validation.AllowedValues("Easy", "Medium", "Hard")]
        public string Difficulty { get; set; } = "Medium";

        [Range(1, int.MaxValue, ErrorMessage = "Select a processed PDF.")]
        public int PdfDocumentId { get; set; }

        [ValidateNever]
        public List<PdfDocument> AvailablePdfs { get; set; } = new();
    }
}
