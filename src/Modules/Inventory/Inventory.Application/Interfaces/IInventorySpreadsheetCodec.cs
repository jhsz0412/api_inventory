using Inventory.Application.DTOs;

namespace Inventory.Application.Interfaces;

public interface IInventorySpreadsheetCodec
{
    IReadOnlyList<InventorySpreadsheetRow> Read(
        Stream stream, string sheetName, IReadOnlyList<string> headers);

    byte[] Write(string sheetName, IReadOnlyList<string> headers, IEnumerable<object?[]> rows);
}
