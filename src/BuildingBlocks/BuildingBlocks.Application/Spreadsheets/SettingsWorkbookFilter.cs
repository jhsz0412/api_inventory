namespace BuildingBlocks.Application.Spreadsheets;

public sealed class SettingsWorkbookFilter(string? search, string? status = null)
{
    private readonly string _search = search?.Trim() ?? string.Empty;

    public string Status { get; } = status?.Trim().ToLowerInvariant() switch
    {
        null or "" or "all" => "all",
        "active" => "active",
        "inactive" => "inactive",
        _ => throw new ArgumentException("Status must be Active, Inactive, or all.")
    };

    public bool Includes(bool isActive) =>
        Status == "all" || isActive == (Status == "active");

    public bool Matches(params string?[] values) =>
        _search.Length == 0 ||
        values.Any(value => value?.Contains(_search, StringComparison.OrdinalIgnoreCase) == true);

    public static string StatusText(bool isActive) => isActive ? "Active" : "Inactive";
}
