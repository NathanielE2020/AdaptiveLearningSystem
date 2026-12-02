using System.ComponentModel.DataAnnotations;

namespace AdaptiveLearningSystem.Validation
{
    public class AllowedValuesAttribute : ValidationAttribute
    {
        private readonly HashSet<string> _allowedValues;

        public AllowedValuesAttribute(params string[] allowedValues)
        {
            _allowedValues = allowedValues.ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        public override bool IsValid(object? value)
        {
            if (value is null)
            {
                return true;
            }

            return _allowedValues.Contains(value.ToString() ?? string.Empty);
        }

        public override string FormatErrorMessage(string name)
        {
            return $"{name} must be one of: {string.Join(", ", _allowedValues)}.";
        }
    }
}
