using System.ComponentModel.DataAnnotations;
using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Infrastructure.Finance;

namespace CuidadosFinanceiros.Web.Models;

public sealed class RecurrenceForm
{
    public Guid RequestKey { get; set; }
    public int Version { get; set; }
    [Display(Name = "Tipo de lançamento")]
    public RecurrenceKind Kind { get; set; } = RecurrenceKind.Expense;
    [Required(ErrorMessage = "Informe a descrição."), StringLength(CashOperation.MaxDescriptionLength), Display(Name = "Descrição")]
    public string Description { get; set; } = "";
    [Display(Name = "É uma assinatura")]
    public bool Subscription { get; set; }
    [Required(ErrorMessage = "Informe o valor previsto."), Display(Name = "Valor previsto (R$)")]
    public string Amount { get; set; } = "";
    [Required(ErrorMessage = "Selecione uma categoria."), Display(Name = "Categoria ou subcategoria")]
    public Guid? CategoryId { get; set; }
    [Display(Name = "Conta ou carteira")]
    public Guid? AccountId { get; set; }
    [Display(Name = "Cartão de crédito")]
    public Guid? CardId { get; set; }
    [Required(ErrorMessage = "Informe a data inicial."), Display(Name = "Data inicial")]
    public DateOnly? Start { get; set; }
    [Display(Name = "Data final (opcional)")]
    public DateOnly? End { get; set; }
    [Range(1, int.MaxValue, ErrorMessage = "Informe uma quantidade positiva."), Display(Name = "Quantidade de ocorrências (opcional)")]
    public int? Count { get; set; }
    [Display(Name = "Frequência")]
    public RecurrenceFrequency Frequency { get; set; } = RecurrenceFrequency.Monthly;
    [Range(1, int.MaxValue, ErrorMessage = "Informe um intervalo positivo."), Display(Name = "Intervalo personalizado")]
    public int? Interval { get; set; }

    public RecurrenceInput Input(decimal amount) => new(Kind, Subscription, Description, amount, CategoryId!.Value,
        Kind == RecurrenceKind.Card ? null : AccountId, Kind == RecurrenceKind.Card ? CardId : null,
        new RecurringSchedule(Start!.Value, End, Count, Frequency,
            Frequency is RecurrenceFrequency.CustomDays or RecurrenceFrequency.CustomMonths ? Interval : null));
}

public sealed class OccurrenceForm
{
    public int Version { get; set; }
    [Display(Name = "Valor (R$)")]
    public string? Amount { get; set; }
    [Display(Name = "Data")]
    public DateOnly? Date { get; set; }
}

public sealed record RecurrencesPage(CatalogSpace Context, IReadOnlyList<RecurrenceSummary> Items);
public sealed record RecurrencePage(CatalogSpace Context, RecurrenceSummary Summary, IReadOnlyList<RecurringOccurrenceView> Items,
    DateOnly Today, int Page, int Count, int PageSize, bool CanEditFuture);
public sealed record RecurrenceEditor(CatalogSpace Context, Guid? SeriesId, int? Ordinal, RecurrenceForm Form,
    IReadOnlyList<MovementAccount> Accounts, IReadOnlyList<MovementCategory> Categories, IReadOnlyList<CardOverview> Cards);
public sealed record OccurrenceEditor(CatalogSpace Context, RecurringOccurrenceView Item, OccurrenceForm Form,
    string Mode, DateOnly Today);
public sealed record RecurrenceStateReview(CatalogSpace Context, RecurrenceSummary Summary, RecurrenceState Target, int Version);
