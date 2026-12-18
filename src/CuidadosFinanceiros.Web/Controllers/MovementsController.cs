using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Infrastructure.Finance;
using CuidadosFinanceiros.Infrastructure.Spaces;
using CuidadosFinanceiros.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace CuidadosFinanceiros.Web.Controllers;

[Route("espacos/{spaceId:guid}/movimentacoes")]
public sealed class MovementsController(SpaceAccess access, MovementEngine engine, MovementQueries queries, TimeProvider clock)
    : CatalogController(access)
{
    [HttpGet("")]
    public async Task<IActionResult> Index([FromRoute] Guid spaceId, [FromQuery] MovementSearch search, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, false, token);
        if (context is null) return error!;
        if (search.From > search.To) ModelState.AddModelError("", "A data inicial precisa ser anterior ou igual à final.");
        var list = await queries.ListAsync(spaceId, search.ToFilter(), token);
        return View(new MovementsPage(context, search, list, await queries.OptionsAsync(spaceId, token)));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Details([FromRoute] Guid spaceId, [FromRoute] Guid id, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, false, token);
        if (context is null) return error!;
        var details = await queries.DetailsAsync(spaceId, id, token);
        return details is null ? NotFound() : View(new MovementPage(context, details));
    }

    [HttpGet("nova")]
    public async Task<IActionResult> Create([FromRoute] Guid spaceId, [FromQuery(Name = "conta")] Guid? accountId,
        [FromQuery(Name = "tipo")] CashOperationKind? kind, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, token);
        if (context is null) return error!;
        var today = Today(context);
        var form = new MovementForm
        {
            AccountId = accountId, Competence = today, DueDate = today, RequestKey = Guid.NewGuid(),
            Kind = kind is CashOperationKind.Income or CashOperationKind.Transfer ? kind.Value : CashOperationKind.Expense
        };
        return await EditorAsync(context, null, null, form, token);
    }

    [HttpPost("nova")]
    public async Task<IActionResult> Create([FromRoute] Guid spaceId, [Bind(Prefix = "Form")] MovementForm form, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, token);
        if (context is null) return error!;
        var entry = ReadEntry(form);
        if (entry is not null)
        {
            var result = await engine.CreateAsync(context.UserId, spaceId, form.RequestKey, entry, form.Status,
                form.EffectiveDate, form.AllowSimilar, token);
            if (result.Outcome == CatalogOutcome.Success) return RedirectToAction(nameof(Details), new { spaceId, id = result.ResourceId });
            if (Rejection(result) is { } rejected) return rejected;
        }
        return await EditorAsync(context, null, null, form, token);
    }

    [HttpGet("{id:guid}/editar")]
    public async Task<IActionResult> Edit([FromRoute] Guid spaceId, [FromRoute] Guid id, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, token);
        if (context is null) return error!;
        var details = await queries.DetailsAsync(spaceId, id, token);
        if (details is null) return NotFound();
        if (!details.CanEdit) return RedirectToAction(nameof(Details), new { spaceId, id });

        var operation = details.Operation;
        var form = new MovementForm
        {
            Kind = operation.Kind, Status = operation.Status, Description = operation.Description,
            Amount = operation.Amount.ToString("0.00", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")),
            Fee = operation.Fee == 0 ? null : operation.Fee.ToString("0.00", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")),
            AccountId = operation.AccountId, DestinationId = operation.DestinationId, CategoryId = operation.CategoryId,
            Competence = operation.Competence, DueDate = operation.DueDate, EffectiveDate = operation.EffectiveDate,
            Notes = operation.Notes, RequestKey = Guid.NewGuid(), Version = operation.Version
        };
        return await EditorAsync(context, id, operation.Status, form, token);
    }

    [HttpPost("{id:guid}/editar")]
    public async Task<IActionResult> Edit([FromRoute] Guid spaceId, [FromRoute] Guid id,
        [Bind(Prefix = "Form")] MovementForm form, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, token);
        if (context is null) return error!;
        var entry = ReadEntry(form);
        if (entry is not null)
        {
            var result = await engine.EditAsync(context.UserId, spaceId, id, form.RequestKey, form.Version, entry, form.EffectiveDate, token);
            if (result.Outcome == CatalogOutcome.Success) return RedirectToAction(nameof(Details), new { spaceId, id = result.ResourceId });
            if (Rejection(result) is { } rejected) return rejected;
        }

        var details = await queries.DetailsAsync(spaceId, id, token);
        return details is null ? NotFound() : await EditorAsync(context, id, details.Operation.Status, form, token);
    }

    [HttpGet("{id:guid}/acao/{actionKey}")]
    public async Task<IActionResult> Review([FromRoute] Guid spaceId, [FromRoute] Guid id, [FromRoute] string actionKey,
        CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, token);
        if (context is null) return error!;
        var details = await queries.DetailsAsync(spaceId, id, token);
        if (details is null || !IsAction(actionKey)) return NotFound();
        var available = actionKey == "estornar" ? details.CanReverse : details.Operation.Status == CashStatus.Pending;
        if (!available) return RedirectToAction(nameof(Details), new { spaceId, id });

        var amount = actionKey == "estornar" ? details.Remaining : details.Operation.Amount;
        return View("Command", new MovementCommandPage(context, details, actionKey, new MovementActionForm
        {
            Amount = amount.ToString("0.00", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")),
            Date = Today(context), RequestKey = Guid.NewGuid(), Version = details.Operation.Version
        }));
    }

    [HttpPost("{id:guid}/acao/{actionKey}")]
    public async Task<IActionResult> Apply([FromRoute] Guid spaceId, [FromRoute] Guid id, [FromRoute] string actionKey,
        [Bind(Prefix = "Form")] MovementActionForm form, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, token);
        if (context is null) return error!;
        if (!IsAction(actionKey)) return NotFound();

        var amount = 0m;
        if (actionKey != "cancelar")
        {
            if (!FinanceUi.TryMoney(form.Amount, out amount))
                ModelState.AddModelError("Form.Amount", "Informe um valor em reais com até duas casas decimais.");
            if (!form.Date.HasValue) ModelState.AddModelError("Form.Date", "Informe a data efetiva.");
        }
        if (actionKey == "estornar" && string.IsNullOrWhiteSpace(form.Reason))
            ModelState.AddModelError("Form.Reason", "Informe o motivo do estorno.");

        if (ModelState.IsValid)
        {
            var result = actionKey switch
            {
                "confirmar" => await engine.ConfirmAsync(context.UserId, spaceId, id, form.RequestKey, form.Version, amount, form.Date!.Value, token),
                "cancelar" => await engine.CancelAsync(context.UserId, spaceId, id, form.RequestKey, form.Version, token),
                _ => await engine.ReverseAsync(context.UserId, spaceId, id, form.RequestKey, amount, form.Date!.Value, form.Reason!, token)
            };
            if (result.Outcome == CatalogOutcome.Success) return RedirectToAction(nameof(Details), new { spaceId, id = result.ResourceId });
            if (Rejection(result) is { } rejected) return rejected;
        }

        var details = await queries.DetailsAsync(spaceId, id, token);
        return details is null ? NotFound() : View("Command", new MovementCommandPage(context, details, actionKey, form));
    }

    private async Task<IActionResult> EditorAsync(CatalogSpace context, Guid? id, CashStatus? status, MovementForm form,
        CancellationToken token) =>
        View("Form", new MovementEditor(context, form, await queries.OptionsAsync(context.Id, token), id, status));

    private CashEntry? ReadEntry(MovementForm form)
    {
        if (!FinanceUi.TryMoney(form.Amount, out var amount))
            ModelState.AddModelError("Form.Amount", "Informe um valor em reais com até duas casas decimais.");
        var fee = 0m;
        if (!string.IsNullOrWhiteSpace(form.Fee) && !FinanceUi.TryMoney(form.Fee, out fee))
            ModelState.AddModelError("Form.Fee", "Informe a tarifa em reais com até duas casas decimais.");
        return ModelState.IsValid ? form.ToEntry(amount, fee) : null;
    }

    private static bool IsAction(string action) => action is "confirmar" or "cancelar" or "estornar";

    private DateOnly Today(CatalogSpace context) => FinancialDates.LocalDate(clock.GetUtcNow(), context.Space.TimeZone);
}
