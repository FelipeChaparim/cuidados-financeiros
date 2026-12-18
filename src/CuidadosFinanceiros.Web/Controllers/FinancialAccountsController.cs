using CuidadosFinanceiros.Infrastructure.Finance;
using CuidadosFinanceiros.Infrastructure.Spaces;
using CuidadosFinanceiros.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace CuidadosFinanceiros.Web.Controllers;

[Route("espacos/{spaceId:guid}/contas")]
public sealed class FinancialAccountsController(SpaceAccess access, AccountCatalog accounts, TimeProvider clock)
    : CatalogController(access)
{
    [HttpGet("")]
    public async Task<IActionResult> Index([FromRoute] Guid spaceId, CancellationToken cancellationToken)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, false, cancellationToken);
        if (context is null) return error!;
        return View(new AccountsPage(context, await accounts.ListAsync(spaceId, Today(context), cancellationToken)));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Details([FromRoute] Guid spaceId, [FromRoute] Guid id,
        [FromQuery(Name = "pagina")] int page, CancellationToken cancellationToken)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, false, cancellationToken);
        if (context is null) return error!;
        var details = await accounts.FindAsync(spaceId, id, Today(context), page, cancellationToken);
        return details is null ? NotFound() : View(new AccountPage(context, details));
    }

    [HttpGet("nova")]
    public async Task<IActionResult> Create([FromRoute] Guid spaceId, CancellationToken cancellationToken)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, cancellationToken);
        if (context is null) return error!;
        var today = Today(context);
        return View("Form", new AccountFormPage(context, new AccountForm
        {
            OpeningDate = today, OpeningBalance = "0,00", RequestKey = Guid.NewGuid()
        }, null, today));
    }

    [HttpPost("nova")]
    public async Task<IActionResult> Create([FromRoute] Guid spaceId, [Bind(Prefix = "Form")] AccountForm form,
        CancellationToken cancellationToken)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, cancellationToken);
        if (context is null) return error!;

        if (!FinanceUi.TryMoney(form.OpeningBalance, out var amount))
            ModelState.AddModelError("Form.OpeningBalance", "Informe o saldo inicial em reais, com até duas casas decimais.");
        if (form.OpeningDate is null)
            ModelState.AddModelError("Form.OpeningDate", "Informe a data de abertura.");
        if (!ModelState.IsValid)
            return View("Form", new AccountFormPage(context, form, null, Today(context)));

        var result = await accounts.CreateAsync(context.UserId, spaceId, form.Profile(), amount,
            form.OpeningDate!.Value, form.RequestKey, cancellationToken);
        return result.Outcome == CatalogOutcome.Success
            ? RedirectToAction(nameof(Details), new { spaceId, id = result.ResourceId })
            : Rejection(result) ?? View("Form", new AccountFormPage(context, form, null, Today(context)));
    }

    [HttpGet("{id:guid}/editar")]
    public async Task<IActionResult> Edit([FromRoute] Guid spaceId, [FromRoute] Guid id, CancellationToken cancellationToken)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, cancellationToken);
        if (context is null) return error!;
        var details = await accounts.FindAsync(spaceId, id, Today(context), 1, cancellationToken);
        if (details is null) return NotFound();
        var account = details.Account;
        if (account.Archived) return RedirectToAction(nameof(Details), new { spaceId, id });

        return View("Form", new AccountFormPage(context, new AccountForm
        {
            Name = account.Name, Kind = account.Kind, Institution = account.Institution, Color = account.Color, Icon = account.Icon
        }, id, Today(context)));
    }

    [HttpPost("{id:guid}/editar")]
    public async Task<IActionResult> Edit([FromRoute] Guid spaceId, [FromRoute] Guid id,
        [Bind(Prefix = "Form")] AccountForm form, CancellationToken cancellationToken)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, cancellationToken);
        if (context is null) return error!;

        if (!ModelState.IsValid)
        {
            if (await accounts.FindAsync(spaceId, id, Today(context), 1, cancellationToken) is null)
                return NotFound();
            return View("Form", new AccountFormPage(context, form, id, Today(context)));
        }

        var result = await accounts.EditAsync(context.UserId, spaceId, id, form.Profile(), cancellationToken);
        return result.Outcome == CatalogOutcome.Success ? RedirectToAction(nameof(Details), new { spaceId, id })
            : Rejection(result) ?? View("Form", new AccountFormPage(context, form, id, Today(context)));
    }

    [HttpGet("{id:guid}/ajuste")]
    public async Task<IActionResult> Adjust([FromRoute] Guid spaceId, [FromRoute] Guid id, CancellationToken cancellationToken)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, cancellationToken);
        if (context is null) return error!;
        var today = Today(context);
        var details = await accounts.FindAsync(spaceId, id, today, 1, cancellationToken);
        if (details is null) return NotFound();
        if (details.Account.Archived) return RedirectToAction(nameof(Details), new { spaceId, id });

        return View(new AdjustmentPage(context, details, new AdjustmentForm { Date = today, RequestKey = Guid.NewGuid() }, today));
    }

    [HttpPost("{id:guid}/ajuste")]
    public async Task<IActionResult> Adjust([FromRoute] Guid spaceId, [FromRoute] Guid id,
        [Bind(Prefix = "Form")] AdjustmentForm form, CancellationToken cancellationToken)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, cancellationToken);
        if (context is null) return error!;

        if (!FinanceUi.TryMoney(form.Difference, out var amount))
            ModelState.AddModelError("Form.Difference", "Informe a diferença em reais, com até duas casas decimais.");

        if (ModelState.IsValid)
        {
            var result = await accounts.AdjustAsync(context.UserId, spaceId, id, amount,
                form.Reason, form.Date!.Value, form.RequestKey, cancellationToken);
            if (result.Outcome == CatalogOutcome.Success) return RedirectToAction(nameof(Details), new { spaceId, id });
            if (Rejection(result) is { } rejected) return rejected;
        }

        var today = Today(context);
        var details = await accounts.FindAsync(spaceId, id, today, 1, cancellationToken);
        return details is null ? NotFound() : View(new AdjustmentPage(context, details, form, today));
    }

    [HttpGet("{id:guid}/arquivar")]
    public Task<IActionResult> ConfirmArchive([FromRoute] Guid spaceId, [FromRoute] Guid id, CancellationToken cancellationToken) =>
        ArchivePageAsync(spaceId, id, cancellationToken);

    [HttpPost("{id:guid}/arquivar")]
    public async Task<IActionResult> Archive([FromRoute] Guid spaceId, [FromRoute] Guid id, CancellationToken cancellationToken)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, cancellationToken);
        if (context is null) return error!;

        var result = await accounts.ArchiveAsync(context.UserId, spaceId, id, cancellationToken);
        return result.Outcome == CatalogOutcome.Success ? RedirectToAction(nameof(Details), new { spaceId, id })
            : Rejection(result) ?? await ArchivePageAsync(spaceId, id, cancellationToken);
    }

    private async Task<IActionResult> ArchivePageAsync(Guid spaceId, Guid id, CancellationToken cancellationToken)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, cancellationToken);
        if (context is null) return error!;
        var details = await accounts.FindAsync(spaceId, id, Today(context), 1, cancellationToken);
        if (details is null) return NotFound();
        if (details.Account.Archived) return RedirectToAction(nameof(Details), new { spaceId, id });
        return View("ArchiveCatalog", new CatalogArchivePage(context, WorkspaceNavigation.Accounts, id, details.Account.Name,
            "Arquivar conta", "O saldo deve estar zerado. O cadastro e seu histórico continuam disponíveis para consulta.",
            Url.Action(nameof(Details), new { spaceId, id })));
    }

    private DateOnly Today(CatalogSpace context) => FinancialDates.LocalDate(clock.GetUtcNow(), context.Space.TimeZone);
}
