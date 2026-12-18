using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Domain.Spaces;
using CuidadosFinanceiros.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CuidadosFinanceiros.Infrastructure.Identity;

public sealed class AccountActivation(
    ApplicationDbContext database,
    UserManager<ApplicationUser> users,
    TimeProvider clock)
{
    public async Task<bool> ConfirmAsync(Guid userId, string token, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var user = await database.Users
            .FromSqlInterpolated($"""SELECT * FROM "AspNetUsers" WHERE "Id" = {userId} FOR UPDATE""")
            .SingleOrDefaultAsync(cancellationToken);

        if (user is null)
            return false;

        var result = await users.ConfirmEmailAsync(user, token);
        if (!result.Succeeded)
            return false;

        await EnsurePersonalSpaceAsync(userId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<bool> ProvisionOwnerAsync(Guid userId, string address, string password, CancellationToken token)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(token);
        if (userId == Guid.Empty || await database.Users.AnyAsync(token))
            return false;

        var owner = new ApplicationUser { Id = userId, Email = address, UserName = address, EmailConfirmed = true };
        if (!(await users.CreateAsync(owner, password)).Succeeded)
            return false;

        await EnsurePersonalSpaceAsync(userId, token);
        await transaction.CommitAsync(token);
        return true;
    }

    private async Task EnsurePersonalSpaceAsync(Guid userId, CancellationToken cancellationToken)
    {
        var hasSpace = await database.FinancialSpaces
            .AnyAsync(space => space.PersonalOwnerId == userId, cancellationToken);
        if (!hasSpace)
        {
            var now = clock.GetUtcNow();
            var space = FinancialSpace.CreatePersonal(userId, now);
            database.FinancialSpaces.Add(space);
            database.Memberships.Add(SpaceMembership.Create(space, userId, SpaceRole.Owner, now));
            database.Categories.AddRange(DefaultCategories.ForSpace(space.Id, now));
            database.SpaceAuditEvents.Add(SpaceAuditEvent.Record(space.Id, userId, "espaco_pessoal_criado", now));
            await database.SaveChangesAsync(cancellationToken);
        }
    }
}
