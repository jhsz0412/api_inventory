namespace Inventory.Application.DTOs;

public sealed record UpdateInventoryCategoryRequest(
    string Name,
    string? Description);