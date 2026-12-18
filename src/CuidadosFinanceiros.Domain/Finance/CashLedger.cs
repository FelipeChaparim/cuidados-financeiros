using System.ComponentModel.DataAnnotations;

namespace CuidadosFinanceiros.Domain.Finance;

public enum CashOperationKind
{
    [Display(Name = "Abertura de conta")] Opening = 1,
    [Display(Name = "Ajuste manual")] Adjustment = 2,
    [Display(Name = "Receita")] Income = 3,
    [Display(Name = "Despesa")] Expense = 4,
    [Display(Name = "Transferência")] Transfer = 5,
    [Display(Name = "Estorno")] Reversal = 6,
    [Display(Name = "Pagamento de fatura")] InvoicePayment = 7,
    [Display(Name = "Estorno de pagamento de fatura")] InvoicePaymentUndo = 8
}

public enum CashStatus
{
    [Display(Name = "Pendente")] Pending = 1,
    [Display(Name = "Realizada")] Realized = 2,
    [Display(Name = "Cancelada")] Cancelled = 3
}

public enum CashRelation { Refund = 1, Correction = 2, Replacement = 3, UndoRefund = 4 }

public sealed record CashEntry(CashOperationKind Kind, Guid AccountId, Guid? DestinationId, Guid? CategoryId,
    string Description, decimal Amount, decimal Fee, DateOnly Competence, DateOnly? DueDate, string? Notes)
{
    public CashEntry Normalize() => this with
    {
        Description = Description.Trim(),
        Notes = string.IsNullOrWhiteSpace(Notes) ? null : Notes.Trim()
    };

    public void Validate(CashStatus status)
    {
        if (Kind is not (CashOperationKind.Income or CashOperationKind.Expense or CashOperationKind.Transfer or CashOperationKind.Adjustment) ||
            status is not (CashStatus.Pending or CashStatus.Realized))
            throw new CatalogRuleException("Selecione um tipo e uma situação válidos.");

        if (AccountId == Guid.Empty || string.IsNullOrWhiteSpace(Description) || Description.Length > CashOperation.MaxDescriptionLength ||
            Notes?.Length > CashOperation.MaxNotesLength || Competence == default || DueDate == default(DateOnly))
            throw new CatalogRuleException("Informe conta, descrição e datas válidas.");

        if (!FinancialAmount.IsValid(Amount) || (Kind == CashOperationKind.Adjustment ? Amount == 0 : Amount <= 0))
            throw new CatalogRuleException("Informe um valor válido, com até duas casas decimais.");

        if (status == CashStatus.Pending && DueDate is null)
            throw new CatalogRuleException("Informe o vencimento da movimentação pendente.");

        if (Kind == CashOperationKind.Adjustment && (status != CashStatus.Realized || string.IsNullOrWhiteSpace(Notes) ||
            Notes.Length > CashOperation.MaxReasonLength))
            throw new CatalogRuleException("O ajuste exige realização imediata e uma justificativa de até 250 caracteres.");

        if (Kind == CashOperationKind.Transfer)
        {
            if (DestinationId is null || DestinationId == Guid.Empty || DestinationId == AccountId)
                throw new CatalogRuleException("Escolha contas de origem e destino distintas.");
            if (!FinancialAmount.IsValid(Fee) || Fee < 0 || (Fee > 0) != CategoryId.HasValue)
                throw new CatalogRuleException("Associe uma categoria de despesa somente quando houver tarifa.");
        }
        else if (DestinationId is not null || Fee != 0 ||
            (Kind is CashOperationKind.Income or CashOperationKind.Expense) != CategoryId.HasValue)
            throw new CatalogRuleException("Informe apenas os dados aplicáveis ao tipo selecionado. Receita e despesa exigem categoria.");
    }
}

public sealed class CashOperation
{
    public const int MaxReasonLength = 250;
    public const int MaxDescriptionLength = 120;
    public const int MaxNotesLength = 500;

    public Guid SpaceId { get; private set; }
    public Guid Id { get; private set; }
    public Guid AccountId { get; private set; }
    public Guid? DestinationId { get; private set; }
    public Guid? CategoryId { get; private set; }
    public Guid? RelatedOperationId { get; private set; }
    public CashRelation? Relation { get; private set; }
    public CashOperationKind Kind { get; private set; }
    public CashStatus Status { get; private set; }
    public string Description { get; private set; } = null!;
    public decimal Amount { get; private set; }
    public decimal Fee { get; private set; }
    public string? Reason { get; private set; }
    public string? Notes { get; private set; }
    public DateOnly Competence { get; private set; }
    public DateOnly? DueDate { get; private set; }
    public DateOnly? EffectiveDate { get; private set; }
    public decimal? OriginalExpectedAmount { get; private set; }
    public DateOnly? OriginalDueDate { get; private set; }
    public DateOnly? OriginalCompetence { get; private set; }
    public int Version { get; private set; }
    public DateTimeOffset RecordedAt { get; private set; }
    public Guid ActorId { get; private set; }
    public Guid RequestKey { get; private set; }
    public string RequestHash { get; private set; } = null!;

    private CashOperation() { }

    public static CashOperation Record(FinancialAccount account, CashOperationKind kind, decimal amount,
        string? reason, DateOnly date, DateTimeOffset recordedAt, Guid actorId, Guid requestKey, string requestHash)
    {
        if (account.ArchivedAt is not null || actorId == Guid.Empty || requestKey == Guid.Empty)
            throw new CatalogRuleException("A operação exige conta ativa, autor e identificador da solicitação.");
        if (kind == CashOperationKind.Adjustment)
            return Create(account.SpaceId, new CashEntry(kind, account.Id, null, null, "Ajuste manual", amount,
                0, date, null, reason), CashStatus.Realized, date, recordedAt, actorId, requestKey, requestHash);

        if (kind != CashOperationKind.Opening || !FinancialAmount.IsValid(amount) || date == default)
            throw new CatalogRuleException("A abertura exige conta ativa, data, autor e valor monetário válidos.");

        return new CashOperation
        {
            SpaceId = account.SpaceId, Id = Guid.NewGuid(), AccountId = account.Id, Kind = kind,
            Status = CashStatus.Realized, Description = "Abertura de conta", Amount = amount,
            Competence = date, EffectiveDate = date, RecordedAt = recordedAt,
            ActorId = actorId, RequestKey = requestKey, RequestHash = requestHash
        };
    }

    public static CashOperation Create(Guid spaceId, CashEntry entry, CashStatus status, DateOnly? effective,
        DateTimeOffset now, Guid actor, Guid key, string hash, Guid? replaced = null)
    {
        entry = entry.Normalize();
        entry.Validate(status);
        if (spaceId == Guid.Empty || actor == Guid.Empty || key == Guid.Empty)
            throw new CatalogRuleException("Informe espaço, autor e identificador da solicitação.");
        if ((status == CashStatus.Realized) != effective.HasValue || effective == default(DateOnly))
            throw new CatalogRuleException("Informe a data efetiva somente para uma movimentação realizada.");

        var operation = new CashOperation
        {
            SpaceId = spaceId, Id = Guid.NewGuid(), Status = status, EffectiveDate = effective,
            ActorId = actor, RequestKey = key, RequestHash = hash, RecordedAt = now,
            RelatedOperationId = replaced, Relation = replaced is null ? null : CashRelation.Replacement
        };
        operation.Apply(entry);
        if (status == CashStatus.Pending)
        {
            operation.OriginalExpectedAmount = entry.Amount;
            operation.OriginalDueDate = entry.DueDate;
            operation.OriginalCompetence = entry.Competence;
        }
        return operation;
    }

    public void EditPending(CashEntry entry)
    {
        RequirePending();
        entry = entry.Normalize();
        entry.Validate(CashStatus.Pending);
        Apply(entry);
        Version++;
    }

    public void Confirm(decimal amount, DateOnly date)
    {
        RequirePending();
        if (date == default)
            throw new CatalogRuleException("Informe a data efetiva.");
        var entry = ToEntry() with { Amount = amount };
        entry.Validate(CashStatus.Realized);
        Apply(entry);
        Status = CashStatus.Realized;
        EffectiveDate = date;
        Version++;
    }

    public void Cancel()
    {
        RequirePending();
        Status = CashStatus.Cancelled;
        Version++;
    }

    public void RestoreRecurringForecast(CashEntry entry)
    {
        if (Status != CashStatus.Cancelled || Kind != entry.Kind ||
            Kind is not (CashOperationKind.Income or CashOperationKind.Expense))
            throw new CatalogRuleException("Somente uma previsão cancelada pode ser reativada.");
        entry = entry.Normalize();
        entry.Validate(CashStatus.Pending);
        Apply(entry);
        Status = CashStatus.Pending;
        Version++;
    }

    public void RequirePending()
    {
        if (Status != CashStatus.Pending)
            throw new CatalogRuleException("A movimentação já foi realizada ou cancelada.");
    }

    public CashEntry ToEntry() => new(Kind, AccountId, DestinationId, CategoryId, Description, Amount, Fee,
        Competence, DueDate, Notes);

    public bool IsInvoiceSettlement() => Kind is CashOperationKind.InvoicePayment or CashOperationKind.InvoicePaymentUndo;

    public static CashOperation SettleInvoice(FinancialAccount account, decimal amount, DateOnly date, DateTimeOffset now,
        Guid actor, Guid key, string hash, bool undo = false)
    {
        if (!FinancialAmount.IsValid(amount) || amount <= 0 || date == default || account.ArchivedAt is not null ||
            actor == Guid.Empty || key == Guid.Empty)
            throw new CatalogRuleException("Informe a conta ativa, o valor e a data efetiva do pagamento.");

        return new CashOperation
        {
            SpaceId = account.SpaceId, Id = Guid.NewGuid(), AccountId = account.Id, Amount = amount,
            Kind = undo ? CashOperationKind.InvoicePaymentUndo : CashOperationKind.InvoicePayment,
            Description = undo ? "Estorno de pagamento de fatura" : "Pagamento de fatura",
            Status = CashStatus.Realized, Competence = date, EffectiveDate = date, RecordedAt = now,
            ActorId = actor, RequestKey = key, RequestHash = hash
        };
    }

    public bool SupportsPartialRefund() => Kind is CashOperationKind.Income or CashOperationKind.Expense;

    public decimal RemainingRefund(decimal returned) => Math.Abs(Amount) - returned;

    public CashOperation Reverse(decimal amount, DateOnly date, string reason, CashRelation relation,
        DateTimeOffset now, Guid actor, Guid key, string hash)
    {
        reason = reason.Trim();
        if (Status != CashStatus.Realized || Kind == CashOperationKind.Opening || IsInvoiceSettlement() ||
            !FinancialAmount.IsValid(amount) || amount <= 0 || reason.Length is 0 or > MaxReasonLength)
            throw new CatalogRuleException("O estorno exige uma movimentação realizada, valor positivo e justificativa.");
        if (relation is not (CashRelation.Refund or CashRelation.Correction or CashRelation.UndoRefund) ||
            (Kind == CashOperationKind.Reversal) != (relation == CashRelation.UndoRefund) ||
            (Kind is CashOperationKind.Transfer or CashOperationKind.Adjustment or CashOperationKind.Reversal) && amount != Math.Abs(Amount))
            throw new CatalogRuleException("Informe um estorno compatível com a movimentação original.");

        return new CashOperation
        {
            SpaceId = SpaceId, Id = Guid.NewGuid(), AccountId = AccountId, DestinationId = DestinationId,
            CategoryId = CategoryId, Kind = CashOperationKind.Reversal, Status = CashStatus.Realized,
            RelatedOperationId = Id, Relation = relation, Amount = amount, Fee = Fee,
            Competence = relation == CashRelation.Correction ? Competence : date, EffectiveDate = date,
            Description = relation == CashRelation.Correction ? "Estorno por correção" : "Estorno",
            Notes = reason, Reason = reason, ActorId = actor, RecordedAt = now, RequestKey = key, RequestHash = hash
        };
    }

    private void Apply(CashEntry entry)
    {
        Kind = entry.Kind;
        AccountId = entry.AccountId;
        DestinationId = entry.DestinationId;
        CategoryId = entry.CategoryId;
        Description = entry.Description;
        Amount = entry.Amount;
        Fee = entry.Fee;
        Competence = entry.Competence;
        DueDate = entry.DueDate;
        Notes = entry.Notes;
        Reason = entry.Kind == CashOperationKind.Adjustment ? entry.Notes : null;
    }
}

public sealed class CashMovement
{
    public Guid SpaceId { get; private set; }
    public Guid Id { get; private set; }
    public Guid OperationId { get; private set; }
    public Guid AccountId { get; private set; }
    public short Line { get; private set; }
    public decimal Amount { get; private set; }
    public DateOnly EffectiveDate { get; private set; }

    private CashMovement() { }

    public static CashMovement? FromOperation(CashOperation operation) => CashPosting.Calculate(operation).SingleOrDefault();

    internal static CashMovement Create(CashOperation operation, Guid accountId, short line, decimal amount) => new()
    {
        SpaceId = operation.SpaceId, Id = Guid.NewGuid(), OperationId = operation.Id, AccountId = accountId,
        Line = line, Amount = amount, EffectiveDate = operation.EffectiveDate!.Value
    };
}

public static class CashPosting
{
    public static IReadOnlyList<CashMovement> Calculate(CashOperation operation)
    {
        if (operation.Status != CashStatus.Realized || operation.Amount == 0)
            return [];

        var account = operation.AccountId;
        return operation.Kind switch
        {
            CashOperationKind.Opening or CashOperationKind.Adjustment or CashOperationKind.Income or CashOperationKind.InvoicePaymentUndo =>
                [CashMovement.Create(operation, account, 1, operation.Amount)],
            CashOperationKind.Expense or CashOperationKind.InvoicePayment => [CashMovement.Create(operation, account, 1, -operation.Amount)],
            CashOperationKind.Transfer => Transfer(operation),
            _ => throw new CatalogRuleException("O estorno exige os movimentos da operação original.")
        };
    }

    public static IReadOnlyList<CashMovement> Invert(CashOperation reversal, IReadOnlyList<CashMovement> original)
    {
        if (original.Count == 0)
            throw new CatalogRuleException("A movimentação original não tem componentes de caixa para estornar.");
        if (original.Count == 1 && original[0].Line == 1)
        {
            var line = original[0];
            var amount = line.Amount > 0 ? -reversal.Amount : reversal.Amount;
            return [CashMovement.Create(reversal, line.AccountId, 1, amount)];
        }

        return original.Select(line => CashMovement.Create(reversal, line.AccountId, line.Line, -line.Amount)).ToArray();
    }

    public static bool Fits(decimal balance, IEnumerable<CashMovement> changes) =>
        FinancialAmount.IsValid(balance + changes.Sum(change => change.Amount));

    private static IReadOnlyList<CashMovement> Transfer(CashOperation operation)
    {
        var lines = new List<CashMovement>
        {
            CashMovement.Create(operation, operation.AccountId, 1, -operation.Amount),
            CashMovement.Create(operation, operation.DestinationId!.Value, 2, operation.Amount)
        };
        if (operation.Fee > 0)
            lines.Add(CashMovement.Create(operation, operation.AccountId, 3, -operation.Fee));
        return lines;
    }
}
