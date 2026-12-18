using System.Security.Claims;
using CuidadosFinanceiros.Infrastructure.Finance;
using CuidadosFinanceiros.Infrastructure.Spaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CuidadosFinanceiros.Web.Controllers;

[Route("convites/aceitar")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class InvitationsController(SpaceSharing sharing) : Controller
{
    [AllowAnonymous, HttpGet("")]
    public IActionResult Review() => View();

    [Authorize, HttpPost("")]
    [EnableRateLimiting("convites")]
    public async Task<IActionResult> Accept([FromForm] string? code, CancellationToken token)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor)) return Challenge();
        var result = await sharing.AcceptAsync(actor, code, token);
        if (result.Outcome == CatalogOutcome.Success)
            return RedirectToAction(nameof(SpacesController.Details), "Spaces", new { spaceId = result.ResourceId });

        Response.StatusCode = StatusCodes.Status404NotFound;
        ViewData["InvitationUnavailable"] = true;
        return View(nameof(Review));
    }
}
