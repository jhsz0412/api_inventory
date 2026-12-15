namespace Search.Application.DTOs;

public sealed record SearchResponse(
    string Query,
    IReadOnlyList<SearchResultItem> Items);

public sealed record SearchResultItem(
    string Id,
    string Type,
    string Title,
    string Description,
    string Module,
    string Icon,
    string? Route,
    IReadOnlyDictionary<string, string?>? Metadata = null);
