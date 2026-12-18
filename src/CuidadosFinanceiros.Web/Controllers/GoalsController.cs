using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Infrastructure.Finance;
using CuidadosFinanceiros.Infrastructure.Spaces;
using CuidadosFinanceiros.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace CuidadosFinanceiros.Web.Controllers;

[Route("espacos/{spaceId:guid}/metas-financeiras")]
public sealed class GoalsController(SpaceAccess access, GoalService goals, AccountCatalog accounts, TimeProvider clock)
    : CatalogController(access)
{
    [HttpGet("")]
    public async Task<IActionResult> Index([FromRoute] Guid spaceId, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, false, token);
        return context is null ? error! : View(new GoalsPage(context, await goals.ListAsync(spaceId, token), Today(context)));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Details([FromRoute] Guid spaceId, [FromRoute] Guid id, int pagina, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, false, token);
        if (context is null) return error!;
        var detail = await goals.DetailsAsync(spaceId, id, Today(context), pagina, token);
        return detail is null ? NotFound() : View(new GoalPage(context, detail));
    }

    [HttpGet("nova", Name = "GoalNew")]
    [HttpGet("{id:guid}/editar", Name = "GoalEdit")]
    public async Task<IActionResult> Editor([FromRoute] Guid spaceId, [FromRoute] Guid? id, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, token);
        if (context is null) return error!;
        var form = new GoalForm { RequestKey = Guid.NewGuid() };
        if (id is { } existing)
        {
            var goal = await goals.ProfileAsync(spaceId, existing, token);
            if (goal is null || goal.ArchivedAt is not null) return NotFound();
            form.Name = goal.Name; form.Description = goal.Description; form.Amount = PlanningUi.MoneyInput(goal.Target);
            form.Deadline = goal.Deadline; form.Priority = goal.Priority; form.Version = goal.Version;
        }
        return View(new GoalEditor(context, id, form));
    }

    [HttpPost("nova", Name = "GoalCreate")]
    [HttpPost("{id:guid}/editar", Name = "GoalUpdate")]
    public async Task<IActionResult> Save([FromRoute] Guid spaceId, [FromRoute] Guid? id, [Bind(Prefix = "Form")] GoalForm form,
        CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, token);
        if (context is null) return error!;
        if (!FinanceUi.TryMoney(form.Amount, out var amount))
            ModelState.AddModelError("Form.Amount", "Informe o valor objetivo em reais.");
        if (ModelState.IsValid)
        {
            var result = await goals.SaveAsync(context.UserId, spaceId, id, form.RequestKey, form.Version,
                new(form.Name, form.Description, amount, form.Deadline, form.Priority), token);
            if (result.Outcome == CatalogOutcome.Success) return RedirectToAction(nameof(Details), new { spaceId, id = result.ResourceId });
            if (Rejection(result) is { } rejected) return rejected;
        }
        return View(nameof(Editor), new GoalEditor(context, id, form));
    }

    [HttpGet("{id:guid}/reserva/{actionKey}")]
    public async Task<IActionResult> Reserve([FromRoute] Guid spaceId, [FromRoute] Guid id, [FromRoute] string actionKey, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, token);
        if (context is null) return error!;
        return await ReservePageAsync(context, id, actionKey, new ReserveForm { RequestKey = Guid.NewGuid() }, token);
    }

    [HttpPost("{id:guid}/reserva/{actionKey}")]
    public async Task<IActionResult> ChangeReserve([FromRoute] Guid spaceId, [FromRoute] Guid id, [FromRoute] string actionKey,
        [Bind(Prefix = "Form")] ReserveForm form, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, token);
        if (context is null) return error!;
        if (actionKey is not ("contribuir" or "retirar")) return NotFound();
        if (!FinanceUi.TryMoney(form.Amount, out var amount))
            ModelState.AddModelError("Form.Amount", "Informe um valor em reais.");
        if (ModelState.IsValid)
        {
            var kind = actionKey == "contribuir" ? ReservationKind.Contribution : ReservationKind.Withdrawal;
            var result = await goals.ChangeReserveAsync(context.UserId, spaceId, id, form.AccountId!.Value, form.RequestKey, kind, amount, token);
            if (result.Outcome == CatalogOutcome.Success) return RedirectToAction(nameof(Details), new { spaceId, id });
            if (Rejection(result) is { } rejected) return rejected;
        }
        return await ReservePageAsync(context, id, actionKey, form, token);
    }

    [HttpPost("{id:guid}/arquivar")]
    public async Task<IActionResult> Archive([FromRoute] Guid spaceId, [FromRoute] Guid id, [FromForm] Guid key, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, token);
        if (context is null) return error!;
        if (!ModelState.IsValid) return BadRequest();
        var result = await goals.ArchiveAsync(context.UserId, spaceId, id, key, token);
        if (result.Outcome == CatalogOutcome.Success) return RedirectToAction(nameof(Details), new { spaceId, id });
        if (Rejection(result) is { } rejected) return rejected;
        var details = await goals.DetailsAsync(spaceId, id, Today(context), 1, token);
        return details is null ? NotFound() : View(nameof(Details), new GoalPage(context, details));
    }

    private async Task<IActionResult> ReservePageAsync(CatalogSpace context, Guid id, string actionKey, ReserveForm form, CancellationToken token)
    {
        if (actionKey is not ("contribuir" or "retirar")) return NotFound();
        var today = Today(context);
        var detail = await goals.DetailsAsync(context.Id, id, today, 1, token);
        if (detail is null || detail.Overview.Goal.ArchivedAt is not null) return NotFound();
        var balances = actionKey == "contribuir"
            ? (await accounts.ListAsync(context.Id, today, token)).Where(a => !a.Archived && a.Available > 0)
                .Select(a => new ReserveOption(a.Id, a.Name, a.Available)).ToArray()
            : detail.Allocations.Select(a => new ReserveOption(a.AccountId, a.Account, a.Amount)).ToArray();
        return View(nameof(Reserve), new ReserveEditor(context, detail.Overview.Goal, actionKey, form, balances));
    }

    private DateOnly Today(CatalogSpace context) => FinancialDates.LocalDate(clock.GetUtcNow(), context.Space.TimeZone);
}
