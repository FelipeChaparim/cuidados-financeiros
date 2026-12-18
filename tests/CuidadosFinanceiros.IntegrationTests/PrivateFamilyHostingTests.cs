using System.Net;
using System.Text.RegularExpressions;
using CuidadosFinanceiros.Domain.Spaces;
using CuidadosFinanceiros.Infrastructure.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace CuidadosFinanceiros.IntegrationTests;

public sealed class PrivateFamilyHostingTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    [PostgreSqlFact]
    public async Task GuestRegistersByInvitationAndOnlySeesTheFamilySpace()
    {
        var ownerId = Guid.NewGuid();
        var address = TestApplication.NewAddress();
        var guestAddress = TestApplication.NewAddress();
        using var initial = new TestApplication(database.ConnectionString);
        Guid personalId;
        await using (var scope = initial.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<Infrastructure.Persistence.ApplicationDbContext>();
            await db.Database.MigrateAsync();
            Assert.True(await scope.ServiceProvider.GetRequiredService<AccountActivation>()
                .ProvisionOwnerAsync(ownerId, address, TestApplication.Password, default));
            personalId = await db.FinancialSpaces.Where(s => s.PersonalOwnerId == ownerId).Select(s => s.Id).SingleAsync();
        }
        using var app = initial.WithWebHostBuilder(builder => builder
            .UseSetting("PrivateAccess:OwnerId", ownerId.ToString())
            .UseSetting("PrivateAccess:FamilyInvites", "true"));
        HttpClient Browser() => app.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false
        });
        using var owner = Browser();
        using var guest = Browser();
        using var login = await TestApplication.LoginAsync(owner, address);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        using var space = await TestApplication.SubmitAsync(owner, "/espacos/novo", ("Name", "Família de teste"));
        Assert.Equal(HttpStatusCode.Redirect, space.StatusCode);
        var familyId = Guid.Parse(space.Headers.Location!.OriginalString.Split('/')[2]);
        var settings = $"/espacos/{familyId}/configuracoes";
        var csrf = await TestApplication.AntiforgeryAsync(owner, settings + "/participantes");
        using var invite = await TestApplication.PostAsync(owner, settings + "/convites", csrf,
            ("Invitation.Email", guestAddress), ("Invitation.Role", ((int)SpaceRole.Reader).ToString()));
        var code = Regex.Match(await TestApplication.HtmlAsync(invite), "#([a-f0-9]{64})").Groups[1].Value;
        Assert.NotEmpty(code);
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync("/conta/cadastro")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await TestApplication.PostAsync(owner, $"/espacos/{personalId}/configuracoes/convites", csrf,
                ("Invitation.Email", guestAddress), ("Invitation.Role", ((int)SpaceRole.Reader).ToString()))).StatusCode);

        var guestCsrf = await TestApplication.AntiforgeryAsync(guest, "/convites/aceitar");
        Task<HttpResponseMessage> Register(string email) => TestApplication.PostAsync(guest, "/convites/aceitar/cadastro", guestCsrf,
            ("Code", code), ("Email", email), ("Password", TestApplication.Password), ("ConfirmPassword", TestApplication.Password));
        Assert.Equal(HttpStatusCode.BadRequest, (await guest.PostAsync("/convites/aceitar/cadastro", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Register(TestApplication.NewAddress())).StatusCode);
        using var joined = await Register(guestAddress);
        Assert.Equal(HttpStatusCode.Redirect, joined.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Register(guestAddress)).StatusCode);
        using var guestLogin = await TestApplication.LoginAsync(guest, guestAddress);
        Assert.Equal(HttpStatusCode.Redirect, guestLogin.StatusCode);
        var list = await guest.GetStringAsync("/espacos");
        Assert.Contains("Família de teste", WebUtility.HtmlDecode(list));
        Assert.DoesNotContain(personalId.ToString(), list);
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync($"/espacos/{personalId}/contas")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await guest.GetAsync("/espacos/novo")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await guest.GetAsync(settings + "/participantes")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await guest.GetAsync($"/espacos/{familyId}/relatorios")).StatusCode);

        var guestId = await initial.WithDatabaseAsync(db => db.Users.Where(u => u.Email == guestAddress).Select(u => u.Id).SingleAsync());
        using var removed = await TestApplication.PostAsync(owner, settings + $"/participantes/{guestId}/remover", csrf,
            ("confirmed", "true"));
        Assert.Equal(HttpStatusCode.Redirect, removed.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await guest.GetAsync($"/espacos/{familyId}/relatorios")).StatusCode);
        using var rejectedLogin = await TestApplication.LoginAsync(guest, guestAddress);
        Assert.Contains("Não foi possível entrar", await TestApplication.HtmlAsync(rejectedLogin));
        using var replacement = await TestApplication.PostAsync(owner, settings + "/convites", csrf,
            ("Invitation.Email", guestAddress), ("Invitation.Role", ((int)SpaceRole.Reader).ToString()));
        code = Regex.Match(await TestApplication.HtmlAsync(replacement), "#([a-f0-9]{64})").Groups[1].Value;
        Assert.NotEmpty(code);
        using var rejoined = await Register(guestAddress);
        Assert.Equal(HttpStatusCode.Redirect, rejoined.StatusCode);
        Assert.Equal(1, await initial.WithDatabaseAsync(db => db.Users.CountAsync(u => u.Email == guestAddress)));
    }
}
