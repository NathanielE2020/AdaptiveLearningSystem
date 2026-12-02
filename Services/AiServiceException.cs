using System.Net;

namespace AdaptiveLearningSystem.Services
{
    public class AiServiceException : Exception
    {
        public AiServiceException(
            string message,
            HttpStatusCode? statusCode = null,
            string? responseBody = null,
            Exception? innerException = null) : base(message, innerException)
        {
            StatusCode = statusCode;
            ResponseBody = responseBody;
        }

        public HttpStatusCode? StatusCode { get; }
        public string? ResponseBody { get; }
    }
}
