using AdaptiveLearningSystem.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using System.Diagnostics;

namespace AdaptiveLearningSystem.Controllers
{
    public class HomeController : Controller
    {
        private readonly ILogger<HomeController> _logger;

        public HomeController(ILogger<HomeController> logger)
        {
            _logger = logger;
        }

        public IActionResult Index()
        {
            return View();
        }

        public IActionResult Privacy()
        {
            return View();
        }

        [AllowAnonymous]
        public IActionResult About()
        {
            return View();
        }

        [AllowAnonymous]
        public IActionResult Contact()
        {
            return View();
        }


        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        [AllowAnonymous]
        public IActionResult Error(int? statusCode = null)
        {
            var exceptionFeature =
                HttpContext.Features.Get<IExceptionHandlerPathFeature>();

            var exception = exceptionFeature?.Error;
            var isDatabaseError = false;

            for (var current = exception; current != null; current = current.InnerException)
            {
                if (current is SqlException ||
                    current is TimeoutException ||
                    current is DbUpdateException)
                {
                    isDatabaseError = true;
                    break;
                }
            }

            var message = isDatabaseError
                ? "We're temporarily unable to connect to the application database. Please try again shortly."
                : statusCode switch
                {
                    404 => "The page you requested could not be found.",
                    403 => "You do not have permission to access this resource.",
                    401 => "You must sign in to access this resource.",
                    429 => "Too many requests. Please wait a little and try again.",
                    _ => "Something went wrong while processing your request. Please try again."
                };

            var requestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier;

            if (exception != null)
            {
                _logger.LogError(
                    exception,
                    "Unhandled application exception. TraceId={TraceId}, Path={Path}",
                    requestId,
                    exceptionFeature?.Path);
            }
            else
            {
                _logger.LogWarning(
                    "HTTP error page displayed. StatusCode={StatusCode}, TraceId={TraceId}",
                    statusCode,
                    requestId);
            }

            Response.StatusCode = statusCode ?? StatusCodes.Status500InternalServerError;

            return View(new ErrorViewModel
            {
                RequestId = requestId,
                StatusCode = statusCode,
                Message = message
            });
        }

    }
}
