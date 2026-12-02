using System.Security.Claims;
using AdaptiveLearningSystem.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AdaptiveLearningSystem.Controllers
{
    [Authorize]
    public sealed class NotificationController : Controller
    {
        private readonly ApplicationDbContext _context;

        public NotificationController(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<IActionResult> Index(CancellationToken cancellationToken)
        {
            var userId = CurrentUserId();
            var notifications = await _context.UserNotifications
                .AsNoTracking()
                .Where(notification => notification.UserId == userId)
                .OrderByDescending(notification => notification.CreatedAt)
                .Take(200)
                .ToListAsync(cancellationToken);

            return View(notifications);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkRead(long id, CancellationToken cancellationToken)
        {
            var userId = CurrentUserId();
            var notification = await _context.UserNotifications
                .FirstOrDefaultAsync(
                    item => item.Id == id && item.UserId == userId,
                    cancellationToken);
            if (notification == null)
            {
                return NotFound();
            }

            if (!notification.IsRead)
            {
                notification.IsRead = true;
                notification.ReadAt = DateTime.UtcNow;
                await _context.SaveChangesAsync(cancellationToken);
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkAllRead(CancellationToken cancellationToken)
        {
            var userId = CurrentUserId();
            await _context.UserNotifications
                .Where(notification =>
                    notification.UserId == userId &&
                    !notification.IsRead)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(notification => notification.IsRead, true)
                        .SetProperty(notification => notification.ReadAt, DateTime.UtcNow),
                    cancellationToken);

            return RedirectToAction(nameof(Index));
        }

        private int CurrentUserId()
        {
            return int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "0");
        }
    }
}
