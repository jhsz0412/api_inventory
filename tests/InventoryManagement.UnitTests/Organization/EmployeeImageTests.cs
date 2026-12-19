using BuildingBlocks.Application.Security;
using Microsoft.EntityFrameworkCore;
using Organization.Application.Contracts;
using Organization.Application.DTOs.Employees;
using Organization.Application.Services.Employees;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;
using Organization.Infrastructure.Repositories;

namespace InventoryManagement.UnitTests.Organization;

public class EmployeeImageTests
{
    private static readonly byte[] PngBytes =
        [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x01, 0x02];

    private static readonly byte[] JpegBytes =
        [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10];

    private static readonly byte[] WebPBytes =
    [
        0x52, 0x49, 0x46, 0x46,
        0x10, 0x00, 0x00, 0x00,
        0x57, 0x45, 0x42, 0x50,
        0x00
    ];

    [Fact]
    public async Task CreateAsync_WithOptionalImages_StoresImagesAndMetadata()
    {
        await using var dbContext = CreateDbContext();
        var department = new Department("IT", "Information Technology");
        dbContext.Departments.Add(department);
        await dbContext.SaveChangesAsync();

        var service = CreateService(
            dbContext,
            CreateGlobalAccessContext());

        var result = await service.CreateAsync(new CreateEmployeeRequest(
            "EMP-001",
            "Jane",
            "Doe",
            department.Id,
            null,
            null,
            null,
            null,
            new EmployeeImageUpload(PngBytes, "image/png", "profile.png"),
            new EmployeeImageUpload(JpegBytes, "image/jpeg", "signature.jpg")));

        var employee = await dbContext.Employees.SingleAsync();
        Assert.Equal(PngBytes, employee.ProfilePictureData);
        Assert.Equal("image/png", employee.ProfilePictureContentType);
        Assert.Equal(JpegBytes, employee.SignatureImageData);
        Assert.Equal("image/jpeg", employee.SignatureImageContentType);
        Assert.NotNull(employee.ProfilePictureUpdatedAtUtc);
        Assert.NotNull(employee.SignatureImageUpdatedAtUtc);

        Assert.True(result.HasProfilePicture);
        Assert.True(result.HasSignatureImage);
        Assert.NotNull(result.ProfilePictureUpdatedAtUtc);
        Assert.NotNull(result.SignatureImageUpdatedAtUtc);
    }

    [Fact]
    public async Task CreateAsync_WithoutImages_LeavesOptionalFieldsEmpty()
    {
        await using var dbContext = CreateDbContext();
        var department = new Department("IT", "Information Technology");
        dbContext.Departments.Add(department);
        await dbContext.SaveChangesAsync();

        var service = CreateService(
            dbContext,
            CreateGlobalAccessContext());

        var result = await service.CreateAsync(new CreateEmployeeRequest(
            "EMP-001",
            "Jane",
            "Doe",
            department.Id,
            null,
            null,
            null,
            null));

        Assert.False(result.HasProfilePicture);
        Assert.False(result.HasSignatureImage);
        Assert.Null(result.ProfilePictureUpdatedAtUtc);
        Assert.Null(result.SignatureImageUpdatedAtUtc);

        var employee = await dbContext.Employees.SingleAsync();
        Assert.Null(employee.ProfilePictureData);
        Assert.Null(employee.SignatureImageData);
    }

    [Fact]
    public async Task CreateAsync_WithWebPImage_DetectsWebPContentType()
    {
        await using var dbContext = CreateDbContext();
        var department = new Department("IT", "Information Technology");
        dbContext.Departments.Add(department);
        await dbContext.SaveChangesAsync();

        var service = CreateService(
            dbContext,
            CreateGlobalAccessContext());

        await service.CreateAsync(new CreateEmployeeRequest(
            "EMP-001",
            "Jane",
            "Doe",
            department.Id,
            null,
            null,
            null,
            null,
            new EmployeeImageUpload(WebPBytes, "image/webp", "profile.webp")));

        var employee = await dbContext.Employees.SingleAsync();
        Assert.Equal("image/webp", employee.ProfilePictureContentType);
    }

    [Theory]
    [InlineData("image/png", "not-an-image")]
    [InlineData("image/svg+xml", "<svg></svg>")]
    public async Task CreateAsync_WithInvalidImage_ThrowsArgumentException(
        string contentType,
        string contentText)
    {
        await using var dbContext = CreateDbContext();
        var department = new Department("IT", "Information Technology");
        dbContext.Departments.Add(department);
        await dbContext.SaveChangesAsync();

        var service = CreateService(
            dbContext,
            CreateGlobalAccessContext());

        var exception = await Assert.ThrowsAsync<ArgumentException>(
            () => service.CreateAsync(new CreateEmployeeRequest(
                "EMP-001",
                "Jane",
                "Doe",
                department.Id,
                null,
                null,
                null,
                null,
                new EmployeeImageUpload(
                    System.Text.Encoding.UTF8.GetBytes(contentText),
                    contentType,
                    "invalid"))));

        Assert.Contains("JPEG, PNG, or WebP", exception.Message);
        Assert.Empty(dbContext.Employees);
    }

    [Fact]
    public async Task CreateAsync_WithOversizedImage_ThrowsArgumentException()
    {
        await using var dbContext = CreateDbContext();
        var department = new Department("IT", "Information Technology");
        dbContext.Departments.Add(department);
        await dbContext.SaveChangesAsync();

        var service = CreateService(
            dbContext,
            CreateGlobalAccessContext());

        var oversized = new byte[EmployeeImageLimits.MaxBytes + 1];
        PngBytes.CopyTo(oversized, 0);

        var exception = await Assert.ThrowsAsync<ArgumentException>(
            () => service.CreateAsync(new CreateEmployeeRequest(
                "EMP-001",
                "Jane",
                "Doe",
                department.Id,
                null,
                null,
                null,
                null,
                new EmployeeImageUpload(
                    oversized,
                    "image/png",
                    "large.png"))));

        Assert.Contains("2 MB", exception.Message);
        Assert.Empty(dbContext.Employees);
    }

    [Fact]
    public async Task UpdateAsync_ReplacesImageAndRemovesOtherImage()
    {
        await using var dbContext = CreateDbContext();
        var department = new Department("IT", "Information Technology");
        var employee = new Employee(
            "EMP-001", "Jane", "Doe", department.Id);
        employee.SetProfilePicture(PngBytes, "image/png");
        employee.SetSignatureImage(JpegBytes, "image/jpeg");

        dbContext.Departments.Add(department);
        dbContext.Employees.Add(employee);
        await dbContext.SaveChangesAsync();

        var service = CreateService(
            dbContext,
            CreateGlobalAccessContext());

        var result = await service.UpdateAsync(
            employee.Id,
            new UpdateEmployeeRequest(
                "Jane",
                "Doe",
                department.Id,
                null,
                null,
                null,
                null,
                RemoveSignatureImage: true,
                ProfilePicture: new EmployeeImageUpload(
                    WebPBytes,
                    "image/webp",
                    "new.webp")));

        Assert.NotNull(result);
        Assert.True(result.HasProfilePicture);
        Assert.False(result.HasSignatureImage);

        var saved = await dbContext.Employees.SingleAsync();
        Assert.Equal(WebPBytes, saved.ProfilePictureData);
        Assert.Equal("image/webp", saved.ProfilePictureContentType);
        Assert.Null(saved.SignatureImageData);
        Assert.Null(saved.SignatureImageContentType);
    }

    [Fact]
    public async Task UpdateAsync_RemoveProfilePicture_ClearsStoredImage()
    {
        await using var dbContext = CreateDbContext();
        var department = new Department("IT", "Information Technology");
        var employee = new Employee(
            "EMP-001", "Jane", "Doe", department.Id);
        employee.SetProfilePicture(PngBytes, "image/png");

        dbContext.Departments.Add(department);
        dbContext.Employees.Add(employee);
        await dbContext.SaveChangesAsync();

        var service = CreateService(
            dbContext,
            CreateGlobalAccessContext());

        var result = await service.UpdateAsync(
            employee.Id,
            new UpdateEmployeeRequest(
                "Jane",
                "Doe",
                department.Id,
                null,
                null,
                null,
                null,
                RemoveProfilePicture: true));

        Assert.NotNull(result);
        Assert.False(result.HasProfilePicture);

        var saved = await dbContext.Employees.SingleAsync();
        Assert.Null(saved.ProfilePictureData);
        Assert.Null(saved.ProfilePictureContentType);
        Assert.Null(saved.ProfilePictureUpdatedAtUtc);
    }

    [Fact]
    public async Task ImageQueries_RespectDepartmentVisibility()
    {
        await using var dbContext = CreateDbContext();
        var ownDepartment = new Department("IT", "Information Technology");
        var otherDepartment = new Department("HR", "Human Resources");
        var employee = new Employee(
            "EMP-001", "Jane", "Doe", ownDepartment.Id);
        employee.SetProfilePicture(PngBytes, "image/png");
        employee.SetSignatureImage(JpegBytes, "image/jpeg");

        dbContext.Departments.AddRange(ownDepartment, otherDepartment);
        dbContext.Employees.Add(employee);
        await dbContext.SaveChangesAsync();

        var visibleService = CreateService(
            dbContext,
            CreateDepartmentAccessContext(ownDepartment.Id));
        var hiddenService = CreateService(
            dbContext,
            CreateDepartmentAccessContext(otherDepartment.Id));

        var visiblePicture =
            await visibleService.GetVisibleProfilePictureAsync(employee.Id);
        var visibleSignature =
            await visibleService.GetVisibleSignatureImageAsync(employee.Id);
        var hiddenPicture =
            await hiddenService.GetVisibleProfilePictureAsync(employee.Id);
        var hiddenSignature =
            await hiddenService.GetVisibleSignatureImageAsync(employee.Id);

        Assert.NotNull(visiblePicture);
        Assert.Equal(PngBytes, visiblePicture.Content);
        Assert.Equal("image/png", visiblePicture.ContentType);
        Assert.NotNull(visibleSignature);
        Assert.Equal(JpegBytes, visibleSignature.Content);
        Assert.Equal("image/jpeg", visibleSignature.ContentType);
        Assert.Null(hiddenPicture);
        Assert.Null(hiddenSignature);
    }

    [Fact]
    public async Task ImageQueries_MissingImage_ReturnsNull()
    {
        await using var dbContext = CreateDbContext();
        var department = new Department("IT", "Information Technology");
        var employee = new Employee(
            "EMP-001", "Jane", "Doe", department.Id);
        dbContext.Departments.Add(department);
        dbContext.Employees.Add(employee);
        await dbContext.SaveChangesAsync();

        var service = CreateService(
            dbContext,
            CreateGlobalAccessContext());

        Assert.Null(
            await service.GetVisibleProfilePictureAsync(employee.Id));
        Assert.Null(
            await service.GetVisibleSignatureImageAsync(employee.Id));
    }

    [Fact]
    public async Task CurrentProfile_UsesAuthenticatedEmployeeWithoutDirectoryPermission()
    {
        await using var dbContext = CreateDbContext();
        var department = new Department("IT", "Information Technology");
        var ownEmployee = new Employee("SELF", "Jane", "Doe", department.Id);
        var otherEmployee = new Employee("OTHER", "John", "Doe", department.Id);
        ownEmployee.SetProfilePicture(PngBytes, "image/png");
        otherEmployee.SetProfilePicture(JpegBytes, "image/jpeg");
        dbContext.Departments.Add(department);
        dbContext.Employees.AddRange(ownEmployee, otherEmployee);
        await dbContext.SaveChangesAsync();

        // Self access does not grant department or directory access.
        var access = new AccessContext(Guid.NewGuid(), ownEmployee.Id, null, []);
        var service = CreateService(dbContext, access);

        var profile = await service.GetCurrentAsync();
        var picture = await service.GetCurrentProfilePictureAsync();

        Assert.NotNull(profile);
        Assert.Equal(ownEmployee.Id, profile.Id);
        Assert.NotNull(picture);
        Assert.Equal(PngBytes, picture.Content);
        Assert.Null(await service.GetVisibleByIdAsync(otherEmployee.Id));
        Assert.Null(await service.GetVisibleProfilePictureAsync(otherEmployee.Id));
    }

    [Fact]
    public async Task CurrentProfile_WithoutAccessContext_ReturnsNull()
    {
        await using var dbContext = CreateDbContext();
        var service = CreateService(dbContext, null);

        Assert.Null(await service.GetCurrentAsync());
        Assert.Null(await service.GetCurrentProfilePictureAsync());
    }

    [Fact]
    public async Task CurrentProfile_WithoutPhoto_ReturnsNullImage()
    {
        await using var dbContext = CreateDbContext();
        var employee = new Employee("SELF", "Jane", "Doe", Guid.NewGuid());
        dbContext.Employees.Add(employee);
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext,
            new AccessContext(Guid.NewGuid(), employee.Id, null, []));

        Assert.NotNull(await service.GetCurrentAsync());
        Assert.Null(await service.GetCurrentProfilePictureAsync());
    }

    private static EmployeeService CreateService(
        OrganizationDbContext dbContext,
        AccessContext? accessContext)
    {
        return new EmployeeService(
            new EmployeeRepository(dbContext),
            new FakeDepartmentRepository(),
            new FakePositionRepository(),
            new FakeUserAccountSynchronizer(),
            new FakeAccessContextProvider(accessContext));
    }

    private static AccessContext CreateGlobalAccessContext()
    {
        return new AccessContext(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            [AccessPermissions.DataGlobalRead]);
    }

    private static AccessContext CreateDepartmentAccessContext(
        Guid departmentId)
    {
        return new AccessContext(
            Guid.NewGuid(),
            Guid.NewGuid(),
            departmentId,
            []);
    }

    private static OrganizationDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<OrganizationDbContext>()
            .UseInMemoryDatabase($"organization-images-{Guid.NewGuid()}")
            .Options;

        return new OrganizationDbContext(options);
    }

    private sealed class FakeAccessContextProvider(AccessContext? accessContext)
        : IAccessContextProvider
    {
        public Task<AccessContext?> GetAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<AccessContext?>(accessContext);
        }
    }

    private sealed class FakeUserAccountSynchronizer
        : IEmployeeUserAccountSynchronizer
    {
        public Task InvalidateSessionsAsync(
            Guid employeeId,
            CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }
    }

    private sealed class FakeDepartmentRepository : IDepartmentRepository
    {
        public Task<IReadOnlyList<Department>> GetAllAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyList<Department>>([]);
        }

        public Task<Department?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<Department?>(
                new Department("IT", "Information Technology"));
        }

        public Task<Department?> GetProcessingDepartmentAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<Department?>(null);
        }

        public Task<IReadOnlyList<Department>>
            GetOtherProcessingDepartmentsAsync(
                Guid excludeId,
                CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyList<Department>>([]);
        }

        public Task<bool> ExistsByCodeAsync(
            string code,
            Guid? excludeId = null,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(false);
        }

        public Task AddAsync(
            Department department,
            CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }
    }

    private sealed class FakePositionRepository : IPositionRepository
    {
        public Task<IReadOnlyList<Position>> GetAllAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyList<Position>>([]);
        }

        public Task<Position?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<Position?>(null);
        }

        public Task<bool> ExistsByCodeAsync(
            string code,
            Guid? excludeId = null,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(false);
        }

        public Task AddAsync(
            Position position,
            CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }
    }
}
