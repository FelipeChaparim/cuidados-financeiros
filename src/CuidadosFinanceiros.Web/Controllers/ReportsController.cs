using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Infrastructure.Finance;
using CuidadosFinanceiros.Infrastructure.Spaces;
using CuidadosFinanceiros.Web.Models;
using CuidadosFinanceiros.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace CuidadosFinanceiros.Web.Controllers;

[Route("espacos/{spaceId:guid}/relatorios")]
public sealed class ReportsController(SpaceAccess access, FinancialReportQueries reports) : CatalogController(access)
{
    [HttpGet("")]
    public async Task<IActionResult> Index([FromRoute] Guid spaceId, [FromQuery] ReportSearch search,
        [FromQuery] int pagina, [FromQuery] int parcelasPagina, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, false, token);
        if (context is null) return error!;
        if (!ModelState.IsValid) return BadRequest();
        try
        {
            var data = await reports.ReadAsync(context.UserId, spaceId, search.Filter(), export: false, token);
            return data is null ? NotFound() : View(new ReportPage(context, data, ClampPage(pagina, data.Facts.Count),
                ClampPage(parcelasPagina, data.Installments.Count)));
        }
        catch (CatalogRuleException exception) { return BadRequest(exception.Message); }
    }

    [HttpGet("csv")]
    public Task<IActionResult> Csv([FromRoute] Guid spaceId, [FromQuery] ReportSearch search, [FromQuery(Name = "aba")] ReportExportSection section,
        CancellationToken token) =>
        ExportAsync(spaceId, search, section == 0 ? ReportExportSection.Entries : section, false, token);

    [HttpGet("excel")]
    public Task<IActionResult> Excel([FromRoute] Guid spaceId, [FromQuery] ReportSearch search, CancellationToken token) =>
        ExportAsync(spaceId, search, ReportExportSection.Entries, true, token);

    private async Task<IActionResult> ExportAsync(Guid spaceId, ReportSearch search, ReportExportSection section, bool excel,
        CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, false, token);
        if (context is null) return error!;
        if (!ModelState.IsValid || !Enum.IsDefined(section)) return BadRequest();
        try
        {
            var data = await reports.ReadAsync(context.UserId, spaceId, search.Filter(), export: true, token);
            if (data is null) return NotFound();
            var tag = $"relatorio-{data.Filter.From:yyyy-MM-dd}-{data.Filter.To:yyyy-MM-dd}";
            return excel
                ? File(FinancialReportExport.Excel(data), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", tag + ".xlsx")
                : File(FinancialReportExport.Csv(data, section), "text/csv; charset=utf-8", tag + ".csv");
        }
        catch (CatalogRuleException exception) { return BadRequest(exception.Message); }
    }

    private static int ClampPage(int page, int count) =>
        Math.Clamp(page, 1, Math.Max(1, (count + ReportPage.PageSize - 1) / ReportPage.PageSize));
}
