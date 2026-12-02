using System.Security.Claims;
using System.Globalization;
using AdaptiveLearningSystem.Data;
using AdaptiveLearningSystem.Infrastructure.Logging;
using AdaptiveLearningSystem.Infrastructure.Services;
using AdaptiveLearningSystem.Repositories;
using AdaptiveLearningSystem.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using System.Threading.RateLimiting;

namespace AdaptiveLearningSystem
{
    public class Program
    {
        private static readonly TimeSpan SecurityStampValidationInterval = TimeSpan.FromMinutes(5);

        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            builder.Logging.ClearProviders();
            builder.Logging.AddConsole();
            builder.Logging.AddDebug();
            builder.Logging.AddSimpleFile(Path.Combine(builder.Environment.ContentRootPath, "Logs"));

            var dataProtectionPath = Path.Combine(builder.Environment.ContentRootPath, "App_Data", "DataProtectionKeys");
            Directory.CreateDirectory(dataProtectionPath);
            builder.Services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionPath))
                .SetApplicationName("AdaptiveLearningSystem");

            var defaultConnection = builder.Configuration.GetConnectionString("DefaultConnection");
            if (string.IsNullOrWhiteSpace(defaultConnection))
            {
                throw new InvalidOperationException(
                    "SQL Server is not configured. Set ConnectionStrings:DefaultConnection through user secrets or an environment variable.");
            }

            builder.Services.AddDbContext<ApplicationDbContext>(options =>
                options.UseSqlServer(
                    defaultConnection,
                    sqlOptions =>
                    {
                        sqlOptions.EnableRetryOnFailure(
                            maxRetryCount: 5,
                            maxRetryDelay: TimeSpan.FromSeconds(10),
                            errorNumbersToAdd: null);
                    }));

            builder.Services.AddDistributedMemoryCache();
            builder.Services.AddSession(options =>
            {
                options.Cookie.Name = "AdaptiveLearning.Session";
                options.Cookie.HttpOnly = true;
                options.Cookie.IsEssential = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
                    ? CookieSecurePolicy.SameAsRequest
                    : CookieSecurePolicy.Always;
                options.IdleTimeout = TimeSpan.FromMinutes(30);
            });

            builder.Services.AddAuthentication("LearningCookie")
                .AddCookie("LearningCookie", options =>
                {
                    options.LoginPath = "/Account/Login";
                    options.AccessDeniedPath = "/Account/AccessDenied";
                    options.Cookie.Name = "AdaptiveLearning.Auth";
                    options.Cookie.HttpOnly = true;
                    options.Cookie.SameSite = SameSiteMode.Lax;
                    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
                        ? CookieSecurePolicy.SameAsRequest
                        : CookieSecurePolicy.Always;
                    options.ExpireTimeSpan = TimeSpan.FromHours(2);
                    options.SlidingExpiration = true;
                    options.Events.OnValidatePrincipal = async context =>
                    {
                        var now = DateTimeOffset.UtcNow;
                        if (context.Properties.Items.TryGetValue("security_stamp_checked_at", out var checkedAtValue) &&
                            DateTimeOffset.TryParse(
                                checkedAtValue,
                                CultureInfo.InvariantCulture,
                                DateTimeStyles.AssumeUniversal,
                                out var checkedAt) &&
                            checkedAt <= now &&
                            now - checkedAt < SecurityStampValidationInterval)
                        {
                            return;
                        }

                        var userIdValue = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
                        var securityStamp = context.Principal?.FindFirstValue("security_stamp");
                        if (!int.TryParse(userIdValue, out var userId) || string.IsNullOrWhiteSpace(securityStamp))
                        {
                            context.RejectPrincipal();
                            return;
                        }

                        var repository = context.HttpContext.RequestServices.GetRequiredService<IAccountRepository>();
                        var user = await repository.FindUserByIdAsync(userId, context.HttpContext.RequestAborted);
                        if (user == null || !string.Equals(user.SecurityStamp, securityStamp, StringComparison.Ordinal))
                        {
                            context.RejectPrincipal();
                            return;
                        }

                        context.Properties.Items["security_stamp_checked_at"] =
                            now.ToString("O", CultureInfo.InvariantCulture);
                        context.ShouldRenew = true;
                    };
                });

            builder.Services.AddControllersWithViews();
            builder.Services.AddAuthorization();
            builder.Services.AddRateLimiter(options =>
            {
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                options.AddPolicy("password-recovery", context =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                        _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = 5,
                            Window = TimeSpan.FromMinutes(10),
                            QueueLimit = 0,
                            AutoReplenishment = true
                        }));
            });
            builder.Services.AddScoped<IAccountRepository, AccountRepository>();
            builder.Services.AddScoped<Services.IPasswordResetService, Services.PasswordResetService>();
            builder.Services.AddScoped<Services.IEmailService, Services.SmtpEmailService>();
            builder.Services.AddScoped<Services.IAdaptiveLearningService, Services.AdaptiveLearningService>();
            builder.Services.AddHttpClient<Services.IAiService, Services.AiService>((serviceProvider, client) =>
                {
                    var configuration = serviceProvider.GetRequiredService<IConfiguration>();
                    var baseUrl = configuration["AiService:BaseUrl"] ?? "http://127.0.0.1:5000";
                    client.BaseAddress = new Uri(baseUrl, UriKind.Absolute);
                    client.Timeout = Timeout.InfiniteTimeSpan;
                    client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
                })
                .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
                {
                    MaxConnectionsPerServer = 10,
                    PooledConnectionLifetime = TimeSpan.FromMinutes(5)
                });
            builder.Services.AddHostedService<PythonAiServiceHostedService>();
            builder.Services.AddSingleton<PdfProcessingBackgroundService>();
            builder.Services.AddSingleton<IPdfProcessingQueue>(
                serviceProvider => serviceProvider.GetRequiredService<PdfProcessingBackgroundService>());
            builder.Services.AddHostedService(
                serviceProvider => serviceProvider.GetRequiredService<PdfProcessingBackgroundService>());
            builder.Services.AddSingleton<VideoGenerationQueue>();
            builder.Services.AddSingleton<IVideoGenerationQueue>(
                serviceProvider => serviceProvider.GetRequiredService<VideoGenerationQueue>());
            builder.Services.AddHostedService(
                serviceProvider => serviceProvider.GetRequiredService<VideoGenerationQueue>());

            var app = builder.Build();

            // Configure the HTTP request pipeline.
            app.UseExceptionHandler("/Home/Error");
            if (!app.Environment.IsDevelopment())
            {
                // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
                app.UseHsts();
            }

            app.Use(async (context, next) =>
            {
                context.Response.Headers["X-Content-Type-Options"] = "nosniff";
                context.Response.Headers["X-Frame-Options"] = "DENY";
                context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
                await next();
            });

            app.UseHttpsRedirection();
            app.UseStaticFiles();

            app.UseRouting();
            app.UseRateLimiter();

            app.UseSession();

            app.UseStatusCodePagesWithReExecute("/Home/Error", "?statusCode={0}");

            app.UseAuthentication();
            app.UseAuthorization();
            app.UseMiddleware<ActivityLoggingMiddleware>();

            app.MapControllerRoute(
                name: "default",
                pattern: "{controller=Home}/{action=Index}/{id?}");

            app.Run();
        }
    }
}
