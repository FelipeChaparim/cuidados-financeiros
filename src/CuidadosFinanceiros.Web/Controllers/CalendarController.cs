using System.Globalization;
using CuidadosFinanceiros.Infrastructure.Finance;
using CuidadosFinanceiros.Infrastructure.Spaces;
using CuidadosFinanceiros.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace CuidadosFinanceiros.Web.Controllers;

[Route("espacos/{spaceId:guid}/calendario")]
public sealed class CalendarController(SpaceAccess access, CalendarQueries queries) : CatalogController(access)
{
    [HttpGet("")]
    public async Task<IActionResult> Index([FromRoute] Guid spaceId, [FromQuery(Name = "periodo")] string? period,
        [FromQuery(Name = "visao")] string? view, [FromQuery(Name = "conta")] Guid? account,
        [FromQuery(Name = "categoria")] Guid? category, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, false, token);
        if (context is null) return error!;
        if (!ModelState.IsValid || view is not (null or "mes" or "lista")) return BadRequest();
        DateOnly? month = null;
        if (!string.IsNullOrEmpty(period))
        {
            if (!DateOnly.TryParseExact(period + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var selected))
                return BadRequest();
            month = selected;
        }

        var calendar = await queries.ReadAsync(context.UserId, spaceId, month, account, category, token);
        return calendar is null ? NotFound() : View(new CalendarPage(context, calendar, account, category, view == "lista"));
    }
}
