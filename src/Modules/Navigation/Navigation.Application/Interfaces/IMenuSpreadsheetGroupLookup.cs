namespace Navigation.Application.Interfaces;

public interface IMenuSpreadsheetGroupLookup
{
    Task<IReadOnlyDictionary<string, Guid>> GetActiveGroupsByCodeAsync(
        IReadOnlyCollection<string> codes, CancellationToken cancellationToken);
}
