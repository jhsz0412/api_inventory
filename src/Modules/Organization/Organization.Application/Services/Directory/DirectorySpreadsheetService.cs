using Organization.Application.Contracts;
using Organization.Application.DTOs.Directory;
using Organization.Domain.Entities;

namespace Organization.Application.Services.Directory;

public sealed class DirectorySpreadsheetService<T>(
    IDirectorySpreadsheetRepository<T> repository,
    IDirectorySpreadsheetCodec codec)
    where T : class, IOrganizationDirectoryEntry
{
    public string SheetName { get; } = typeof(T).Name + "s";

    public async Task<byte[]> ExportAsync(
        string? search,
        string? status,
        CancellationToken cancellationToken)
    {
        var statusFilter = status?.Trim().ToLowerInvariant() switch
        {
            null or "" or "all" => (bool?)null,
            "active" => true,
            "inactive" => false,
            _ => throw new ArgumentException(
                "Status filter must be 'active', 'inactive', or 'all'.")
        };
        var term = search?.Trim() ?? string.Empty;
        var entries = await repository.GetAllAsync(cancellationToken);
        var rows = entries
            .Where(entry =>
                (statusFilter is null || entry.IsActive == statusFilter) &&
                (entry.Code.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                 entry.Name.Contains(term, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(entry => entry.Code, StringComparer.OrdinalIgnoreCase)
            .Select(entry => new DirectorySpreadsheetRow(
                0, entry.Code, entry.Name, entry.IsActive ? "Active" : "Inactive"));

        return codec.Write(SheetName, rows);
    }

    public byte[] CreateTemplate() => codec.Write(SheetName, []);

    public Task<DirectoryImportResult> ImportAsync(
        Stream stream,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var rows = codec.Read(stream, SheetName);
        if (rows.Count == 0)
        {
            throw new ArgumentException("The sheet does not contain any data rows.");
        }

        return repository.ImportAsync(
            (entries, additions) => Apply(rows, entries, additions),
            cancellationToken);
    }

    private static DirectoryImportResult Apply(
        IReadOnlyList<DirectorySpreadsheetRow> rows,
        IReadOnlyList<T> entries,
        ICollection<T> additions)
    {
        var entriesByCode = entries.ToLookup(
            entry => entry.Code, StringComparer.OrdinalIgnoreCase);
        var duplicateCodes = rows
            .GroupBy(row => row.Code, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var errors = new List<DirectoryImportError>();
        var validated = new List<(string Code, string Name, bool IsActive, T? Existing)>();

        foreach (var row in rows)
        {
            var previousErrorCount = errors.Count;
            var code = row.Code;
            var name = row.Name;
            T? existing = null;

            if (string.IsNullOrEmpty(code) || code.Length > 30)
            {
                errors.Add(new(row.RowNumber, "Code", "Enter a code of 1 to 30 characters."));
            }
            else if (duplicateCodes.Contains(code))
            {
                errors.Add(new(row.RowNumber, "Code", "This code appears more than once in the file."));
            }
            else
            {
                var matches = entriesByCode[code];
                existing = matches.FirstOrDefault();
                if (matches.Skip(1).Any())
                {
                    errors.Add(new(row.RowNumber, "Code", "This code matches multiple existing records."));
                }
            }

            if (string.IsNullOrEmpty(name) || name.Length > 150)
            {
                errors.Add(new(row.RowNumber, "Name", "Enter a name of 1 to 150 characters."));
            }

            var isActive = row.Status?.ToLowerInvariant() switch
            {
                null or "" => existing?.IsActive ?? true,
                "active" => true,
                "inactive" => false,
                _ => (bool?)null
            };

            if (isActive is null)
            {
                errors.Add(new(row.RowNumber, "Status", "Status must be Active or Inactive."));
            }
            else if (!isActive.Value && existing is Department { IsProcessingDepartment: true })
            {
                errors.Add(new(row.RowNumber, "Status", "The designated processing department cannot be deactivated."));
            }

            if (errors.Count == previousErrorCount)
            {
                validated.Add((code!, name!, isActive!.Value, existing));
            }
        }

        if (errors.Count > 0)
        {
            return new(rows.Count, 0, 0, 0, errors);
        }

        var updated = 0;
        foreach (var row in validated)
        {
            var entry = row.Existing ?? Create(row.Code, row.Name);
            if (row.Existing is null)
            {
                additions.Add(entry);
            }
            else if (entry.Name != row.Name || entry.IsActive != row.IsActive)
            {
                if (entry.Name != row.Name)
                {
                    entry.UpdateDetails(entry.Code, row.Name);
                }

                updated++;
            }

            if (entry.IsActive != row.IsActive)
            {
                if (row.IsActive)
                {
                    entry.Activate();
                }
                else
                {
                    entry.Deactivate();
                }
            }
        }

        return new(rows.Count, additions.Count, updated, rows.Count - additions.Count - updated, []);
    }

    private static T Create(string code, string name)
    {
        IOrganizationDirectoryEntry entry = typeof(T) switch
        {
            var type when type == typeof(Group) => new Group(code.ToUpperInvariant(), name),
            var type when type == typeof(Department) => new Department(code.ToUpperInvariant(), name),
            var type when type == typeof(Position) => new Position(code, name),
            _ => throw new InvalidOperationException("Unsupported organization directory.")
        };

        return (T)entry;
    }
}
