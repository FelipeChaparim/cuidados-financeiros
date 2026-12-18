using System.Globalization;
using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Infrastructure.Finance;
using CuidadosFinanceiros.Infrastructure.Spaces;
using CuidadosFinanceiros.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace CuidadosFinanceiros.Web.Controllers;

[Route("espacos/{spaceId:guid}/cartoes")]
public sealed class CardsController(SpaceAccess access, CardEngine engine, CardQueries queries, TimeProvider clock)
    : CatalogController(access)
{
    [HttpGet("")]
    public async Task<IActionResult> Index([FromRoute] Guid spaceId, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, false, token);
        if (context is null) return error!;
        return View(new CardsPage(context, await queries.ListAsync(spaceId, token)));
    }

    [HttpGet("{cardId:guid}")]
    public async Task<IActionResult> Details([FromRoute] Guid spaceId, [FromRoute] Guid cardId, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, false, token);
        if (context is null) return error!;
        var today = Today(context);
        var card = await queries.CardAsync(spaceId, cardId, today, token);
        return card is null ? NotFound() : View(new CardPage(context, card, today));
    }

    [HttpGet("novo")]
    [HttpGet("{cardId:guid}/editar")]
    public async Task<IActionResult> Editor([FromRoute] Guid spaceId, [FromRoute] Guid? cardId, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, token);
        if (context is null) return error!;
        var form = new CardForm { RequestKey = Guid.NewGuid() };
        if (cardId is { } id)
        {
            var card = await queries.FindCardAsync(spaceId, id, token);
            if (card is null) return NotFound();
            form.Name = card.Name; form.Brand = card.Brand; form.Limit = Money(card.Limit);
            form.CloseDay = card.CloseDay; form.DueDay = card.DueDay; form.DefaultAccountId = card.DefaultAccountId;
            form.Color = card.Color; form.LastFour = card.LastFour;
        }
        return await CardFormAsync(context, cardId, form, token);
    }

    [HttpPost("novo")]
    [HttpPost("{cardId:guid}/editar")]
    public async Task<IActionResult> Save([FromRoute] Guid spaceId, [FromRoute] Guid? cardId,
        [Bind(Prefix = "Form")] CardForm form, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, token);
        if (context is null) return error!;

        if (!FinanceUi.TryMoney(form.Limit, out var limit))
            ModelState.AddModelError("Form.Limit", "Informe o limite em reais com até duas casas decimais.");
        if (ModelState.IsValid)
        {
            var profile = new CardProfile(form.Name, form.Brand, limit, form.CloseDay, form.DueDay,
                form.DefaultAccountId, form.Color, form.LastFour);
            var result = await engine.SaveCardAsync(context.UserId, spaceId, cardId, form.RequestKey, profile, token);
            if (result.Outcome == CatalogOutcome.Success) return RedirectToAction(nameof(Details), new { spaceId, cardId = result.ResourceId });
            if (Rejection(result) is { } rejected) return rejected;
        }
        if (cardId is { } id && await queries.FindCardAsync(spaceId, id, token) is null) return NotFound();
        return await CardFormAsync(context, cardId, form, token);
    }

    [HttpGet("{cardId:guid}/compras/nova")]
    public async Task<IActionResult> NewPurchase([FromRoute] Guid spaceId, [FromRoute] Guid cardId, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, token);
        if (context is null) return error!;
        return await PurchaseFormAsync(context, cardId, new PurchaseForm { Date = Today(context), RequestKey = Guid.NewGuid() }, token);
    }

    [HttpPost("{cardId:guid}/compras/nova")]
    public async Task<IActionResult> Buy([FromRoute] Guid spaceId, [FromRoute] Guid cardId,
        [Bind(Prefix = "Form")] PurchaseForm form, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, token);
        if (context is null) return error!;

        if (!FinanceUi.TryMoney(form.Total, out var total))
            ModelState.AddModelError("Form.Total", "Informe o valor em reais com até duas casas decimais.");
        if (ModelState.IsValid)
        {
            var input = new PurchaseInput(form.CategoryId!.Value, form.Description, form.Date!.Value, total, form.Installments);
            var result = await engine.BuyAsync(context.UserId, spaceId, cardId, form.RequestKey, input, token);
            if (result.Outcome == CatalogOutcome.Success) return RedirectToAction(nameof(Purchase), new { spaceId, cardId, purchaseId = result.ResourceId });
            if (Rejection(result) is { } rejected) return rejected;
        }
        return await PurchaseFormAsync(context, cardId, form, token);
    }

    [HttpGet("{cardId:guid}/compras/{purchaseId:guid}")]
    public async Task<IActionResult> Purchase([FromRoute] Guid spaceId, [FromRoute] Guid cardId, [FromRoute] Guid purchaseId,
        CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, false, token);
        if (context is null) return error!;
        var today = Today(context);
        var purchase = await queries.PurchaseAsync(spaceId, cardId, purchaseId, today, token);
        return purchase is null ? NotFound() : View(new PurchasePage(context, purchase, today));
    }

    [HttpGet("{cardId:guid}/faturas/{invoiceId:guid}")]
    public async Task<IActionResult> Invoice([FromRoute] Guid spaceId, [FromRoute] Guid cardId, [FromRoute] Guid invoiceId,
        CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, false, token);
        if (context is null) return error!;
        var today = Today(context);
        var invoice = await queries.InvoiceAsync(spaceId, cardId, invoiceId, today, token);
        return invoice is null ? NotFound() : View(new InvoicePage(context, invoice, today));
    }

    [HttpGet("{cardId:guid}/compras/{purchaseId:guid}/acao/{actionKey}")]
    public async Task<IActionResult> ReviewPurchase([FromRoute] Guid spaceId, [FromRoute] Guid cardId, [FromRoute] Guid purchaseId,
        [FromRoute] string actionKey, [FromQuery(Name = "parcela")] Guid? itemId, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, token);
        if (context is null) return error!;
        if (actionKey is not ("estornar" or "cancelar")) return NotFound();
        return await PurchaseActionPageAsync(context, cardId, purchaseId, actionKey, null, itemId, token);
    }

    [HttpPost("{cardId:guid}/compras/{purchaseId:guid}/acao/{actionKey}")]
    public async Task<IActionResult> ExecutePurchase([FromRoute] Guid spaceId, [FromRoute] Guid cardId, [FromRoute] Guid purchaseId,
        [FromRoute] string actionKey, [Bind(Prefix = "Form")] CardActionForm form, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, token);
        if (context is null) return error!;
        if (actionKey is not ("estornar" or "cancelar")) return NotFound();

        var amount = 0m;
        if (actionKey == "estornar") ReadPaymentFields(form, true, out amount);
        if (string.IsNullOrWhiteSpace(form.Reason)) ModelState.AddModelError("Form.Reason", "Informe a justificativa.");
        if (ModelState.IsValid)
        {
            var result = actionKey == "estornar"
                ? await engine.RefundAsync(context.UserId, spaceId, cardId, purchaseId, form.RequestKey, amount, form.Date!.Value, form.Reason!, token)
                : await engine.CancelAsync(context.UserId, spaceId, cardId, purchaseId, form.RequestKey, form.ItemId, form.Reason!, token);
            if (result.Outcome == CatalogOutcome.Success) return RedirectToAction(nameof(Purchase), new { spaceId, cardId, purchaseId });
            if (Rejection(result) is { } rejected) return rejected;
        }
        return await PurchaseActionPageAsync(context, cardId, purchaseId, actionKey, form, form.ItemId, token);
    }

    [HttpGet("{cardId:guid}/faturas/{invoiceId:guid}/acao/{actionKey}")]
    public async Task<IActionResult> ReviewInvoice([FromRoute] Guid spaceId, [FromRoute] Guid cardId, [FromRoute] Guid invoiceId,
        [FromRoute] string actionKey, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, token);
        if (context is null) return error!;
        if (!IsInvoiceAction(actionKey)) return NotFound();
        return await InvoiceActionPageAsync(context, cardId, invoiceId, actionKey, null, token);
    }

    [HttpPost("{cardId:guid}/faturas/{invoiceId:guid}/acao/{actionKey}")]
    public async Task<IActionResult> ExecuteInvoice([FromRoute] Guid spaceId, [FromRoute] Guid cardId, [FromRoute] Guid invoiceId,
        [FromRoute] string actionKey, [Bind(Prefix = "Form")] CardActionForm form, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, token);
        if (context is null) return error!;
        if (!IsInvoiceAction(actionKey)) return NotFound();

        var amount = 0m;
        if (actionKey == "pagar") ReadPaymentFields(form, true, out amount);
        if (actionKey == "estornar-pagamento") ReadPaymentFields(form, false, out _);
        if (ModelState.IsValid)
        {
            var result = actionKey switch
            {
                "pagar" => await engine.PayAsync(context.UserId, spaceId, cardId, invoiceId, form.RequestKey, form.AccountId,
                    amount, form.Date!.Value, token),
                "estornar-pagamento" => await engine.ReversePaymentAsync(context.UserId, spaceId, cardId, invoiceId, form.RequestKey,
                    form.PaymentOperationId, form.Date!.Value, token),
                "conta" => await engine.SuggestAccountAsync(context.UserId, spaceId, cardId, invoiceId, form.RequestKey, form.AccountId, token),
                _ => await engine.CloseAsync(context.UserId, spaceId, cardId, invoiceId, form.RequestKey, token)
            };
            if (result.Outcome == CatalogOutcome.Success) return RedirectToAction(nameof(Invoice), new { spaceId, cardId, invoiceId });
            if (Rejection(result) is { } rejected) return rejected;
        }
        return await InvoiceActionPageAsync(context, cardId, invoiceId, actionKey, form, token);
    }

    private async Task<IActionResult> CardFormAsync(CatalogSpace context, Guid? cardId, CardForm form, CancellationToken token) =>
        View("CardForm", new CardEditor(context, cardId, form, await queries.AccountsAsync(context.Id, token)));

    private async Task<IActionResult> PurchaseFormAsync(CatalogSpace context, Guid cardId, PurchaseForm form, CancellationToken token)
    {
        var card = await queries.FindCardAsync(context.Id, cardId, token);
        return card is null ? NotFound() : View("PurchaseForm",
            new PurchaseEditor(context, card, form, Today(context), await queries.CategoriesAsync(context.Id, token)));
    }

    private async Task<IActionResult> PurchaseActionPageAsync(CatalogSpace context, Guid cardId, Guid purchaseId,
        string action, CardActionForm? form, Guid? itemId, CancellationToken token)
    {
        var purchase = await queries.PurchaseAsync(context.Id, cardId, purchaseId, Today(context), token);
        if (purchase is null || (itemId is { } id && purchase.Lines.All(line => line.Item.Id != id))) return NotFound();
        form ??= new CardActionForm { Amount = Money(purchase.Refundable), Date = Today(context), RequestKey = Guid.NewGuid(), ItemId = itemId };
        return View("Action", new CardActionPage(context, purchase.Card, purchaseId, action, false, purchase.Purchase.Description, form, []));
    }

    private async Task<IActionResult> InvoiceActionPageAsync(CatalogSpace context, Guid cardId, Guid invoiceId,
        string action, CardActionForm? form, CancellationToken token)
    {
        var invoice = await queries.InvoiceAsync(context.Id, cardId, invoiceId, Today(context), token);
        if (invoice is null) return NotFound();
        form ??= new CardActionForm { Amount = Money(invoice.Summary.Outstanding), Date = Today(context), RequestKey = Guid.NewGuid(),
            AccountId = invoice.SuggestedAccountId, PaymentOperationId = invoice.ActivePayment?.OperationId ?? Guid.Empty };
        return View("Action", new CardActionPage(context, invoice.Card, invoiceId, action, true,
            $"Vencimento em {invoice.Summary.Due:dd/MM/yyyy}", form, await queries.AccountsAsync(context.Id, token)));
    }

    private void ReadPaymentFields(CardActionForm form, bool hasAmount, out decimal amount)
    {
        amount = 0;
        if (hasAmount && !FinanceUi.TryMoney(form.Amount, out amount))
            ModelState.AddModelError("Form.Amount", "Informe o valor em reais com até duas casas decimais.");
        if (form.Date is null) ModelState.AddModelError("Form.Date", "Informe a data efetiva.");
    }

    private static bool IsInvoiceAction(string value) => value is "fechar" or "pagar" or "estornar-pagamento" or "conta";
    private DateOnly Today(CatalogSpace context) => FinancialDates.LocalDate(clock.GetUtcNow(), context.Space.TimeZone);
    private static string Money(decimal value) => value.ToString("0.00", CultureInfo.GetCultureInfo("pt-BR"));
}
