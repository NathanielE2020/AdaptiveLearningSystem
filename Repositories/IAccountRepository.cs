using AdaptiveLearningSystem.Models;

namespace AdaptiveLearningSystem.Repositories
{
    public interface IAccountRepository
    {
        Task<bool> EmailExistsAsync(string email, CancellationToken cancellationToken = default);
        Task<bool> HasUsersAsync(CancellationToken cancellationToken = default);
        Task<UserProfile?> FindUserByEmailAsync(string email, CancellationToken cancellationToken = default);
        Task<UserProfile?> FindUserForUpdateByEmailAsync(string email, CancellationToken cancellationToken = default);
        Task<UserProfile?> FindUserByIdAsync(int id, CancellationToken cancellationToken = default);
        Task<Role?> FindRoleByNameAsync(string roleName, CancellationToken cancellationToken = default);
        Task AddUserAsync(UserProfile user, CancellationToken cancellationToken = default);
        Task SaveChangesAsync(CancellationToken cancellationToken = default);
    }
}
