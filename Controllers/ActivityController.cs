using AdaptiveLearningSystem.Core;
using AdaptiveLearningSystem.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AdaptiveLearningSystem.Controllers
{
    [Authorize(Roles = ApplicationRoles.Admin)]
    public sealed class ActivityController : Controller
    {
        private readonly ApplicationDbContext _context;

        public ActivityController(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<IActionResult> Index(CancellationToken cancellationToken)
        {
            var activities = await _context.ActivityLogs
                .AsNoTracking()
                .OrderByDescending(activity => activity.CreatedAt)
                .Take(500)
                .Select(activity => new AdaptiveLearningSystem.Models.ActivityLog
                {
                    Id = activity.Id,
                    UserId = activity.UserId,
                    Action = activity.Action,
                    EntityName = activity.EntityName,
                    EntityId = activity.EntityId,
                    Details = activity.Details,
                    CreatedAt = activity.CreatedAt,
                    User = activity.User == null
                        ? null
                        : new AdaptiveLearningSystem.Models.UserProfile
                        {
                            FullName = activity.User.FullName,
                            Role = activity.User.Role
                        }
                })
                .ToListAsync(cancellationToken);

            return View(activities);
        }
    }
}
