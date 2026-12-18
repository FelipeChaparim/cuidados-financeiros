using System.Security.Claims;
using CuidadosFinanceiros.Infrastructure.Finance;
using CuidadosFinanceiros.Infrastructure.Spaces;
using CuidadosFinanceiros.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CuidadosFinanceiros.Web.Controllers;

[Authorize]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public abstract class CatalogController(SpaceAccess access) : Controller
{
    protected async Task<(CatalogSpace? Context, IActionResult? Error)> OpenSpaceAsync(Guid spaceId, bool write,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId))
            return (null, Challenge());
        var space = await access.FindAsync(actorId, spaceId, cancellationToken);
        if (space is null)
            return (null, NotFound());

        var context = new CatalogSpace(actorId, space);
        return write && !context.CanWrite ? (null, StatusCode(StatusCodes.Status403Forbidden)) : (context, null);
    }

    protected IActionResult? Rejection(CatalogResult result)
    {
        if (result.Outcome == CatalogOutcome.Missing)
            return NotFound();
        if (result.Outcome == CatalogOutcome.Forbidden)
            return StatusCode(StatusCodes.Status403Forbidden);
        if (result.Outcome == CatalogOutcome.Conflict)
            Response.StatusCode = StatusCodes.Status409Conflict;

        ModelState.AddModelError("", result.Error ?? "Não foi possível concluir a alteração.");
        return null;
    }
}
