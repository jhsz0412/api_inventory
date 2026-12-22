using Organization.Application.DTOs.Directory;

namespace Organization.Application.Contracts;

public interface IDirectorySpreadsheetCodec
{
    IReadOnlyList<DirectorySpreadsheetRow> Read(Stream stream, string sheetName);

    byte[] Write(string sheetName, IEnumerable<DirectorySpreadsheetRow> rows);
}
