using System.Security.Claims;
using CuidadosFinanceiros.Infrastructure.Finance;
using CuidadosFinanceiros.Infrastructure.Identity;
using CuidadosFinanceiros.Infrastructure.Spaces;
using CuidadosFinanceiros.Web.Models;
using CuidadosFinanceiros.Web.Setup;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CuidadosFinanceiros.Web.Controllers;

[Route("convites/aceitar")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class InvitationsController(SpaceSharing sharing, PrivateAccess access,
    UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn) : Controller
{
    [AllowAnonymous, HttpGet("")]
    public IActionResult Review() => View(new InvitationRegistrationForm());

    [AllowAnonymous, HttpPost("cadastro"), EnableRateLimiting("convites")]
    public async Task<IActionResult> RegisterGuest(InvitationRegistrationForm form, CancellationToken token)
    {
        if (!access.FamilyInvites || access.OwnerId is not Guid owner) return NotFound();
        if (User.Identity?.IsAuthenticated == true) return StatusCode(StatusCodes.Status403Forbidden);
        if (!ModelState.IsValid) return View(nameof(Review), form);

        var address = form.Email.Trim();
        var existing = await users.FindByEmailAsync(address);
        var result = existing is null
            ? await sharing.RegisterGuestAsync(owner, form.Code, address, form.Password, users, token)
            : (await signIn.CheckPasswordSignInAsync(existing, form.Password, lockoutOnFailure: true)).Succeeded
                ? await sharing.AcceptAsync(existing.Id, form.Code, token, owner)
                : new CatalogResult(CatalogOutcome.Missing);

        if (result.Outcome == CatalogOutcome.Success)
            return RedirectToAction(nameof(AccountController.Login), "Account",
                new { returnUrl = Url.Action(nameof(SpacesController.Details), "Spaces", new { spaceId = result.ResourceId }) });
        Response.StatusCode = StatusCodes.Status404NotFound;
        ModelState.AddModelError("", "Confira o código, o e-mail e a senha. Se o convite expirou, peça outro ao proprietário.");
        return View(nameof(Review), form);
    }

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
        return View(nameof(Review), new InvitationRegistrationForm());
    }
}
