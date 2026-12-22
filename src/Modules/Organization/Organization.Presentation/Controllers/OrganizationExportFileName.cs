namespace Organization.Presentation.Controllers;

internal static class OrganizationExportFileName
{
    public static string Create(string resource, string? status)
    {
        var filter = string.IsNullOrWhiteSpace(status)
            ? "all"
            : status.Trim().ToLowerInvariant();

        return FormattableString.Invariant(
            $"{resource}-{filter}-{DateTime.UtcNow:MM-dd-yyyy}.xlsx");
    }
}
