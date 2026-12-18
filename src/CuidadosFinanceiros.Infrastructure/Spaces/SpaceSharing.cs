using System.Net.Mail;
using System.Security.Cryptography;
using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Domain.Spaces;
using CuidadosFinanceiros.Infrastructure.Finance;
using CuidadosFinanceiros.Infrastructure.Identity;
using CuidadosFinanceiros.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CuidadosFinanceiros.Infrastructure.Spaces;

public sealed record IssuedInvitation(CatalogResult Result, string? Token = null);

public sealed class SpaceSharing(ApplicationDbContext database, SpaceAccess access, ILookupNormalizer normalizer, TimeProvider clock)
{
    public const int TokenLength = 64;

    public async Task<CatalogResult> CreateAsync(Guid actor, string? name, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > FinancialSpace.MaxNameLength)
            return CatalogResult.Invalid("Informe um nome válido para o espaço.");
        if (!await database.Users.AnyAsync(user => user.Id == actor && user.EmailConfirmed, token))
            return new(CatalogOutcome.Forbidden);

        var now = clock.GetUtcNow();
        var space = FinancialSpace.CreateFamily(name, now);
        database.FinancialSpaces.Add(space);
        database.Memberships.Add(SpaceMembership.Create(space, actor, SpaceRole.Owner, now));
        database.Categories.AddRange(DefaultCategories.ForSpace(space.Id, now));
        Audit(space.Id, actor, "espaco_familiar_criado", now);
        await database.SaveChangesAsync(token);
        return CatalogResult.Done(space.Id);
    }

    public async Task<IssuedInvitation> InviteAsync(Guid actor, Guid id, string email, string? displayName, SpaceRole role,
        CancellationToken token)
    {
        string? secret = null;
        var result = await ManageAsync(actor, id, async (space, now) =>
        {
            email = email.Trim();
            displayName = string.IsNullOrWhiteSpace(displayName) ? null : displayName.Trim();
            if (email.Length > SpaceInvitation.EmailLength || !MailAddress.TryCreate(email, out var address) ||
                !string.Equals(email, address.Address, StringComparison.Ordinal) || displayName?.Length > SpaceMembership.MaxDisplayName ||
                !SpaceMembership.IsGuestRole(role))
                return CatalogResult.Invalid("Informe e-mail, nome e papel válidos para o convite.");

            var recipient = normalizer.NormalizeEmail(email)!;
            if (recipient.Length > SpaceInvitation.EmailLength)
                return CatalogResult.Invalid("Informe um endereço de e-mail válido.");
            if (await (from member in database.Memberships
                       join user in database.Users on member.UserId equals user.Id
                       where member.SpaceId == id && member.IsActive && user.NormalizedEmail == recipient
                       select member.UserId).AnyAsync(token))
                return CatalogResult.Invalid("Esse destinatário já participa deste espaço.");
            var previous = await database.Invitations.SingleOrDefaultAsync(i =>
                i.SpaceId == id && i.Recipient == recipient && i.RevokedAt == null && i.AcceptedAt == null, token);
            if (previous is not null)
            {
                previous.Revoke(now);
                Audit(id, actor, "convite_revogado", now, previous.Id);
                // Release the partial unique index before inserting a replacement.
                await database.SaveChangesAsync(token);
            }

            var bytes = RandomNumberGenerator.GetBytes(32);
            secret = Convert.ToHexStringLower(bytes);
            var invitation = SpaceInvitation.Issue(space, actor, recipient, Hash(bytes), displayName, role, now);
            database.Invitations.Add(invitation);
            Audit(id, actor, role == SpaceRole.Editor ? "convite_editor_emitido" : "convite_visualizador_emitido", now, invitation.Id);
            return CatalogResult.Done(invitation.Id);
        }, token);
        return new(result, secret);
    }

    public Task<CatalogResult> RevokeInvitationAsync(Guid actor, Guid space, Guid inviteId, CancellationToken token) =>
        ManageAsync(actor, space, async (_, now) =>
        {
            var invitation = await database.Invitations.SingleOrDefaultAsync(i => i.SpaceId == space && i.Id == inviteId, token);
            if (invitation is null) return new(CatalogOutcome.Missing);
            if (invitation.CanAccept(now))
            {
                invitation.Revoke(now);
                Audit(space, actor, "convite_revogado", now, inviteId);
            }
            return CatalogResult.Done(inviteId);
        }, token);

    public async Task<CatalogResult> AcceptAsync(Guid actor, string? secret, CancellationToken token, Guid? privateOwner = null)
    {
        var recipient = await ConfirmedEmailAsync(actor, token);
        return await RedeemAsync(secret, recipient, privateOwner, () => Task.FromResult<Guid?>(actor), token);
    }

    public Task<CatalogResult> RegisterGuestAsync(Guid owner, string secret, string address, string password,
        UserManager<ApplicationUser> users, CancellationToken token) =>
        RedeemAsync(secret, normalizer.NormalizeEmail(address), owner, async () =>
        {
            var guest = new ApplicationUser { Id = Guid.NewGuid(), Email = address, UserName = address, EmailConfirmed = true };
            try
            {
                return (await users.CreateAsync(guest, password)).Succeeded ? guest.Id : null;
            }
            catch (DbUpdateException error) when (error.InnerException is PostgresException
                { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "EmailIndex" or "UserNameIndex" })
            {
                return null;
            }
        }, token);

    private async Task<CatalogResult> RedeemAsync(string? secret, string? recipient, Guid? privateOwner,
        Func<Task<Guid?>> getGuest, CancellationToken token)
    {
        if (secret?.Length != TokenLength || !secret.All(Uri.IsHexDigit))
            return new(CatalogOutcome.Missing);
        var digest = Hash(Convert.FromHexString(secret));
        if (recipient is null) return new(CatalogOutcome.Missing);
        var now = clock.GetUtcNow();
        var spaceId = await database.Invitations.AsNoTracking().Where(i => i.TokenHash == digest &&
                i.Recipient == recipient && i.RevokedAt == null && i.AcceptedAt == null && i.ExpiresAt > now)
            .Select(i => (Guid?)i.SpaceId).SingleOrDefaultAsync(token);
        if (!spaceId.HasValue) return new(CatalogOutcome.Missing);

        await using var transaction = await database.Database.BeginTransactionAsync(token);
        var space = await access.LockSpaceAsync(spaceId.Value, token);
        if (space is not { Kind: SpaceKind.Family }) return new(CatalogOutcome.Missing);
        var invitation = await database.Invitations.SingleOrDefaultAsync(i => i.SpaceId == space.Id && i.TokenHash == digest, token);
        now = clock.GetUtcNow();
        if (invitation is null || !invitation.CanAccept(now) || invitation.Recipient != recipient)
            return new(CatalogOutcome.Missing);
        if (privateOwner is Guid owner && (invitation.IssuedBy != owner ||
            !await database.Memberships.AnyAsync(member => member.SpaceId == space.Id && member.IsActive &&
                member.UserId == owner && member.Role == SpaceRole.Owner, token)))
            return new(CatalogOutcome.Missing);

        var guest = await getGuest();
        if (guest is not Guid actor || await ConfirmedEmailAsync(actor, token) != recipient)
            return new(CatalogOutcome.Missing);
        var membership = await database.Memberships.FindAsync([space.Id, actor], token);
        if (membership?.IsActive == true) return new(CatalogOutcome.Missing);
        if (membership is null)
            database.Memberships.Add(SpaceMembership.Create(space, actor, invitation.Role, now, invitation.DisplayName));
        else
            membership.AcceptInvitation(invitation.Role, invitation.DisplayName ?? membership.DisplayName, now);

        invitation.Accept(actor, now);
        Audit(space.Id, actor, invitation.Role == SpaceRole.Editor ? "convite_aceito_editor" : "convite_aceito_visualizador", now, actor);
        await database.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
        return CatalogResult.Done(space.Id);
    }

    public Task<CatalogResult> ChangeRoleAsync(Guid actor, Guid space, Guid participant, SpaceRole role, CancellationToken token) =>
        ChangeParticipantAsync(actor, space, participant, (member, now) =>
        {
            if (!SpaceMembership.IsGuestRole(role))
                return Task.FromResult(CatalogResult.Invalid("Selecione Editor ou Visualizador."));
            if (member.ChangeGuestRole(role))
                Audit(space, actor, role == SpaceRole.Editor ? "participante_editor" : "participante_visualizador", now, participant);
            return Task.FromResult(CatalogResult.Done(participant));
        }, token);

    public Task<CatalogResult> RemoveAsync(Guid actor, Guid space, Guid participant, CancellationToken token) =>
        ChangeParticipantAsync(actor, space, participant, async (member, now) =>
        {
            member.Revoke(now);
            Audit(space, actor, "participante_removido", now, participant);
            var email = await database.Users.Where(user => user.Id == participant).Select(user => user.NormalizedEmail).SingleAsync(token);
            var pending = await database.Invitations.SingleOrDefaultAsync(i =>
                i.SpaceId == space && i.Recipient == email && i.RevokedAt == null && i.AcceptedAt == null, token);
            if (pending is not null)
            {
                pending.Revoke(now);
                Audit(space, actor, "convite_revogado", now, pending.Id);
            }
            return CatalogResult.Done(participant);
        }, token);

    public Task<CatalogResult> TransferAsync(Guid actor, Guid space, Guid participant, CancellationToken token) =>
        ChangeParticipantAsync(actor, space, participant, async (member, now) =>
        {
            var oldOwner = await database.Memberships.FindAsync([space, actor], token);
            oldOwner!.ReleaseOwnership();
            // The partial unique index allows only one active owner.
            await database.SaveChangesAsync(token);
            member.ReceiveOwnership();
            Audit(space, actor, "propriedade_transferida", now, participant);
            return CatalogResult.Done(participant);
        }, token);

    private Task<CatalogResult> ChangeParticipantAsync(Guid actor, Guid space, Guid participant,
        Func<SpaceMembership, DateTimeOffset, Task<CatalogResult>> change, CancellationToken token) =>
        ManageAsync(actor, space, async (_, now) =>
        {
            var member = await database.Memberships.FindAsync([space, participant], token);
            if (member is not { IsActive: true }) return new(CatalogOutcome.Missing);
            if (member.Role == SpaceRole.Owner) return CatalogResult.Invalid("O proprietário só pode mudar por transferência.");
            return await change(member, now);
        }, token);

    private async Task<CatalogResult> ManageAsync(Guid actor, Guid id, Func<FinancialSpace, DateTimeOffset, Task<CatalogResult>> change,
        CancellationToken token)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(token);
        var (space, allowed) = await access.LockForWriteAsync(actor, id, token, SpacePermission.ManageAccess);
        if (space is null) return new(CatalogOutcome.Missing);
        if (!allowed || space.Kind != SpaceKind.Family) return new(CatalogOutcome.Forbidden);
        var result = await change(space, clock.GetUtcNow());
        if (result.Outcome == CatalogOutcome.Success)
        {
            await database.SaveChangesAsync(token);
            await transaction.CommitAsync(token);
        }
        return result;
    }

    private Task<string?> ConfirmedEmailAsync(Guid actor, CancellationToken token) =>
        database.Users.AsNoTracking().Where(user => user.Id == actor && user.EmailConfirmed)
            .Select(user => user.NormalizedEmail).SingleOrDefaultAsync(token);

    private void Audit(Guid space, Guid actor, string action, DateTimeOffset now, Guid? resource = null) =>
        database.SpaceAuditEvents.Add(SpaceAuditEvent.Record(space, actor, action, now, resource));

    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}
