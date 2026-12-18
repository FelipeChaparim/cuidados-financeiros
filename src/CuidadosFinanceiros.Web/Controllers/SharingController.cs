using CuidadosFinanceiros.Domain.Spaces;
using CuidadosFinanceiros.Infrastructure.Finance;
using CuidadosFinanceiros.Infrastructure.Spaces;
using CuidadosFinanceiros.Web.Models;
using CuidadosFinanceiros.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace CuidadosFinanceiros.Web.Controllers;

[Route("espacos/{spaceId:guid}/configuracoes")]
public sealed class SharingController(SpaceAccess access, SpaceSharing sharing, SharingQueries queries, IOptions<EmailSettings> origins)
    : CatalogController(access)
{
    [HttpGet("participantes")]
    public async Task<IActionResult> Index([FromRoute] Guid spaceId, CancellationToken token)
    {
        var (context, error) = await OpenOwnerAsync(spaceId, token);
        return context is null ? error! : await PageAsync(context, new(), null, token);
    }

    [HttpGet("historico")]
    public async Task<IActionResult> History([FromRoute] Guid spaceId, [FromQuery(Name = "pagina")] int page, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, false, token);
        if (context is null) return error!;
        if (!SpaceMembership.RoleAllows(context.Space.Role, SpacePermission.ManageAccess)) return StatusCode(403);
        var history = await queries.HistoryAsync(context.UserId, spaceId, page, token);
        return history is null ? NotFound() : View(history);
    }

    [HttpPost("convites")]
    [EnableRateLimiting("convites")]
    public async Task<IActionResult> Invite([FromRoute] Guid spaceId, [Bind(Prefix = "Invitation")] InvitationForm form,
        CancellationToken token)
    {
        var (context, error) = await OpenOwnerAsync(spaceId, token);
        if (context is null) return error!;
        if (!ModelState.IsValid) return await PageAsync(context, form, null, token);
        var route = Url.Action(nameof(InvitationsController.Review), "Invitations")!;
        var origin = new Uri(origins.Value.PublicOrigin!, UriKind.Absolute);
        var issued = await sharing.InviteAsync(context.UserId, spaceId, form.Email, form.DisplayName, form.Role, token);
        if (issued.Token is null)
            return Rejection(issued.Result) ?? await PageAsync(context, form, null, token);

        var link = new UriBuilder(new Uri(origin, route)) { Fragment = issued.Token }.Uri.AbsoluteUri;
        ModelState.Clear();
        return await PageAsync(context, new(), link, token);
    }

    [HttpPost("convites/{id:guid}/revogar")]
    public Task<IActionResult> RevokeInvitation([FromRoute] Guid spaceId, [FromRoute] Guid id, CancellationToken token) =>
        ManageAsync(spaceId, (actor, ct) => sharing.RevokeInvitationAsync(actor, spaceId, id, ct), token);

    [HttpPost("participantes/{id:guid}/papel")]
    public Task<IActionResult> ChangeRole([FromRoute] Guid spaceId, [FromRoute] Guid id, [FromForm] SpaceRole role,
        CancellationToken token) =>
        ManageAsync(spaceId, (actor, ct) => sharing.ChangeRoleAsync(actor, spaceId, id, role, ct), token);

    [HttpPost("participantes/{id:guid}/remover")]
    public Task<IActionResult> Remove([FromRoute] Guid spaceId, [FromRoute] Guid id, [FromForm] bool confirmed, CancellationToken token) =>
        ManageAsync(spaceId, (actor, ct) => confirmed ? sharing.RemoveAsync(actor, spaceId, id, ct) :
            Task.FromResult(new CatalogResult(CatalogOutcome.Invalid, Error: "Confirme a remoção do participante.")), token);

    [HttpPost("participantes/{id:guid}/transferir")]
    public Task<IActionResult> Transfer([FromRoute] Guid spaceId, [FromRoute] Guid id, [FromForm] bool confirmed, CancellationToken token) =>
        ManageAsync(spaceId, (actor, ct) => confirmed ? sharing.TransferAsync(actor, spaceId, id, ct) :
            Task.FromResult(new CatalogResult(CatalogOutcome.Invalid, Error: "Confirme a transferência de propriedade.")), token,
            redirectToSettings: true);

    private async Task<IActionResult> ManageAsync(Guid spaceId, Func<Guid, CancellationToken, Task<CatalogResult>> change,
        CancellationToken token, bool redirectToSettings = false)
    {
        var (context, error) = await OpenOwnerAsync(spaceId, token);
        if (context is null) return error!;
        if (!ModelState.IsValid) return BadRequest();
        var outcome = await change(context.UserId, token);
        if (outcome.Outcome != CatalogOutcome.Success)
            return Rejection(outcome) ?? await PageAsync(context, new(), null, token);
        if (redirectToSettings)
            return RedirectToAction(nameof(SpacesController.Section), "Spaces", new { spaceId, section = "configuracoes" });
        return RedirectToAction(nameof(Index), new { spaceId });
    }

    private async Task<(CatalogSpace? Context, IActionResult? Error)> OpenOwnerAsync(Guid spaceId, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, false, token);
        if (context is null) return (null, error);
        if (context.Space.Kind != SpaceKind.Family || !SpaceMembership.RoleAllows(context.Space.Role, SpacePermission.ManageAccess))
            return (null, StatusCode(403));
        return (context, null);
    }

    private async Task<IActionResult> PageAsync(CatalogSpace context, InvitationForm form, string? link, CancellationToken token)
    {
        var data = await queries.ReadAsync(context.UserId, context.Id, token);
        return data is null ? NotFound() : View(nameof(Index), new SharingPage(data, form, link));
    }
}
