using System.Security.Cryptography;
using System.Text;
using AdaptiveLearningSystem.Infrastructure.Security;
using AdaptiveLearningSystem.Repositories;
using Microsoft.AspNetCore.WebUtilities;

namespace AdaptiveLearningSystem.Services
{
    public class PasswordResetService : IPasswordResetService
    {
        private static readonly TimeSpan TokenLifetime = TimeSpan.FromMinutes(30);
        private readonly IAccountRepository _accountRepository;

        public PasswordResetService(IAccountRepository accountRepository)
        {
            _accountRepository = accountRepository;
        }

        public async Task<string?> CreateTokenAsync(string email, CancellationToken cancellationToken = default)
        {
            var normalizedEmail = email.Trim().ToLowerInvariant();
            var user = await _accountRepository.FindUserForUpdateByEmailAsync(normalizedEmail, cancellationToken);
            if (user == null)
            {
                return null;
            }

            var token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
            user.PasswordResetTokenHash = HashToken(token);
            user.PasswordResetTokenExpiresAt = DateTime.UtcNow.Add(TokenLifetime);
            await _accountRepository.SaveChangesAsync(cancellationToken);
            return token;
        }

        public async Task<bool> ResetPasswordAsync(
            string email,
            string token,
            string newPassword,
            CancellationToken cancellationToken = default)
        {
            var normalizedEmail = email.Trim().ToLowerInvariant();
            var user = await _accountRepository.FindUserForUpdateByEmailAsync(normalizedEmail, cancellationToken);
            if (user?.PasswordResetTokenHash == null ||
                user.PasswordResetTokenExpiresAt == null ||
                user.PasswordResetTokenExpiresAt <= DateTime.UtcNow ||
                !TokenMatches(token, user.PasswordResetTokenHash))
            {
                return false;
            }

            user.PasswordHash = PasswordHashService.HashPassword(newPassword);
            user.SecurityStamp = Guid.NewGuid().ToString("N");
            user.PasswordResetTokenHash = null;
            user.PasswordResetTokenExpiresAt = null;
            await _accountRepository.SaveChangesAsync(cancellationToken);
            return true;
        }

        public async Task<bool> ValidateTokenAsync(
            string email,
            string token,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(token))
            {
                return false;
            }

            var normalizedEmail = email.Trim().ToLowerInvariant();
            var user = await _accountRepository.FindUserByEmailAsync(
                normalizedEmail,
                cancellationToken);
            return user?.PasswordResetTokenHash != null &&
                   user.PasswordResetTokenExpiresAt > DateTime.UtcNow &&
                   TokenMatches(token, user.PasswordResetTokenHash);
        }

        private static string HashToken(string token)
        {
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        }

        private static bool TokenMatches(string token, string storedHash)
        {
            try
            {
                var suppliedHash = SHA256.HashData(Encoding.UTF8.GetBytes(token));
                var expectedHash = Convert.FromHexString(storedHash);
                return CryptographicOperations.FixedTimeEquals(suppliedHash, expectedHash);
            }
            catch (FormatException)
            {
                return false;
            }
        }
    }
}
