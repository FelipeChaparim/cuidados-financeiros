using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Domain.Spaces;
using CuidadosFinanceiros.Infrastructure.Finance;
using CuidadosFinanceiros.Infrastructure.Spaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace CuidadosFinanceiros.IntegrationTests;

public sealed class SpaceSharingTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    private const string AcceptRoute = "/convites/aceitar";
    private static readonly DateTimeOffset Now = new(2026, 4, 10, 15, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 4, 10);

    [PostgreSqlFact]
    public async Task FamilyRoutesEnforceRolesAndPreserveAuthorAfterRemoval()
    {
        using var app = await AppAsync(new SharingClock());
        using var ownerBrowser = app.NewBrowser();
        using var editorBrowser = app.NewBrowser();
        using var readerBrowser = app.NewBrowser();
        var owner = await ActivateAsync(app, ownerBrowser);
        var editor = await ActivateAsync(app, editorBrowser);
        var reader = await ActivateAsync(app, readerBrowser);
        var family = await CreateAsync(ownerBrowser, "Casa compartilhada");
        var settings = $"/espacos/{family}/configuracoes";
        var participants = settings + "/participantes";
        var history = settings + "/historico";
        var movements = $"/espacos/{family}/movimentacoes";

        Assert.Contains("Casa compartilhada", await PageAsync(ownerBrowser, "/espacos"));
        Assert.DoesNotContain("Casa compartilhada", await PageAsync(editorBrowser, "/espacos"));
        using var outsider = await editorBrowser.GetAsync(movements);
        Assert.Equal(HttpStatusCode.NotFound, outsider.StatusCode);
        var editorCode = await IssueAsync(ownerBrowser, participants, settings, editor.Email.ToUpperInvariant(), "Ana", SpaceRole.Editor);
        var readerCode = await IssueAsync(ownerBrowser, participants, settings, reader.Email, "Bruno", SpaceRole.Reader);
        var editorCsrf = await TestApplication.AntiforgeryAsync(editorBrowser, AcceptRoute);
        var readerCsrf = await TestApplication.AntiforgeryAsync(readerBrowser, AcceptRoute);
        using var noCsrf = await editorBrowser.PostAsync(AcceptRoute, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["code"] = editorCode
        }));
        Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);
        using var wrongRecipient = await AcceptAsync(readerBrowser, readerCsrf, editorCode);
        Assert.Equal(HttpStatusCode.NotFound, wrongRecipient.StatusCode);
        using var editorAccepted = await AcceptAsync(editorBrowser, editorCsrf, editorCode);
        Assert.Equal(HttpStatusCode.Redirect, editorAccepted.StatusCode);
        Assert.Equal($"/espacos/{family}", editorAccepted.Headers.Location?.OriginalString);
        using var replay = await AcceptAsync(editorBrowser, editorCsrf, editorCode);
        Assert.Equal(HttpStatusCode.NotFound, replay.StatusCode);
        using var readerAccepted = await AcceptAsync(readerBrowser, readerCsrf, readerCode);
        Assert.Equal(HttpStatusCode.Redirect, readerAccepted.StatusCode);

        var listing = await PageAsync(editorBrowser, "/espacos");
        Assert.Contains("Meu espaço", listing);
        Assert.Contains("Casa compartilhada", listing);
        using var editorAdmin = await editorBrowser.GetAsync(participants);
        Assert.Equal(HttpStatusCode.Forbidden, editorAdmin.StatusCode);
        using var readerAudit = await readerBrowser.GetAsync(history);
        Assert.Equal(HttpStatusCode.Forbidden, readerAudit.StatusCode);
        using var editorRename = await TestApplication.PostAsync(editorBrowser, $"/espacos/{family}/nome", editorCsrf,
            ("Rename.Name", "Nome indevido"));
        Assert.Equal(HttpStatusCode.Forbidden, editorRename.StatusCode);
        using var readerWrite = await readerBrowser.GetAsync(movements + "/nova");
        Assert.Equal(HttpStatusCode.Forbidden, readerWrite.StatusCode);

        var account = await CreateAccountAsync(app, editor.Id, family, "Conta familiar");
        var salary = await app.WithDatabaseAsync(db => db.Categories.Where(c => c.SpaceId == family && c.Kind == CategoryKind.Income)
            .OrderBy(c => c.Id).Select(c => c.Id).FirstAsync());
        var entry = new CashEntry(CashOperationKind.Income, account, null, salary,
            "Renda compartilhada", 80m, 0m, Today, Today, null);
        var movement = await RunAsync<MovementEngine, CatalogResult>(app, service => service.CreateAsync(editor.Id, family,
            Guid.NewGuid(), entry, CashStatus.Pending, null, false, default));
        Assert.Equal(CatalogOutcome.Success, movement.Outcome);
        var edit = await RunAsync<MovementEngine, CatalogResult>(app, service => service.EditAsync(owner.Id, family, movement.ResourceId!.Value,
            Guid.NewGuid(), 0, entry with { Amount = 90m }, null, default));
        Assert.Equal(CatalogOutcome.Success, edit.Outcome);

        var detail = movements + "/" + movement.ResourceId;
        var before = await PageAsync(readerBrowser, detail);
        Assert.Matches("Ana · [A-F0-9]{8}", before);
        Assert.Contains("Histórico de alterações", before);
        Assert.DoesNotContain(editor.Email, before, StringComparison.OrdinalIgnoreCase);
        using var alteredId = await editorBrowser.GetAsync($"/espacos/{editor.Personal}/movimentacoes/{movement.ResourceId}");
        Assert.Equal(HttpStatusCode.NotFound, alteredId.StatusCode);
        var invalidReference = await RunAsync<MovementEngine, CatalogResult>(app, service => service.CreateAsync(editor.Id, editor.Personal,
            Guid.NewGuid(), entry, CashStatus.Pending, null, false, default));
        Assert.NotEqual(CatalogOutcome.Success, invalidReference.Outcome);

        var ownerCsrf = await TestApplication.AntiforgeryAsync(ownerBrowser, participants);
        using var demote = await TestApplication.PostAsync(ownerBrowser, $"{participants}/{editor.Id}/papel", ownerCsrf, ("role", "3"));
        Assert.Equal(HttpStatusCode.Redirect, demote.StatusCode);
        using var editorNowReadOnly = await editorBrowser.GetAsync(movements + "/nova");
        Assert.Equal(HttpStatusCode.Forbidden, editorNowReadOnly.StatusCode);
        using var remove = await TestApplication.PostAsync(ownerBrowser, $"{participants}/{editor.Id}/remover", ownerCsrf, ("confirmed", "true"));
        Assert.Equal(HttpStatusCode.Redirect, remove.StatusCode);
        using var revoked = await editorBrowser.GetAsync(detail);
        Assert.Equal(HttpStatusCode.NotFound, revoked.StatusCode);
        using var revokedExport = await editorBrowser.GetAsync($"/espacos/{family}/relatorios/csv");
        Assert.Equal(HttpStatusCode.NotFound, revokedExport.StatusCode);
        Assert.DoesNotContain("Casa compartilhada", await PageAsync(editorBrowser, "/espacos"));
        Assert.Contains("Ana ·", await PageAsync(readerBrowser, detail));
        Assert.Contains("Removido em", await PageAsync(ownerBrowser, participants));
        var audit = await PageAsync(ownerBrowser, history);
        Assert.Contains("Participante removido", audit);
        Assert.Contains("Permissão alterada para visualizador", audit);
        Assert.DoesNotContain(editor.Email, audit, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(editorCode, audit);

        using var transfer = await TestApplication.PostAsync(ownerBrowser, $"{participants}/{reader.Id}/transferir", ownerCsrf, ("confirmed", "true"));
        Assert.Equal(HttpStatusCode.Redirect, transfer.StatusCode);
        using var noLongerOwner = await ownerBrowser.GetAsync(participants);
        Assert.Equal(HttpStatusCode.Forbidden, noLongerOwner.StatusCode);
        Assert.Contains("Propriedade transferida", await PageAsync(readerBrowser, history));
        Assert.Equal(reader.Id, await app.WithDatabaseAsync(db => db.Memberships.Where(m =>
            m.SpaceId == family && m.IsActive && m.Role == SpaceRole.Owner).Select(m => m.UserId).SingleAsync()));
    }

    [PostgreSqlFact]
    public async Task InviteIsHashedScopedExpiringAndSingleUseUnderConcurrency()
    {
        var clock = new SharingClock();
        using var app = await AppAsync(clock);
        using var ownerBrowser = app.NewBrowser();
        using var guestBrowser = app.NewBrowser();
        var owner = await ActivateAsync(app, ownerBrowser);
        var guestEmail = TestApplication.NewAddress();
        var activation = await app.RegisterAsync(guestBrowser, guestEmail);
        var guestId = Guid.Parse(TestApplication.ReadLink(activation).UserId);
        var family = await CreateAsync(ownerBrowser, "Casa principal");
        var other = await CreateAsync(ownerBrowser, "Outro espaço");
        Task<IssuedInvitation> Invite() => RunAsync<SpaceSharing, IssuedInvitation>(app,
            service => service.InviteAsync(owner.Id, family, guestEmail, "Convidado", SpaceRole.Reader, default));
        Task<CatalogResult> Accept(string code) => RunAsync<SpaceSharing, CatalogResult>(app,
            service => service.AcceptAsync(guestId, code, default));

        var first = await Invite();
        Assert.Equal(CatalogOutcome.Success, first.Result.Outcome);
        Assert.Equal(CatalogOutcome.Missing, (await Accept(first.Token!)).Outcome);
        var row = await app.WithDatabaseAsync(db => db.Invitations.AsNoTracking().SingleAsync(i => i.Id == first.Result.ResourceId));
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Convert.FromHexString(first.Token!))), row.TokenHash);
        Assert.NotEqual(first.Token, row.TokenHash);
        var csrf = await TestApplication.AntiforgeryAsync(guestBrowser, activation.PathAndQuery);
        using var activated = await TestApplication.ConfirmAsync(guestBrowser, activation, csrf);
        Assert.Contains("Conta confirmada", await TestApplication.HtmlAsync(activated));

        var foreignRevoke = await RunAsync<SpaceSharing, CatalogResult>(app, service =>
            service.RevokeInvitationAsync(owner.Id, other, row.Id, default));
        Assert.Equal(CatalogOutcome.Missing, foreignRevoke.Outcome);
        var personalInvite = await RunAsync<SpaceSharing, IssuedInvitation>(app, service =>
            service.InviteAsync(owner.Id, owner.Personal, guestEmail, null, SpaceRole.Reader, default));
        Assert.Equal(CatalogOutcome.Forbidden, personalInvite.Result.Outcome);

        var second = await Invite();
        Assert.Equal(CatalogOutcome.Missing, (await Accept(first.Token!)).Outcome);
        Assert.Equal(CatalogOutcome.Success, (await RunAsync<SpaceSharing, CatalogResult>(app,
            service => service.RevokeInvitationAsync(owner.Id, family, second.Result.ResourceId!.Value, default))).Outcome);
        Assert.Equal(CatalogOutcome.Missing, (await Accept(second.Token!)).Outcome);
        var expiring = await Invite();
        clock.Move(Now.AddDays(7));
        Assert.Equal(CatalogOutcome.Missing, (await Accept(expiring.Token!)).Outcome);

        var latest = await Invite();
        var outcomes = await Task.WhenAll(Accept(latest.Token!), Accept(latest.Token!));
        Assert.Single(outcomes, result => result.Outcome == CatalogOutcome.Success);
        Assert.Single(outcomes, result => result.Outcome == CatalogOutcome.Missing);
        Assert.Equal(1, await app.WithDatabaseAsync(db => db.Memberships.CountAsync(m => m.SpaceId == family && m.UserId == guestId)));

        Assert.Equal(CatalogOutcome.Success, (await RunAsync<SpaceSharing, CatalogResult>(app, service =>
            service.RemoveAsync(owner.Id, family, guestId, default))).Outcome);
        Assert.Equal(CatalogOutcome.Missing, (await Accept(latest.Token!)).Outcome);
        var renewal = await Invite();
        Assert.Equal(CatalogOutcome.Success, (await Accept(renewal.Token!)).Outcome);
        Assert.Equal(1, await app.WithDatabaseAsync(db => db.Memberships.CountAsync(m => m.SpaceId == family && m.UserId == guestId && m.IsActive)));
        Assert.Equal(1, await app.WithDatabaseAsync(db => db.SpaceAuditEvents.CountAsync(e =>
            e.SpaceId == family && e.Action == "participante_removido" && e.ResourceId == guestId)));
    }

    [PostgreSqlFact]
    public async Task QueuedFinancialWriteChecksMembershipAgainAfterSpaceLock()
    {
        using var app = await AppAsync(new SharingClock());
        using var ownerBrowser = app.NewBrowser();
        using var editorBrowser = app.NewBrowser();
        var owner = await ActivateAsync(app, ownerBrowser);
        var editor = await ActivateAsync(app, editorBrowser);
        var family = await CreateAsync(ownerBrowser, "Casa com concorrência");
        var invitation = await RunAsync<SpaceSharing, IssuedInvitation>(app,
            service => service.InviteAsync(owner.Id, family, editor.Email, null, SpaceRole.Editor, default));
        Assert.Equal(CatalogOutcome.Success, (await RunAsync<SpaceSharing, CatalogResult>(app, service =>
            service.AcceptAsync(editor.Id, invitation.Token, default))).Outcome);

        await app.WithDatabaseAsync(async db =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM espaco_financeiro WHERE id = {family} FOR UPDATE");
            var member = await db.Memberships.SingleAsync(m => m.SpaceId == family && m.UserId == editor.Id);
            member.Revoke(Now);
            await db.SaveChangesAsync();

            var write = RunAsync<AccountCatalog, CatalogResult>(app, service => service.CreateAsync(editor.Id, family,
                new AccountProfile("Tentativa durante revogação", AccountKind.Checking, null, FinanceColor.Green, FinanceIcon.Wallet),
                0m, Today, Guid.NewGuid(), default));
            bool waiting;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            do
            {
                waiting = await app.WithDatabaseAsync(observer => observer.Database.SqlQueryRaw<bool>("""
                    SELECT EXISTS (
                        SELECT 1 FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'
                        AND query LIKE '%espaco_financeiro%FOR UPDATE%'
                    ) AS "Value"
                    """).SingleAsync(timeout.Token));
                if (!waiting) await Task.Delay(35, timeout.Token);
            } while (!waiting);

            await transaction.CommitAsync();
            Assert.Equal(CatalogOutcome.Missing, (await write.WaitAsync(TimeSpan.FromSeconds(10))).Outcome);
            return true;
        });
        Assert.False(await app.WithDatabaseAsync(db => db.FinancialAccounts.AnyAsync(a => a.SpaceId == family)));
    }

    private async Task<TestApplication> AppAsync(TimeProvider clock)
    {
        var app = new TestApplication(database.ConnectionString, clock: clock);
        try
        {
            await app.WithDatabaseAsync(async db => { await db.Database.MigrateAsync(); return true; });
            return app;
        }
        catch { app.Dispose(); throw; }
    }

    private static async Task<User> ActivateAsync(TestApplication app, HttpClient browser)
    {
        var email = TestApplication.NewAddress();
        var user = await app.ActivateAsync(browser, email);
        using var login = await TestApplication.LoginAsync(browser, email);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        var personal = await app.WithDatabaseAsync(db => db.FinancialSpaces.Where(s => s.PersonalOwnerId == user).Select(s => s.Id).SingleAsync());
        return new(user, email, personal);
    }

    private static async Task<Guid> CreateAsync(HttpClient browser, string name)
    {
        using var created = await TestApplication.SubmitAsync(browser, "/espacos/novo", ("Name", name));
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        return Guid.Parse(created.Headers.Location!.OriginalString.Split('/')[2]);
    }

    private static async Task<string> IssueAsync(HttpClient browser, string management, string settings,
        string email, string name, SpaceRole role)
    {
        var csrf = await TestApplication.AntiforgeryAsync(browser, management);
        using var response = await TestApplication.PostAsync(browser, settings + "/convites", csrf,
            ("Invitation.Email", email), ("Invitation.DisplayName", name), ("Invitation.Role", ((int)role).ToString()));
        var page = await TestApplication.HtmlAsync(response);
        Assert.True(response.Headers.CacheControl is { NoStore: true });
        var link = Regex.Match(page, "https://localhost/convites/aceitar#([a-f0-9]{64})");
        Assert.True(link.Success, "O link seguro de convite não apareceu na página.");
        Assert.DoesNotContain(email, page, StringComparison.OrdinalIgnoreCase);
        return link.Groups[1].Value;
    }

    private static Task<HttpResponseMessage> AcceptAsync(HttpClient browser, string csrf, string code) =>
        TestApplication.PostAsync(browser, AcceptRoute, csrf, ("code", code));

    private static async Task<string> PageAsync(HttpClient browser, string route)
    {
        using var response = await browser.GetAsync(route);
        return await TestApplication.HtmlAsync(response);
    }

    private static async Task<Guid> CreateAccountAsync(TestApplication app, Guid actor, Guid space, string name)
    {
        var result = await RunAsync<AccountCatalog, CatalogResult>(app, service => service.CreateAsync(actor, space,
            new AccountProfile(name, AccountKind.Checking, null, FinanceColor.Green, FinanceIcon.Wallet),
            0m, Today, Guid.NewGuid(), default));
        Assert.Equal(CatalogOutcome.Success, result.Outcome);
        return result.ResourceId!.Value;
    }

    private static async Task<TResult> RunAsync<T, TResult>(TestApplication app, Func<T, Task<TResult>> action) where T : notnull
    {
        await using var scope = app.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<T>());
    }

    private sealed record User(Guid Id, string Email, Guid Personal);

    private sealed class SharingClock : TimeProvider
    {
        private long ticks = Now.UtcTicks;
        public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref ticks), TimeSpan.Zero);
        public void Move(DateTimeOffset time) => Interlocked.Exchange(ref ticks, time.UtcTicks);
    }
}
