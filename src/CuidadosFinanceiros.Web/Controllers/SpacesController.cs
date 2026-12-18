using System.Globalization;
using CuidadosFinanceiros.Domain.Spaces;
using CuidadosFinanceiros.Infrastructure.Finance;
using CuidadosFinanceiros.Infrastructure.Identity;
using CuidadosFinanceiros.Infrastructure.Spaces;
using CuidadosFinanceiros.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace CuidadosFinanceiros.Web.Controllers;

[Authorize]
[Route("espacos")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class SpacesController(SpaceAccess spaces, UserManager<ApplicationUser> users, DashboardQueries dashboard,
    SpaceSharing sharing) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(users.GetUserId(User), out var userId))
            return Challenge();

        return View(await spaces.ListAsync(userId, cancellationToken));
    }

    [HttpGet("novo")]
    public IActionResult Create() => View(new RenameSpaceForm());

    [HttpPost("novo")]
    public async Task<IActionResult> Create(RenameSpaceForm form, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(users.GetUserId(User), out var actor)) return Challenge();
        if (!ModelState.IsValid) return View(form);
        var result = await sharing.CreateAsync(actor, form.Name, cancellationToken);
        if (result.Outcome == CatalogOutcome.Success)
            return RedirectToAction(nameof(Section), new { spaceId = result.ResourceId, section = "configuracoes" });
        if (result.Outcome == CatalogOutcome.Forbidden) return StatusCode(403);
        ModelState.AddModelError("", result.Error!);
        return View(form);
    }

    [HttpGet("{spaceId:guid}")]
    public async Task<IActionResult> Details([FromRoute] Guid spaceId, [FromQuery(Name = "periodo")] string? period,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(users.GetUserId(User), out var userId))
            return Challenge();
        DateOnly? selected = null;
        if (!string.IsNullOrEmpty(period))
        {
            if (!DateOnly.TryParseExact(period + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                return BadRequest();
            selected = date;
        }
        var result = await dashboard.ReadAsync(userId, spaceId, selected, cancellationToken);
        return result is null ? NotFound() : View("Dashboard", new DashboardPage(new CatalogSpace(userId, result.Space), result));
    }

    [HttpGet("{spaceId:guid}/interface/{section}")]
    public Task<IActionResult> Section([FromRoute] Guid spaceId, [FromRoute] string section, CancellationToken cancellationToken) =>
        OpenSectionAsync(spaceId, section, cancellationToken);

    private async Task<IActionResult> OpenSectionAsync(Guid spaceId, string section, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(users.GetUserId(User), out var userId))
            return Challenge();

        var space = await spaces.FindAsync(userId, spaceId, cancellationToken);
        if (space is null || WorkspaceNavigation.Find(section) is null)
            return NotFound();

        return section switch
        {
            WorkspaceNavigation.Overview => RedirectToAction(nameof(Details), new { spaceId }),
            WorkspaceNavigation.Movements => RedirectToAction(nameof(MovementsController.Index), "Movements", new { spaceId }),
            WorkspaceNavigation.Accounts => RedirectToAction(nameof(FinancialAccountsController.Index), "FinancialAccounts", new { spaceId }),
            WorkspaceNavigation.Cards => RedirectToAction(nameof(CardsController.Index), "Cards", new { spaceId }),
            WorkspaceNavigation.Categories => RedirectToAction(nameof(CategoriesController.Index), "Categories", new { spaceId }),
            WorkspaceNavigation.Calendar => RedirectToAction(nameof(CalendarController.Index), "Calendar", new { spaceId }),
            WorkspaceNavigation.Recurrences => RedirectToAction(nameof(RecurrencesController.Index), "Recurrences", new { spaceId }),
            WorkspaceNavigation.Projection => RedirectToAction(nameof(ProjectionController.Index), "Projection", new { spaceId }),
            WorkspaceNavigation.Budgets => RedirectToAction(nameof(BudgetsController.Index), "Budgets", new { spaceId }),
            WorkspaceNavigation.Goals => RedirectToAction(nameof(GoalsController.Index), "Goals", new { spaceId }),
            WorkspaceNavigation.Reports => RedirectToAction(nameof(ReportsController.Index), "Reports", new { spaceId }),
            _ => View(nameof(Details), new SpaceDetails(space, new RenameSpaceForm { Name = space.Name }, section))
        };
    }

    [HttpPost("{spaceId:guid}/nome")]
    public async Task<IActionResult> Rename([FromRoute] Guid spaceId, [Bind(Prefix = "Rename")] RenameSpaceForm form,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(users.GetUserId(User), out var userId))
            return Challenge();

        if (!ModelState.IsValid)
        {
            var space = await spaces.FindAsync(userId, spaceId, cancellationToken);
            return space?.Role switch
            {
                null => NotFound(),
                SpaceRole.Reader or SpaceRole.Editor => StatusCode(StatusCodes.Status403Forbidden),
                _ => View(nameof(Details), new SpaceDetails(space, form, "configuracoes"))
            };
        }

        return (await spaces.RenameAsync(userId, spaceId, form.Name, cancellationToken)) switch
        {
            SpaceUpdate.Updated => RedirectToAction(nameof(Details), new { spaceId }),
            SpaceUpdate.Forbidden => StatusCode(StatusCodes.Status403Forbidden),
            _ => NotFound()
        };
    }
}
