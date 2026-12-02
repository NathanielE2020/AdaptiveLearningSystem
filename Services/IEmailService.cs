namespace AdaptiveLearningSystem.Services
{
    public interface IEmailService
    {
        Task<bool> SendPasswordResetAsync(string recipientEmail, string resetUrl, CancellationToken cancellationToken = default);
    }
}
