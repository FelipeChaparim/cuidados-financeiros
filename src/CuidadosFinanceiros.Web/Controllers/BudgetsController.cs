using CuidadosFinanceiros.Infrastructure.Finance;
using CuidadosFinanceiros.Infrastructure.Spaces;
using CuidadosFinanceiros.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace CuidadosFinanceiros.Web.Controllers;

[Route("espacos/{spaceId:guid}/orcamentos")]
public sealed class BudgetsController(SpaceAccess access, BudgetService budgets, TimeProvider clock) : CatalogController(access)
{
    [HttpGet("")]
    public async Task<IActionResult> Index([FromRoute] Guid spaceId, [FromQuery(Name = "periodo")] string? period, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, false, token);
        if (context is null) return error!;
        if (period is null)
        {
            var today = FinancialDates.LocalDate(clock.GetUtcNow(), context.Space.TimeZone);
            return await IndexAsync(context, new(today.Year, today.Month, 1), token);
        }
        return PlanningUi.TryMonth(period, out var month) ? await IndexAsync(context, month, token) : BadRequest();
    }

    [HttpGet("limite")]
    public async Task<IActionResult> Editor([FromRoute] Guid spaceId, [FromQuery(Name = "periodo")] string? period,
        [FromQuery(Name = "categoria")] Guid? category, [FromQuery] bool editar, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, token);
        if (context is null) return error!;
        if (!ModelState.IsValid || !PlanningUi.TryMonth(period, out var month)) return BadRequest();
        var data = await budgets.ReadAsync(context.UserId, spaceId, month, token);
        if (data is null) return NotFound();
        var item = editar ? data.Items.SingleOrDefault(i => i.CategoryId == category) : null;
        if (editar && item is null) return NotFound();
        return View(new BudgetEditor(context, data, new BudgetForm
        {
            Month = PlanningUi.MonthInput(month), CategoryId = item?.CategoryId, Version = item?.Version ?? 0,
            Amount = item is null ? "" : PlanningUi.MoneyInput(item.Usage.Limit), RequestKey = Guid.NewGuid()
        }));
    }

    [HttpPost("limite")]
    public async Task<IActionResult> Save([FromRoute] Guid spaceId, [Bind(Prefix = "Form")] BudgetForm form, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, token);
        if (context is null) return error!;
        if (!PlanningUi.TryMonth(form.Month, out var month)) return BadRequest();
        if (!FinanceUi.TryMoney(form.Amount, out var amount))
            ModelState.AddModelError("Form.Amount", "Informe o limite em reais.");
        if (ModelState.IsValid)
        {
            var result = await budgets.SetLimitAsync(context.UserId, spaceId, month, form.CategoryId, form.RequestKey, form.Version, amount, token);
            if (result.Outcome == CatalogOutcome.Success)
                return RedirectToAction(nameof(Index), new { spaceId, periodo = PlanningUi.MonthInput(month) });
            if (Rejection(result) is { } rejected) return rejected;
        }
        var data = await budgets.ReadAsync(context.UserId, spaceId, month, token);
        return data is null ? NotFound() : View(nameof(Editor), new BudgetEditor(context, data, form));
    }

    [HttpPost("replicar")]
    public async Task<IActionResult> Replicate([FromRoute] Guid spaceId, [FromForm] string periodo, [FromForm] Guid key,
        CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, token);
        if (context is null) return error!;
        if (!ModelState.IsValid || !PlanningUi.TryMonth(periodo, out var month)) return BadRequest();
        var result = await budgets.ReplicateAsync(context.UserId, spaceId, month, key, token);
        if (result.Outcome == CatalogOutcome.Success)
            return RedirectToAction(nameof(Index), new { spaceId, periodo });
        if (Rejection(result) is { } rejected) return rejected;
        return await IndexAsync(context, month, token);
    }

    private async Task<IActionResult> IndexAsync(CatalogSpace context, DateOnly month, CancellationToken token)
    {
        var data = await budgets.ReadAsync(context.UserId, context.Id, month, token);
        return data is null ? NotFound() : View(nameof(Index), new BudgetsPage(context, data));
    }
}
