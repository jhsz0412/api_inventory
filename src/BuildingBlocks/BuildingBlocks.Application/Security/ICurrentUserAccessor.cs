namespace BuildingBlocks.Application.Security;

/// <summary>
/// Reads the authenticated user identifier from the current request.
/// </summary>
public interface ICurrentUserAccessor
{
    Guid? UserId { get; }
}
