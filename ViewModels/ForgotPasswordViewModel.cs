using System.ComponentModel.DataAnnotations;

namespace AdaptiveLearningSystem.ViewModels
{
    public class ForgotPasswordViewModel
    {
        [Required, EmailAddress, StringLength(150)]
        public string Email { get; set; } = string.Empty;
    }
}
