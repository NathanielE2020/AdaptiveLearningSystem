using System.Net;
using System.Security.Claims;
using AdaptiveLearningSystem.Core;
using AdaptiveLearningSystem.Infrastructure.Security;
using AdaptiveLearningSystem.Models;
using AdaptiveLearningSystem.Repositories;
using AdaptiveLearningSystem.Services;
using AdaptiveLearningSystem.ViewModels;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AdaptiveLearningSystem.Controllers
{
    public class AccountController : Controller
    {
        private readonly IAccountRepository _accountRepository;
        private readonly IPasswordResetService _passwordResetService;
        private readonly IEmailService _emailService;
        private readonly IWebHostEnvironment _environment;
        private readonly ILogger<AccountController> _logger;

        public AccountController(
            IAccountRepository accountRepository,
            IPasswordResetService passwordResetService,
            IEmailService emailService,
            IWebHostEnvironment environment,
            ILogger<AccountController> logger)
        {
            _accountRepository = accountRepository;
            _passwordResetService = passwordResetService;
            _emailService = emailService;
            _environment = environment;
            _logger = logger;
        }

        [HttpGet]
        [AllowAnonymous]
        public IActionResult Register()
        {
            if (User.Identity?.IsAuthenticated == true)
            {
                return RedirectToAction("Index", "Dashboard");
            }

            return View(new RegisterViewModel());
        }

        [HttpPost]
        [AllowAnonymous]
        [EnableRateLimiting("password-recovery")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(RegisterViewModel model, CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var email = model.Email.Trim().ToLowerInvariant();
            var exists = await _accountRepository.EmailExistsAsync(email, cancellationToken);
            if (exists)
            {
                _logger.LogWarning("Registration blocked because the submitted email already exists.");
                ModelState.AddModelError(nameof(model.Email), "An account with this email already exists.");
                return View(model);
            }

            var isFirstUser = !await _accountRepository.HasUsersAsync(cancellationToken);
            var roleName = isFirstUser ? ApplicationRoles.Admin : ApplicationRoles.Student;
            var role = await _accountRepository.FindRoleByNameAsync(roleName, cancellationToken);
            if (role == null)
            {
                role = new Role
                {
                    Name = roleName,
                    Description = roleName == ApplicationRoles.Admin
                        ? "Manages learning content and reporting."
                        : "Takes quizzes and tracks learning progress."
                };
            }

            var user = new UserProfile
            {
                FullName = model.FullName.Trim(),
                Email = email,
                Role = roleName,
                RoleEntity = role,
                PasswordHash = PasswordHashService.HashPassword(model.Password)
            };

            await _accountRepository.AddUserAsync(user, cancellationToken);
            await SignInAsync(user);
            _logger.LogInformation("User registered successfully. UserId={UserId}, Role={Role}", user.Id, user.Role);

            return RedirectAfterLogin(user.Role);
        }

        [HttpGet]
        [AllowAnonymous]
        public IActionResult Login()
        {
            if (User.Identity?.IsAuthenticated == true)
            {
                return RedirectToAction("Index", "Dashboard");
            }

            return View(new LoginViewModel());
        }

        [HttpGet]
        [AllowAnonymous]
        public IActionResult ForgotPassword()
        {
            return View(new ForgotPasswordViewModel());
        }

        [HttpPost]
        [AllowAnonymous]
        [EnableRateLimiting("password-recovery")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model, CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var token = await _passwordResetService.CreateTokenAsync(model.Email, cancellationToken);
            string? developmentResetUrl = null;
            if (token != null)
            {
                var resetUrl = Url.Action(
                    nameof(ResetPassword),
                    "Account",
                    new { email = model.Email.Trim().ToLowerInvariant(), token },
                    Request.Scheme);

                if (!string.IsNullOrWhiteSpace(resetUrl))
                {
                    var sent = await _emailService.SendPasswordResetAsync(model.Email, resetUrl, cancellationToken);
                    if (!sent &&
                        _environment.IsDevelopment() &&
                        IsLocalRequest())
                    {
                        developmentResetUrl = resetUrl;
                    }
                }
            }

            return View("ForgotPasswordConfirmation", new ForgotPasswordConfirmationViewModel
            {
                DevelopmentResetUrl = developmentResetUrl
            });
        }

        [HttpGet]
        [AllowAnonymous]
        public async Task<IActionResult> ResetPassword(
            string? email,
            string? token,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(token))
            {
                return View("ResetPasswordInvalid");
            }

            if (!await _passwordResetService.ValidateTokenAsync(
                    email,
                    token,
                    cancellationToken))
            {
                return View("ResetPasswordInvalid");
            }

            return View(new ResetPasswordViewModel { Email = email, Token = token });
        }

        [HttpPost]
        [AllowAnonymous]
        [EnableRateLimiting("password-recovery")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model, CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var reset = await _passwordResetService.ResetPasswordAsync(
                model.Email,
                model.Token,
                model.Password,
                cancellationToken);
            if (!reset)
            {
                ModelState.AddModelError(string.Empty, "This password-reset link is invalid or has expired.");
                return View(model);
            }

            await HttpContext.SignOutAsync("LearningCookie");
            TempData["Message"] = "Your password has been reset. Sign in with your new password.";
            return RedirectToAction(nameof(Login));
        }

        [HttpPost]
        [AllowAnonymous]
        [EnableRateLimiting("password-recovery")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginViewModel model, CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var email = model.Email.Trim().ToLowerInvariant();
            var user = await _accountRepository.FindUserByEmailAsync(email, cancellationToken);
            if (user == null)
            {
                _logger.LogWarning("Login failed for an unknown email address.");
                ModelState.AddModelError(string.Empty, "Invalid email or password.");
                return View(model);
            }

            if (!PasswordHashService.VerifyPassword(model.Password, user.PasswordHash))
            {
                _logger.LogWarning("Login failed because password was invalid. UserId={UserId}", user.Id);
                ModelState.AddModelError(string.Empty, "Invalid email or password.");
                return View(model);
            }

            await SignInAsync(user);
            _logger.LogInformation("User logged in. UserId={UserId}, Role={Role}", user.Id, user.Role);
            return RedirectAfterLogin(user.Role);
        }

        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            _logger.LogInformation("User logged out. UserId={UserId}", User.FindFirstValue(ClaimTypes.NameIdentifier));
            await HttpContext.SignOutAsync("LearningCookie");
            return RedirectToAction("Index", "Home");
        }

        public IActionResult AccessDenied()
        {
            return View();
        }

        private async Task SignInAsync(UserProfile user)
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new(ClaimTypes.Name, user.FullName),
                new(ClaimTypes.Email, user.Email),
                new(ClaimTypes.Role, user.Role),
                new("security_stamp", user.SecurityStamp)
            };

            var identity = new ClaimsIdentity(claims, "LearningCookie");
            var principal = new ClaimsPrincipal(identity);
            await HttpContext.SignInAsync("LearningCookie", principal);
        }

        private IActionResult RedirectAfterLogin(string role)
        {
            if (role == ApplicationRoles.Admin)
            {
                return RedirectToAction("Index", "Dashboard");
            }

            return RedirectToAction("Index", "Dashboard");
        }

        private bool IsLocalRequest()
        {
            var host = Request.Host.Host;
            return host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
                   (IPAddress.TryParse(host, out var address) &&
                    IPAddress.IsLoopback(address));
        }
    }
}
