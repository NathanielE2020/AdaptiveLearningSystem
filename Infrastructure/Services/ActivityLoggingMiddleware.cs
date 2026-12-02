using System.Security.Claims;
using AdaptiveLearningSystem.Data;
using AdaptiveLearningSystem.Models;

namespace AdaptiveLearningSystem.Infrastructure.Services
{
    public sealed class ActivityLoggingMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<ActivityLoggingMiddleware> _logger;

        public ActivityLoggingMiddleware(
            RequestDelegate next,
            IServiceScopeFactory scopeFactory,
            ILogger<ActivityLoggingMiddleware> logger)
        {
            _next = next;
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            await _next(context);

            if (context.User.Identity?.IsAuthenticated != true ||
                context.Request.Path.StartsWithSegments("/Video/StatusData") ||
                !int.TryParse(
                    context.User.FindFirstValue(ClaimTypes.NameIdentifier),
                    out var userId))
            {
                return;
            }

            var endpoint = context.GetEndpoint();
            if (endpoint == null)
            {
                return;
            }

            try
            {
                using var scope = _scopeFactory.CreateScope();
                var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var controller = context.Request.RouteValues["controller"]?.ToString();
                var entityId = context.Request.RouteValues["id"]?.ToString();
                // Query strings can contain password-reset tokens and other credentials.
                var path = context.Request.Path.Value ?? string.Empty;
                var details =
                    $"{context.Request.Method} {path} returned HTTP {context.Response.StatusCode}.";

                dbContext.ActivityLogs.Add(new ActivityLog
                {
                    UserId = userId,
                    Action = $"{context.Request.Method} {controller ?? "Application"}"[..Math.Min(
                        $"{context.Request.Method} {controller ?? "Application"}".Length,
                        100)],
                    EntityName = controller?[..Math.Min(controller.Length, 100)],
                    EntityId = string.IsNullOrWhiteSpace(entityId)
                        ? null
                        : entityId[..Math.Min(entityId.Length, 50)],
                    Details = details[..Math.Min(details.Length, 2000)],
                    IpAddress = context.Connection.RemoteIpAddress?.ToString(),
                    CreatedAt = DateTime.UtcNow
                });
                await dbContext.SaveChangesAsync(context.RequestAborted);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "User activity could not be recorded.");
            }
        }
    }
}
