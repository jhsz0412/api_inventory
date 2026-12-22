using System.Globalization;

namespace BuildingBlocks.Application.Spreadsheets;

public sealed class SettingsWorkbookRow(int number, IReadOnlyDictionary<string, string> values)
{
    public string? Text(string column, int maxLength)
    {
        var value = values.GetValueOrDefault(column);
        if (value?.Length > maxLength)
            throw Error(column, $"Enter at most {maxLength} characters.");
        return value;
    }

    public string Required(string column, int maxLength, int minLength = 1)
    {
        var value = Text(column, maxLength);
        if (value is null || value.Length < minLength)
            throw Error(column, minLength == 1 ? "Enter a value." : $"Enter at least {minLength} characters.");
        return value;
    }

    public bool Active(bool fallback) => Text("Status", 8)?.ToLowerInvariant() switch
    {
        null => fallback,
        "active" => true,
        "inactive" => false,
        _ => throw Error("Status", "Status must be Active or Inactive.")
    };

    public int SortOrder()
    {
        const string column = "Sort Order";
        return int.TryParse(Required(column, 10), NumberStyles.None, CultureInfo.InvariantCulture, out var order)
            ? order
            : throw Error(column, "Enter a non-negative whole number.");
    }

    public SettingsWorkbookRowException Error(string column, string message) =>
        new(new SettingsImportError(number, column, message));
}

public sealed class SettingsWorkbookRowException(SettingsImportError error) : Exception(error.Message)
{
    public SettingsImportError Error { get; } = error;
}
