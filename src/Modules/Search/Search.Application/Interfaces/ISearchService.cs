using Search.Application.DTOs;

namespace Search.Application.Interfaces;

public interface ISearchService
{
    Task<SearchResponse> SearchAsync(
        string query,
        int limit,
        CancellationToken cancellationToken = default);
}
