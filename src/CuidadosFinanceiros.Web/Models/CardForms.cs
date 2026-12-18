using System.ComponentModel.DataAnnotations;
using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Infrastructure.Finance;

namespace CuidadosFinanceiros.Web.Models;

public sealed class CardForm
{
    [Display(Name = "Nome"), Required(ErrorMessage = "Informe o nome do cartão.")]
    [StringLength(CatalogName.MaxLength, ErrorMessage = "Informe até 80 caracteres.")]
    public string Name { get; set; } = "";
    [Display(Name = "Bandeira"), EnumDataType(typeof(CardBrand), ErrorMessage = "Selecione uma bandeira válida.")]
    public CardBrand Brand { get; set; } = CardBrand.Visa;
    [Display(Name = "Limite total (R$)"), Required(ErrorMessage = "Informe o limite total.")]
    public string Limit { get; set; } = "";
    [Display(Name = "Dia de fechamento"), Range(1, 31, ErrorMessage = "Informe um dia de 1 a 31.")]
    public int CloseDay { get; set; } = 15;
    [Display(Name = "Dia de vencimento"), Range(1, 31, ErrorMessage = "Informe um dia de 1 a 31.")]
    public int DueDay { get; set; } = 25;
    [Display(Name = "Conta padrão para pagamento")]
    public Guid? DefaultAccountId { get; set; }
    [Display(Name = "Cor"), EnumDataType(typeof(FinanceColor), ErrorMessage = "Selecione uma cor válida.")]
    public FinanceColor Color { get; set; } = FinanceColor.Green;
    [Display(Name = "Últimos quatro dígitos (opcional)")]
    [RegularExpression("[0-9]{4}", ErrorMessage = "Informe somente os quatro últimos dígitos.")]
    public string? LastFour { get; set; }
    public Guid RequestKey { get; set; }
}

public sealed class PurchaseForm
{
    [Display(Name = "Categoria ou subcategoria"), Required(ErrorMessage = "Selecione a categoria.")]
    public Guid? CategoryId { get; set; }
    [Display(Name = "Descrição"), Required(ErrorMessage = "Informe a descrição.")]
    [StringLength(CashOperation.MaxDescriptionLength, ErrorMessage = "Informe até 120 caracteres.")]
    public string Description { get; set; } = "";
    [Display(Name = "Data original da compra"), DataType(DataType.Date), Required(ErrorMessage = "Informe a data da compra.")]
    public DateOnly? Date { get; set; }
    [Display(Name = "Valor total (R$)"), Required(ErrorMessage = "Informe o valor total.")]
    public string Total { get; set; } = "";
    [Display(Name = "Quantidade de parcelas"), Range(1, CardMath.MaxInstallments, ErrorMessage = "Informe de 1 a 120 parcelas.")]
    public int Installments { get; set; } = 1;
    public Guid RequestKey { get; set; }
}

public sealed class CardActionForm
{
    [Display(Name = "Valor (R$)")] public string? Amount { get; set; }
    [Display(Name = "Data efetiva"), DataType(DataType.Date)] public DateOnly? Date { get; set; }
    [Display(Name = "Conta financeira")] public Guid? AccountId { get; set; }
    [Display(Name = "Justificativa")]
    [StringLength(CashOperation.MaxReasonLength, ErrorMessage = "Informe até 250 caracteres.")]
    public string? Reason { get; set; }
    public Guid? ItemId { get; set; }
    public Guid PaymentOperationId { get; set; }
    public Guid RequestKey { get; set; }
}

public sealed record CardsPage(CatalogSpace Context, IReadOnlyList<CardOverview> Cards);
public sealed record CardPage(CatalogSpace Context, CardDetails Details, DateOnly Today);
public sealed record CardEditor(CatalogSpace Context, Guid? Id, CardForm Form, IReadOnlyList<MovementAccount> Accounts);
public sealed record PurchaseEditor(CatalogSpace Context, CreditCard Card, PurchaseForm Form, DateOnly Today, IReadOnlyList<MovementCategory> Categories);
public sealed record PurchasePage(CatalogSpace Context, PurchaseDetails Details, DateOnly Today);
public sealed record InvoicePage(CatalogSpace Context, InvoiceDetails Details, DateOnly Today);
public sealed record CardActionPage(CatalogSpace Context, CreditCard Card, Guid Id, string Action, bool IsInvoice, string Subtitle,
    CardActionForm Form, IReadOnlyList<MovementAccount> Accounts);
