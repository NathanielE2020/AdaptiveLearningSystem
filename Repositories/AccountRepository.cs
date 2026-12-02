using AdaptiveLearningSystem.Data;
using AdaptiveLearningSystem.Models;
using Microsoft.EntityFrameworkCore;

namespace AdaptiveLearningSystem.Repositories
{
    public class AccountRepository : IAccountRepository
    {
        private readonly ApplicationDbContext _context;

        public AccountRepository(ApplicationDbContext context)
        {
            _context = context;
        }

        public Task<bool> EmailExistsAsync(string email, CancellationToken cancellationToken = default)
        {
            return _context.Users.AnyAsync(user => user.Email == email, cancellationToken);
        }

        public Task<bool> HasUsersAsync(CancellationToken cancellationToken = default)
        {
            return _context.Users.AnyAsync(cancellationToken);
        }

        public Task<UserProfile?> FindUserByEmailAsync(string email, CancellationToken cancellationToken = default)
        {
            return _context.Users
                .AsNoTracking()
                .FirstOrDefaultAsync(user => user.Email == email, cancellationToken);
        }

        public Task<Role?> FindRoleByNameAsync(string roleName, CancellationToken cancellationToken = default)
        {
            return _context.Roles.FirstOrDefaultAsync(role => role.Name == roleName, cancellationToken);
        }

        public Task<UserProfile?> FindUserForUpdateByEmailAsync(string email, CancellationToken cancellationToken = default)
        {
            return _context.Users.FirstOrDefaultAsync(user => user.Email == email, cancellationToken);
        }

        public Task<UserProfile?> FindUserByIdAsync(int id, CancellationToken cancellationToken = default)
        {
            return _context.Users
                .AsNoTracking()
                .Where(user => user.Id == id)
                .Select(user => new UserProfile
                {
                    Id = user.Id,
                    SecurityStamp = user.SecurityStamp
                })
                .FirstOrDefaultAsync(cancellationToken);
        }

        public async Task AddUserAsync(UserProfile user, CancellationToken cancellationToken = default)
        {
            _context.Users.Add(user);
            await _context.SaveChangesAsync(cancellationToken);
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            return _context.SaveChangesAsync(cancellationToken);
        }
    }
}
