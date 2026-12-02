using System.ComponentModel.DataAnnotations;
using AdaptiveLearningSystem.Core;
using Microsoft.AspNetCore.Http;

namespace AdaptiveLearningSystem.Validation
{
    public class PdfFileAttribute : ValidationAttribute
    {
        public PdfFileAttribute()
        {
            ErrorMessage = $"Upload a valid PDF file up to {UploadLimits.MaxPdfMegabytes} MB.";
        }

        public override bool IsValid(object? value)
        {
            if (value is not IFormFile file)
            {
                return true;
            }

            if (file.Length <= 0 || file.Length > UploadLimits.MaxPdfBytes)
            {
                return false;
            }

            var extension = Path.GetExtension(file.FileName);
            if (!UploadLimits.AllowedPdfExtensions.Contains(extension))
            {
                return false;
            }

            var validContentType = string.IsNullOrWhiteSpace(file.ContentType) ||
                                   file.ContentType.Equals("application/pdf", StringComparison.OrdinalIgnoreCase) ||
                                   file.ContentType.Equals("application/octet-stream", StringComparison.OrdinalIgnoreCase);
            if (!validContentType)
            {
                return false;
            }

            Span<byte> signature = stackalloc byte[5];
            using var stream = file.OpenReadStream();
            var bytesRead = 0;
            while (bytesRead < signature.Length)
            {
                var read = stream.Read(signature[bytesRead..]);
                if (read == 0)
                {
                    return false;
                }

                bytesRead += read;
            }

            return signature.SequenceEqual("%PDF-"u8);
        }
    }
}
