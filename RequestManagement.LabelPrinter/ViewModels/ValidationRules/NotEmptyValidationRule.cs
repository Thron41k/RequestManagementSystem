using System.Globalization;
using System.Windows.Controls;

namespace RequestManagement.LabelPrinter.ViewModels.ValidationRules;

public sealed class NotEmptyValidationRule : ValidationRule
{
    public override ValidationResult Validate(object value, CultureInfo cultureInfo) =>
        string.IsNullOrWhiteSpace(value?.ToString())
            ? new ValidationResult(false, string.Empty)
            : ValidationResult.ValidResult;
}