namespace Organization.Domain.Entities;

public interface IOrganizationDirectoryEntry
{
    string Code { get; }
    string Name { get; }
    bool IsActive { get; }

    void UpdateDetails(string code, string name);
    void Activate();
    void Deactivate();
}
