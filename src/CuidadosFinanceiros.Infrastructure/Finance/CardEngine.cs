using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Domain.Spaces;
using CuidadosFinanceiros.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CuidadosFinanceiros.Infrastructure.Finance;

public sealed record PurchaseInput(Guid CategoryId, string Description, DateOnly OriginalDate, decimal Total, int Installments);

public sealed class CardEngine(ApplicationDbContext database, CatalogWrites writes, CardBilling billing, CashLedgerWriter ledger)
{
    public Task<CatalogResult> SaveCardAsync(Guid actor, Guid space, Guid? cardId, Guid key, CardProfile profile, CancellationToken token) =>
        RunAsync(actor, space, key, new { Action = "card", cardId, Name = profile.Name.Trim(), profile.Brand, Limit = Money(profile.Limit),
            profile.CloseDay, profile.DueDay, profile.DefaultAccountId, profile.Color, LastFour = profile.LastFour?.Trim() }, async context =>
        {
            var card = cardId is { } id ? await FindCardAsync(space, id, token) : null;
            if (cardId.HasValue && card is null)
                return new(CatalogOutcome.Missing);
            if (profile.DefaultAccountId is { } accountId)
                await ledger.RequireAccountAsync(space, accountId, context.Today, null, token);

            var name = CatalogName.Key(profile.Name);
            if (await database.CreditCards.AnyAsync(c => c.SpaceId == space && c.NameKey == name && c.Id != cardId, token))
                return CatalogResult.Invalid("Já existe um cartão com este nome no espaço.");

            if (card is null)
            {
                card = CreditCard.Create(space, profile, context.Now);
                database.CreditCards.Add(card);
            }
            else
            {
                var hasPurchases = await database.CardPurchases.AnyAsync(p => p.SpaceId == space && p.CardId == card.Id, token);
                card.Update(profile, hasPurchases);
            }

            Audit(context, cardId is null ? "cartao_cadastrado" : "cartao_editado", card.Id);
            return CatalogResult.Done(card.Id);
        }, token);

    public Task<CatalogResult> BuyAsync(Guid actor, Guid space, Guid cardId, Guid key, PurchaseInput input, CancellationToken token) =>
        RunAsync(actor, space, key, new { Action = "buy", cardId, input.CategoryId, Description = input.Description.Trim(),
            input.OriginalDate, Total = Money(input.Total), input.Installments }, context =>
            RecordPurchaseAsync(context.Space, context.Now, context.Actor, cardId, input, token), token);

    internal async Task<CatalogResult> RecordPurchaseAsync(FinancialSpace financialSpace, DateTimeOffset now, Guid actor,
        Guid cardId, PurchaseInput input, CancellationToken token)
    {
        var space = financialSpace.Id;
        var today = FinancialDates.LocalDate(now, financialSpace.TimeZone);
        var card = await FindCardAsync(space, cardId, token);
        if (card is null) return new(CatalogOutcome.Missing);
        if (input.OriginalDate == default || input.OriginalDate > today)
            return CatalogResult.Invalid("Informe uma data de compra que já ocorreu.");

        if (!await database.Categories.AnyAsync(c => c.SpaceId == space && c.Id == input.CategoryId &&
            c.Kind == CategoryKind.Expense && c.ArchivedAt == null, token))
            return CatalogResult.Invalid("Selecione uma categoria de despesa ativa deste espaço.");

        var installments = CardMath.Installments(input.Total, input.Installments);
        var purchase = CardPurchase.Create(card, input.CategoryId, input.Description, input.OriginalDate,
            input.Total, input.Installments);
        await billing.CloseDueAsync(card, today, now, token);
        var cycle = card.Cycle(today);
        database.CardPurchases.Add(purchase);
        for (var index = 0; index < installments.Count; index++)
        {
            var invoice = await billing.FindOrOpenAsync(card, cycle, token);
            var active = await billing.ActiveTotalAsync(space, invoice.Id, token);
            var staged = database.CardInvoiceItems.Local.Where(i => i.SpaceId == space && i.InvoiceId == invoice.Id &&
                database.Entry(i).State == EntityState.Added).Sum(i => i.Amount);
            if (active + staged + installments[index] > FinancialAmount.Maximum)
                return CatalogResult.Invalid("O valor da fatura ultrapassaria o limite monetário do sistema.");

            database.CardInvoiceItems.Add(CardInvoiceItem.Installment(invoice, purchase, index + 1, installments[index]));
            cycle = cycle.Next(card.CloseDay, card.DueDay);
        }

        database.SpaceAuditEvents.Add(SpaceAuditEvent.Record(space, actor, "compra_cartao_registrada", now, purchase.Id));
        return CatalogResult.Done(purchase.Id);
    }

    public Task<CatalogResult> CancelAsync(Guid actor, Guid space, Guid cardId, Guid purchaseId, Guid key,
        Guid? itemId, string reason, CancellationToken token) =>
        RunAsync(actor, space, key, new { Action = "cancel", cardId, purchaseId, itemId, Reason = reason.Trim() }, async context =>
        {
            var card = await FindCardAsync(space, cardId, token);
            var purchase = await FindPurchaseAsync(space, cardId, purchaseId, token);
            if (card is null || purchase is null) return new(CatalogOutcome.Missing);
            reason = RequireReason(reason);
            await billing.CloseDueAsync(card, context.Today, context.Now, token);

            var lines = await (from item in database.CardInvoiceItems
                               join invoice in database.CardInvoices on new { item.SpaceId, Id = item.InvoiceId }
                                   equals new { invoice.SpaceId, invoice.Id }
                               where item.SpaceId == space && item.PurchaseId == purchaseId && item.Kind == InvoiceItemKind.Installment &&
                                   item.CancelledAt == null && invoice.CloseDate >= context.Today &&
                                   (itemId == null || item.Id == itemId) &&
                                   !database.CardInvoiceItems.Any(r => r.SpaceId == space && r.SourceItemId == item.Id)
                               select new { Item = item, Invoice = invoice }).ToListAsync(token);
            if (lines.Count == 0)
                return CatalogResult.Invalid("Nenhuma parcela aberta pode ser cancelada. Para compras faturadas, registre um estorno.");

            foreach (var line in lines)
                line.Item.Cancel(line.Invoice, context.Now, hasRefund: false, reason);

            Audit(context, "parcelas_canceladas", purchaseId);
            return CatalogResult.Done(purchaseId);
        }, token);

    public Task<CatalogResult> RefundAsync(Guid actor, Guid space, Guid cardId, Guid purchaseId, Guid key,
        decimal amount, DateOnly date, string reason, CancellationToken token) =>
        RunAsync(actor, space, key, new { Action = "refund", cardId, purchaseId, Amount = Money(amount), date,
            Reason = reason.Trim() }, async context =>
        {
            var card = await FindCardAsync(space, cardId, token);
            var purchase = await FindPurchaseAsync(space, cardId, purchaseId, token);
            if (card is null || purchase is null) return new(CatalogOutcome.Missing);
            reason = RequireReason(reason);
            if (date < purchase.PurchaseDate || date > context.Today || !FinancialAmount.IsValid(amount) || amount <= 0)
                return CatalogResult.Invalid("Informe um valor positivo e uma data entre a compra e hoje.");

            await billing.CloseDueAsync(card, context.Today, context.Now, token);
            var lines = await RefundableLines(space, purchaseId).ToListAsync(token);
            if (lines.Sum(line => line.Available) < amount)
                return CatalogResult.Invalid("O valor excede o saldo estornável da compra.");

            var invoice = await billing.FindOrOpenAsync(card, card.Cycle(context.Today), token);
            var remaining = amount;
            foreach (var line in lines)
            {
                var applied = Math.Min(remaining, line.Available);
                if (applied > 0)
                    database.CardInvoiceItems.Add(CardInvoiceItem.Refund(invoice, line.Source, applied, date, reason));
                remaining -= applied;
                if (remaining == 0)
                    break;
            }

            Audit(context, "compra_cartao_estornada", purchaseId);
            return CatalogResult.Done(purchaseId);
        }, token);

    public Task<CatalogResult> CloseAsync(Guid actor, Guid space, Guid cardId, Guid invoiceId, Guid key, CancellationToken token) =>
        RunAsync(actor, space, key, new { Action = "close", cardId, invoiceId }, async context =>
        {
            var card = await FindCardAsync(space, cardId, token);
            var invoice = await FindInvoiceAsync(space, cardId, invoiceId, token);
            if (card is null || invoice is null) return new(CatalogOutcome.Missing);
            if (invoice.ClosedAt is not null) return CatalogResult.Done(invoice.Id);
            if (invoice.CloseDate >= context.Today)
                return CatalogResult.Invalid("A fatura ainda está no ciclo aberto.");

            await billing.CloseDueAsync(card, context.Today, context.Now, token);
            Audit(context, "fatura_fechada", invoice.Id);
            return CatalogResult.Done(invoice.Id);
        }, token);

    public Task<CatalogResult> PayAsync(Guid actor, Guid space, Guid cardId, Guid invoiceId, Guid key,
        Guid? accountId, decimal expected, DateOnly date, CancellationToken token) =>
        RunAsync(actor, space, key, new { Action = "pay", cardId, invoiceId, accountId, Expected = Money(expected), date }, async context =>
        {
            var card = await FindCardAsync(space, cardId, token);
            var invoice = await FindInvoiceAsync(space, cardId, invoiceId, token);
            if (card is null || invoice is null) return new(CatalogOutcome.Missing);
            await billing.CloseDueAsync(card, context.Today, context.Now, token);
            if (invoice.ClosedTotal is not { } closedTotal)
                return CatalogResult.Invalid("A fatura precisa estar fechada antes do pagamento.");
            if (await ActivePaymentAsync(space, invoiceId, token) is not null)
                return new(CatalogOutcome.Conflict, Error: "A fatura já tem um pagamento integral ativo.");

            var due = CardMath.Due(closedTotal);
            if (due == 0 || expected != due || !FinancialAmount.IsValid(due))
                return CatalogResult.Invalid("O pagamento deve corresponder ao saldo integral da fatura.");
            if (date < invoice.CloseDate || date > context.Today)
                return CatalogResult.Invalid("Informe a data do pagamento entre o fechamento e hoje.");

            var selected = accountId ?? invoice.SuggestedAccountId;
            if (selected is null)
                return CatalogResult.Invalid("Selecione a conta usada no pagamento.");
            var account = await ledger.RequireAccountAsync(space, selected.Value, context.Today, date, token);
            var cash = CashOperation.SettleInvoice(account, due, date, context.Now, actor, key, context.Hash);
            await ledger.AppendAsync(space, actor, context.Today, context.Now, CashPosting.Calculate(cash), token);
            database.CashOperations.Add(cash);
            database.CardInvoicePayments.Add(new CardInvoicePayment(invoice, cash));
            Audit(context, "fatura_paga", invoice.Id);
            return CatalogResult.Done(invoice.Id);
        }, token);

    public Task<CatalogResult> ReversePaymentAsync(Guid actor, Guid space, Guid cardId, Guid invoiceId, Guid key,
        Guid paymentOperationId, DateOnly date, CancellationToken token) =>
        RunAsync(actor, space, key, new { Action = "reverse", cardId, invoiceId, paymentOperationId, date }, async context =>
        {
            var invoice = await FindInvoiceAsync(space, cardId, invoiceId, token);
            if (invoice is null) return new(CatalogOutcome.Missing);
            var payment = await ActivePaymentAsync(space, invoiceId, token);
            if (payment is null) return CatalogResult.Invalid("A fatura não tem pagamento ativo para estornar.");
            if (payment.OperationId != paymentOperationId)
                return new(CatalogOutcome.Conflict, Error: "O pagamento da fatura mudou. Reabra o formulário de estorno.");
            var original = await database.CashOperations.AsNoTracking().SingleAsync(o => o.SpaceId == space &&
                o.Id == payment.OperationId, token);
            if (date < original.EffectiveDate || date > context.Today)
                return CatalogResult.Invalid("Informe a data do estorno entre o pagamento e hoje.");

            var account = await ledger.RequireAccountAsync(space, original.AccountId, context.Today, date, token);
            var cash = CashOperation.SettleInvoice(account, original.Amount, date, context.Now, actor, key, context.Hash, undo: true);
            await ledger.AppendAsync(space, actor, context.Today, context.Now, CashPosting.Calculate(cash), token);
            database.CashOperations.Add(cash);
            payment.Reverse(cash);
            Audit(context, "pagamento_fatura_estornado", invoice.Id);
            return CatalogResult.Done(invoice.Id);
        }, token);

    public Task<CatalogResult> SuggestAccountAsync(Guid actor, Guid space, Guid cardId, Guid invoiceId, Guid key,
        Guid? accountId, CancellationToken token) =>
        RunAsync(actor, space, key, new { Action = "account", cardId, invoiceId, accountId }, async context =>
        {
            var invoice = await FindInvoiceAsync(space, cardId, invoiceId, token);
            if (invoice is null) return new(CatalogOutcome.Missing);
            if (await ActivePaymentAsync(space, invoiceId, token) is not null)
                return CatalogResult.Invalid("A fatura já foi paga.");

            if (accountId is { } selected)
                await ledger.RequireAccountAsync(space, selected, context.Today, null, token);
            invoice.SuggestAccount(accountId);
            Audit(context, "conta_fatura_alterada", invoice.Id);
            return CatalogResult.Done(invoice.Id);
        }, token);

    private IQueryable<RefundableLine> RefundableLines(Guid space, Guid purchaseId) =>
        from item in database.CardInvoiceItems.AsNoTracking()
        where item.SpaceId == space && item.PurchaseId == purchaseId && item.Kind == InvoiceItemKind.Installment && item.CancelledAt == null
        orderby item.InstallmentNumber
        select new RefundableLine(item, item.Amount + database.CardInvoiceItems.Where(r => r.SpaceId == space &&
            r.SourceItemId == item.Id && r.Kind == InvoiceItemKind.Refund).Sum(r => r.Amount));

    private Task<CatalogResult> RunAsync<T>(Guid actor, Guid space, Guid key, T body,
        Func<Context, Task<CatalogResult>> action, CancellationToken token) =>
        writes.RunAsync(actor, space, async (financialSpace, now) =>
        {
            if (key == Guid.Empty) return CatalogResult.Invalid("Atualize o formulário e tente novamente.");
            var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(body)));
            var receipt = await database.CardCommands.AsNoTracking().SingleOrDefaultAsync(c => c.SpaceId == space &&
                c.ActorId == actor && c.Key == key, token);
            if (receipt is not null)
                return receipt.Hash == hash ? CatalogResult.Done(receipt.ResultId)
                    : new(CatalogOutcome.Conflict, Error: "Esta solicitação já foi usada com outros dados.");

            var context = new Context(financialSpace, actor, now, hash);
            var result = await action(context);
            if (result.Outcome == CatalogOutcome.Success)
                database.CardCommands.Add(new CardCommand(space, actor, key, hash, result.ResourceId!.Value));
            return result;
        }, token);

    private Task<CreditCard?> FindCardAsync(Guid space, Guid id, CancellationToken token) =>
        database.CreditCards.SingleOrDefaultAsync(c => c.SpaceId == space && c.Id == id, token);

    private Task<CardPurchase?> FindPurchaseAsync(Guid space, Guid card, Guid id, CancellationToken token) =>
        database.CardPurchases.SingleOrDefaultAsync(p => p.SpaceId == space && p.CardId == card && p.Id == id, token);

    private Task<CardInvoice?> FindInvoiceAsync(Guid space, Guid card, Guid id, CancellationToken token) =>
        database.CardInvoices.SingleOrDefaultAsync(i => i.SpaceId == space && i.CardId == card && i.Id == id, token);

    private Task<CardInvoicePayment?> ActivePaymentAsync(Guid space, Guid invoice, CancellationToken token) =>
        database.CardInvoicePayments.SingleOrDefaultAsync(p => p.SpaceId == space && p.InvoiceId == invoice &&
            p.ReversalOperationId == null, token);

    private void Audit(Context context, string action, Guid id) =>
        database.SpaceAuditEvents.Add(SpaceAuditEvent.Record(context.Space.Id, context.Actor, action, context.Now, id));

    private static string RequireReason(string reason)
    {
        reason = reason.Trim();
        if (reason.Length is 0 or > CashOperation.MaxReasonLength)
            throw new CatalogRuleException("Informe uma justificativa de até 250 caracteres.");
        return reason;
    }

    private static string Money(decimal value) => value.ToString("G29", CultureInfo.InvariantCulture);

    private sealed record RefundableLine(CardInvoiceItem Source, decimal Available);
    private sealed record Context(FinancialSpace Space, Guid Actor, DateTimeOffset Now, string Hash)
    {
        public DateOnly Today => FinancialDates.LocalDate(Now, Space.TimeZone);
    }
}
