namespace AdaptiveLearningSystem.Services
{
    public interface IPasswordResetService
    {
        Task<string?> CreateTokenAsync(string email, CancellationToken cancellationToken = default);
        Task<bool> ValidateTokenAsync(string email, string token, CancellationToken cancellationToken = default);
        Task<bool> ResetPasswordAsync(string email, string token, string newPassword, CancellationToken cancellationToken = default);
    }
}
