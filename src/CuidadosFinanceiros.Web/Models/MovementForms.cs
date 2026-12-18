using System.ComponentModel.DataAnnotations;
using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Infrastructure.Finance;
using Microsoft.AspNetCore.Mvc;

namespace CuidadosFinanceiros.Web.Models;

public sealed class MovementForm
{
    [Display(Name = "Tipo"), EnumDataType(typeof(CashOperationKind), ErrorMessage = "Selecione um tipo válido.")]
    public CashOperationKind Kind { get; set; } = CashOperationKind.Expense;

    [Display(Name = "Situação"), EnumDataType(typeof(CashStatus), ErrorMessage = "Selecione uma situação válida.")]
    public CashStatus Status { get; set; } = CashStatus.Pending;

    [Display(Name = "Descrição"), Required(ErrorMessage = "Informe a descrição.")]
    [StringLength(CashOperation.MaxDescriptionLength, ErrorMessage = "Informe até 120 caracteres.")]
    public string Description { get; set; } = "";

    [Display(Name = "Valor (R$)"), Required(ErrorMessage = "Informe o valor.")]
    public string Amount { get; set; } = "";

    [Display(Name = "Tarifa opcional (R$)")]
    public string? Fee { get; set; }

    [Display(Name = "Conta financeira"), Required(ErrorMessage = "Selecione a conta.")]
    public Guid? AccountId { get; set; }

    [Display(Name = "Conta de destino")]
    public Guid? DestinationId { get; set; }

    [Display(Name = "Categoria ou subcategoria")]
    public Guid? CategoryId { get; set; }

    [Display(Name = "Competência"), DataType(DataType.Date), Required(ErrorMessage = "Informe a competência.")]
    public DateOnly? Competence { get; set; }

    [Display(Name = "Vencimento"), DataType(DataType.Date)]
    public DateOnly? DueDate { get; set; }

    [Display(Name = "Data efetiva"), DataType(DataType.Date)]
    public DateOnly? EffectiveDate { get; set; }

    [Display(Name = "Observações ou justificativa do ajuste")]
    [StringLength(CashOperation.MaxNotesLength, ErrorMessage = "Informe até 500 caracteres.")]
    public string? Notes { get; set; }

    [Display(Name = "Confirmo a inclusão mesmo se houver um lançamento semelhante")]
    public bool AllowSimilar { get; set; }

    public Guid RequestKey { get; set; }
    public int Version { get; set; }

    public CashEntry ToEntry(decimal amount, decimal fee) =>
        new(Kind, AccountId!.Value, DestinationId, CategoryId, Description, amount, fee, Competence!.Value, DueDate, Notes);
}

public sealed class MovementActionForm
{
    [Display(Name = "Valor (R$)")]
    public string? Amount { get; set; }

    [Display(Name = "Data efetiva"), DataType(DataType.Date)]
    public DateOnly? Date { get; set; }

    [Display(Name = "Justificativa")]
    [StringLength(CashOperation.MaxReasonLength, ErrorMessage = "Informe até 250 caracteres.")]
    public string? Reason { get; set; }

    public Guid RequestKey { get; set; }
    public int Version { get; set; }
}

public sealed class MovementSearch
{
    [FromQuery(Name = "busca")] public string? Text { get; set; }
    [FromQuery(Name = "tipo")] public CashOperationKind? Kind { get; set; }
    [FromQuery(Name = "situacao")] public CashStatus? Status { get; set; }
    [FromQuery(Name = "conta")] public Guid? AccountId { get; set; }
    [FromQuery(Name = "categoria")] public Guid? CategoryId { get; set; }
    [FromQuery(Name = "de")] public DateOnly? From { get; set; }
    [FromQuery(Name = "ate")] public DateOnly? To { get; set; }
    [FromQuery(Name = "ordem")] public MovementOrder Order { get; set; }
    [FromQuery(Name = "pagina")] public int Page { get; set; }

    public MovementFilter ToFilter() => new(Text, Kind, Status, AccountId, CategoryId, From, To, Order, Page);
}

public sealed record MovementsPage(CatalogSpace Context, MovementSearch Search, MovementList List, MovementOptions Options);
public sealed record MovementEditor(CatalogSpace Context, MovementForm Form, MovementOptions Options, Guid? Id, CashStatus? ExistingStatus);
public sealed record MovementPage(CatalogSpace Context, MovementDetails Details);
public sealed record MovementCommandPage(CatalogSpace Context, MovementDetails Details, string Action, MovementActionForm Form);
