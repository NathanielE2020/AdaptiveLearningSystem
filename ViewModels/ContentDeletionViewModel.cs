using System.ComponentModel.DataAnnotations;

namespace AdaptiveLearningSystem.ViewModels
{
    public sealed class ContentDeletionViewModel
    {
        public int ContentId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string OwnerName { get; set; } = string.Empty;
        public int OwnerId { get; set; }
        public bool IsAdminRemoval { get; set; }
        public int LinkedRecordCount { get; set; }

        [StringLength(1000)]
        [Display(Name = "Reason for removal")]
        public string? Reason { get; set; }
    }
}
