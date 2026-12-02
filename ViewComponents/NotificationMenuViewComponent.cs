using System.Security.Claims;
using AdaptiveLearningSystem.Data;
using AdaptiveLearningSystem.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AdaptiveLearningSystem.ViewComponents
{
    public sealed class NotificationMenuViewComponent : ViewComponent
    {
        private readonly ApplicationDbContext _context;

        public NotificationMenuViewComponent(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<IViewComponentResult> InvokeAsync()
        {
            var userIdValue = UserClaimsPrincipal.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(userIdValue, out var userId))
            {
                return Content(string.Empty);
            }

            var unreadCount = await _context.UserNotifications
                .AsNoTracking()
                .CountAsync(notification =>
                    notification.UserId == userId &&
                    !notification.IsRead);

            return View(new NotificationMenuViewModel
            {
                UnreadCount = unreadCount
            });
        }
    }
}
