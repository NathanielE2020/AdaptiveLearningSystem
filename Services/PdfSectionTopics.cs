using System.Text.Json;
using System.Text.RegularExpressions;
using AdaptiveLearningSystem.Models;

namespace AdaptiveLearningSystem.Services
{
    internal static class PdfSectionTopics
    {
        public static List<string> GetTopics(PdfDocument pdf)
        {
            var candidates = new List<string>();
            if (!TryParseMetadata(pdf, out var metadata))
            {
                return candidates;
            }

            using (metadata)
            {
                if (metadata.RootElement.TryGetProperty("Headings", out var headings) &&
                    headings.ValueKind == JsonValueKind.Array)
                {
                    candidates.AddRange(
                        headings.EnumerateArray()
                            .Select(ReadHeadingText));
                }

                if (metadata.RootElement.TryGetProperty("Topics", out var topics) &&
                    topics.ValueKind == JsonValueKind.Array)
                {
                    candidates.AddRange(
                        topics.EnumerateArray()
                            .Where(value => value.ValueKind == JsonValueKind.String)
                            .Select(value => value.GetString() ?? string.Empty));
                }
            }

            return candidates
                .Select(NormalizeTitle)
                .Where(topic => topic != null)
                .Select(topic => topic!)
                .Where(topic =>
                    !string.Equals(topic, pdf.Title, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(topic, pdf.Course, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(12)
                .ToList();
        }

        public static string GetSectionText(PdfDocument pdf, string? selectedTopic)
        {
            if (string.IsNullOrWhiteSpace(selectedTopic) ||
                !TryParseMetadata(pdf, out var metadata))
            {
                return pdf.ExtractedText ?? string.Empty;
            }

            using (metadata)
            {
                if (!metadata.RootElement.TryGetProperty("Headings", out var headingValues) ||
                    headingValues.ValueKind != JsonValueKind.Array ||
                    !metadata.RootElement.TryGetProperty("Paragraphs", out var paragraphValues) ||
                    paragraphValues.ValueKind != JsonValueKind.Array)
                {
                    return pdf.ExtractedText ?? string.Empty;
                }

                var headings = headingValues.EnumerateArray()
                    .Select(value => new
                    {
                        Title = NormalizeTitle(ReadHeadingText(value)),
                        Page = ReadPage(value)
                    })
                    .Where(value => value.Title != null && value.Page > 0)
                    .ToList();
                var selectedIndex = headings.FindIndex(value =>
                    string.Equals(
                        value.Title,
                        selectedTopic,
                        StringComparison.OrdinalIgnoreCase));
                if (selectedIndex < 0)
                {
                    return pdf.ExtractedText ?? string.Empty;
                }

                var firstPage = headings[selectedIndex].Page;
                var nextPage = headings
                    .Skip(selectedIndex + 1)
                    .Select(value => value.Page)
                    .FirstOrDefault(page => page > firstPage);
                var sectionParagraphs = paragraphValues.EnumerateArray()
                    .Select(value => new
                    {
                        Text = value.TryGetProperty("Text", out var text)
                            ? text.GetString() ?? string.Empty
                            : string.Empty,
                        Page = ReadPage(value)
                    })
                    .Where(value =>
                        value.Page >= firstPage &&
                        (nextPage == 0 || value.Page < nextPage) &&
                        !string.IsNullOrWhiteSpace(value.Text))
                    .Select(value => value.Text.Trim())
                    .ToList();
                var sectionText = string.Join(Environment.NewLine + Environment.NewLine, sectionParagraphs);

                // Very short page fragments do not provide enough material for a
                // useful narrated lesson, so retain the full PDF for semantic focus.
                return sectionText.Split(
                        ' ',
                        StringSplitOptions.RemoveEmptyEntries).Length >= 40
                    ? sectionText
                    : pdf.ExtractedText ?? string.Empty;
            }
        }

        private static string ReadHeadingText(JsonElement value)
        {
            return value.TryGetProperty("Text", out var text)
                ? text.GetString() ?? string.Empty
                : string.Empty;
        }

        private static int ReadPage(JsonElement value)
        {
            return value.TryGetProperty("Page", out var page) &&
                   page.TryGetInt32(out var pageNumber)
                ? pageNumber
                : 0;
        }

        private static bool TryParseMetadata(
            PdfDocument pdf,
            out JsonDocument metadata)
        {
            metadata = null!;
            if (string.IsNullOrWhiteSpace(pdf.ExtractionMetadataJson))
            {
                return false;
            }

            try
            {
                metadata = JsonDocument.Parse(pdf.ExtractionMetadataJson);
                return true;
            }
            catch (JsonException)
            {
                return false;
            }
        }

        private static string? NormalizeTitle(string value)
        {
            var title = Regex.Replace(value ?? string.Empty, @"\s+", " ").Trim();
            title = title.Trim('•', '·', '-', '–', '—', ':', '|');
            title = Regex.Replace(
                title,
                @"^(?:(?:chapter|section|unit|module|lesson)\s+)?(?:\d+(?:\.\d+)*|[IVXLCDM]+)\s*[.:\-–—)]*\s+",
                string.Empty,
                RegexOptions.IgnoreCase);
            title = Regex.Replace(title, @"\s+\d{1,4}$", string.Empty).Trim();

            var words = title.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var letterCount = title.Count(char.IsLetter);
            var punctuationCount = title.Count(character => character is ',' or ';' or '•');
            var sentenceStyleWords = words.Count(word =>
                word.Length > 0 && char.IsLower(word[0]));
            if (title.Length is < 4 or > 90 ||
                words.Length > 12 ||
                letterCount < 3 ||
                punctuationCount > 1 ||
                (words.Length >= 7 && sentenceStyleWords >= 4) ||
                title.EndsWith('.') ||
                title.EndsWith('?') ||
                title.EndsWith('!') ||
                title.Contains("://", StringComparison.Ordinal) ||
                title.Contains('@') ||
                Regex.IsMatch(title, @"^(?:page\s*)?\d+$", RegexOptions.IgnoreCase))
            {
                return null;
            }

            return title;
        }
    }
}
