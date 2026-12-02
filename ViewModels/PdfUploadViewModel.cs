using System.ComponentModel.DataAnnotations;
using AdaptiveLearningSystem.Validation;

namespace AdaptiveLearningSystem.ViewModels
{
    public class PdfUploadViewModel
    {
        [Required, StringLength(200)]
        public string Title { get; set; } = string.Empty;

        [Required, StringLength(150)]
        public string Course { get; set; } = string.Empty;

        [StringLength(1000)]
        public string? Description { get; set; }

        [Required]
        [PdfFile]
        public IFormFile? PdfFile { get; set; }
    }
}
