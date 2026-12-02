using System.Net;
using System.Net.Mail;

namespace AdaptiveLearningSystem.Services
{
    public class SmtpEmailService : IEmailService
    {
        private readonly IConfiguration _configuration;
        private readonly ILogger<SmtpEmailService> _logger;

        public SmtpEmailService(IConfiguration configuration, ILogger<SmtpEmailService> logger)
        {
            _configuration = configuration;
            _logger = logger;
        }

        public async Task<bool> SendPasswordResetAsync(
            string recipientEmail,
            string resetUrl,
            CancellationToken cancellationToken = default)
        {
            if (!_configuration.GetValue("Smtp:Enabled", false))
            {
                return false;
            }

            var host = _configuration["Smtp:Host"];
            var fromAddress = _configuration["Smtp:FromAddress"];
            if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(fromAddress))
            {
                _logger.LogError("SMTP is enabled but Host or FromAddress is missing.");
                return false;
            }

            using var message = new MailMessage(fromAddress, recipientEmail)
            {
                Subject = "Reset your Adaptive Learning System password",
                Body = $"Use this link within 30 minutes to reset your password:\n\n{resetUrl}",
                IsBodyHtml = false
            };

            using var client = new SmtpClient(host, _configuration.GetValue("Smtp:Port", 587))
            {
                EnableSsl = _configuration.GetValue("Smtp:EnableSsl", true)
            };

            var username = _configuration["Smtp:Username"];
            var password = _configuration["Smtp:Password"];
            if (!string.IsNullOrWhiteSpace(username))
            {
                client.Credentials = new NetworkCredential(username, password);
            }

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                await client.SendMailAsync(message, cancellationToken);
                return true;
            }
            catch (Exception ex) when (ex is SmtpException or InvalidOperationException)
            {
                _logger.LogError(ex, "Password-reset email could not be sent.");
                return false;
            }
        }
    }
}
