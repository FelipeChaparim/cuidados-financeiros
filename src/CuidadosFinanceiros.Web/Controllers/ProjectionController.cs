using CuidadosFinanceiros.Infrastructure.Finance;
using CuidadosFinanceiros.Infrastructure.Spaces;
using CuidadosFinanceiros.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace CuidadosFinanceiros.Web.Controllers;

[Route("espacos/{spaceId:guid}/projecao")]
public sealed class ProjectionController(SpaceAccess access, ProjectionQueries queries) : CatalogController(access)
{
    [HttpGet("")]
    public async Task<IActionResult> Index([FromRoute] Guid spaceId, [FromQuery(Name = "conta")] Guid[] selection,
        [FromQuery(Name = "meses")] int months = 3, [FromQuery(Name = "visao")] string? view = null, CancellationToken token = default)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, false, token);
        if (context is null) return error!;
        if (!ModelState.IsValid || months is not (3 or 6 or 12) || view is not (null or "diaria" or "mensal")) return BadRequest();
        var projection = await queries.CalculateAsync(context.UserId, spaceId, selection, token, months);
        return projection is null ? NotFound() : View(new ProjectionPage(context, projection, selection, months, view == "mensal",
            ProjectionSummary.ByMonth(projection), ProjectionSummary.Deficits(projection.Days)));
    }
}
