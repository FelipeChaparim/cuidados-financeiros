using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Domain.Spaces;
using CuidadosFinanceiros.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace CuidadosFinanceiros.IntegrationTests;

public sealed class CatalogMigrationTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    [PostgreSqlFact]
    public async Task MigrationBackfillsExistingSpacesAndKeepsTheirIdentity()
    {
        using var app = new TestApplication(database.ConnectionString);
        var now = DateTimeOffset.UtcNow;
        var ownerId = Guid.NewGuid();
        var personal = FinancialSpace.CreatePersonal(ownerId, now);
        await app.WithDatabaseAsync(async db =>
        {
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync("20261210225742_InitialIdentityAndSpaces");
            var email = TestApplication.NewAddress();
            db.Users.Add(new ApplicationUser { Id = ownerId, Email = email, NormalizedEmail = email.ToUpperInvariant(),
                UserName = email, NormalizedUserName = email.ToUpperInvariant(), EmailConfirmed = true });
            db.FinancialSpaces.Add(personal);
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO associacao (espaco_id, usuario_id, papel, ativo, associado_em)
                VALUES ({personal.Id}, {ownerId}, {(int)SpaceRole.Owner}, TRUE, {now})
                """);

            await migrator.MigrateAsync("20261210234602_FinancialCatalogsAndCashLedger");
            var account = FinancialAccount.Create(personal.Id, "Conta existente", AccountKind.Checking, null,
                FinanceColor.Green, FinanceIcon.Wallet, now);
            db.FinancialAccounts.Add(account);
            await db.SaveChangesAsync();
            var opening = Guid.NewGuid();
            var adjustment = Guid.NewGuid();
            var past = new DateOnly(2026, 1, 2);
            var hash = new string('A', 64);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO operacao (espaco_id, id, conta_id, tipo, valor, justificativa, data_efetiva, registrado_em, autor_id, chave_solicitacao, hash_solicitacao)
                VALUES ({personal.Id}, {opening}, {account.Id}, 1, 100.20, NULL, {past}, {now}, {ownerId}, {Guid.NewGuid()}, {hash}),
                       ({personal.Id}, {adjustment}, {account.Id}, 2, -5.10, 'Conferência anterior', {past}, {now}, {ownerId}, {Guid.NewGuid()}, {hash});
                INSERT INTO movimento_caixa (espaco_id, id, operacao_id, conta_id, componente, valor, data_efetiva)
                VALUES ({personal.Id}, {Guid.NewGuid()}, {opening}, {account.Id}, 1, 100.20, {past}),
                       ({personal.Id}, {Guid.NewGuid()}, {adjustment}, {account.Id}, 1, -5.10, {past});
                """);

            await db.Database.MigrateAsync();
            await db.Database.MigrateAsync();
            var categories = await db.Categories.AsNoTracking().Where(c => c.SpaceId == personal.Id).OrderBy(c => c.NameKey).ToListAsync();
            var expected = DefaultCategories.ForSpace(personal.Id, now).OrderBy(c => c.NameKey).Select(Describe).ToArray();
            Assert.Equal(expected, categories.OrderBy(c => c.NameKey).Select(Describe).ToArray());
            var member = await db.Memberships.SingleAsync(m => m.SpaceId == personal.Id && m.UserId == ownerId);
            Assert.True(member.IsActive);
            Assert.Equal(SpaceRole.Owner, member.Role);
            Assert.Null(member.DisplayName);
            var previousAdjustment = await db.CashOperations.SingleAsync(o => o.SpaceId == personal.Id && o.Id == adjustment);
            Assert.Equal(CashStatus.Realized, previousAdjustment.Status);
            Assert.Equal(past, previousAdjustment.Competence);
            Assert.Equal("Conferência anterior", previousAdjustment.Notes);
            Assert.Equal(95.10m, await db.CashMovements.Where(m => m.SpaceId == personal.Id && m.AccountId == account.Id).SumAsync(m => m.Amount));
            Assert.False(db.Database.HasPendingModelChanges());
            return true;
        });
    }

    private static object Describe(FinancialCategory category) => new
    {
        category.Name, category.NameKey, category.Kind, category.Color, category.Icon, category.IsEssential, category.IsPreset
    };
}
