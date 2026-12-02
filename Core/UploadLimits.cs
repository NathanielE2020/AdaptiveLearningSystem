namespace AdaptiveLearningSystem.Core
{
    public static class UploadLimits
    {
        public const long MaxPdfBytes = 10 * 1024 * 1024;
        public const int MaxPdfMegabytes = 10;
        public static readonly IReadOnlySet<string> AllowedPdfExtensions =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".pdf" };
    }
}
