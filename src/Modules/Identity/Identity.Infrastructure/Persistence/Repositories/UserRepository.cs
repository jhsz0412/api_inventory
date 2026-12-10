using Identity.Application.Interfaces;
using Identity.Domain.Entities;
using Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Persistence.Repositories;

public sealed class UserRepository(
    IdentityDbContext dbContext) : IUserRepository
{
    public Task<bool> UserNameExistsAsync(
        string userName,
        CancellationToken cancellationToken = default)
    {
        return dbContext.Users
            .AnyAsync(
                user => user.UserName == userName,
                cancellationToken);
    }

    public Task<bool> EmailExistsAsync(
        string email,
        CancellationToken cancellationToken = default)
    {
        return dbContext.Users
            .AnyAsync(
                user => user.Email == email,
                cancellationToken);
    }

    public Task<bool> UserNameExistsForOtherUserAsync(
        string userName,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        return dbContext.Users
            .AnyAsync(
                user => user.UserName == userName &&
                        user.Id != userId,
                cancellationToken);
    }

    public Task<bool> EmailExistsForOtherUserAsync(
        string email,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        return dbContext.Users
            .AnyAsync(
                user => user.Email == email &&
                        user.Id != userId,
                cancellationToken);
    }

    public Task<bool> EmployeeHasUserAsync(
        Guid employeeId,
        CancellationToken cancellationToken = default)
    {
        return dbContext.Users
            .AnyAsync(
                user => user.EmployeeId == employeeId,
                cancellationToken);
    }

    public Task<bool> EmployeeHasUserForOtherUserAsync(
        Guid employeeId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        return dbContext.Users
            .AnyAsync(
                user => user.EmployeeId == employeeId &&
                        user.Id != userId,
                cancellationToken);
    }

    public async Task AddAsync(
        User user,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);

        await dbContext.Users.AddAsync(user, cancellationToken);
    }

    public Task SaveChangesAsync(
        CancellationToken cancellationToken = default)
    {
        return dbContext.SaveChangesAsync(cancellationToken);
    }

    public Task<User?> FindByUserNameOrEmailAsync(
    string userNameOrEmail,
    CancellationToken cancellationToken = default)
    {
        return dbContext.Users.FirstOrDefaultAsync(
            user => user.UserName == userNameOrEmail ||
                    user.Email == userNameOrEmail,
            cancellationToken);
    }

    public Task<User?> FindByIdAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        return dbContext.Users.FirstOrDefaultAsync(
            user => user.Id == userId,
            cancellationToken);
    }

    public async Task<IReadOnlyCollection<User>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        return await dbContext.Users
            .AsNoTracking()
            .OrderBy(user => user.UserName)
            .ToListAsync(cancellationToken);
    }
}
