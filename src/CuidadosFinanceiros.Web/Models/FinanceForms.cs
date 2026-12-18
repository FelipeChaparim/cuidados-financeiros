using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Domain.Spaces;
using CuidadosFinanceiros.Infrastructure.Finance;
using CuidadosFinanceiros.Infrastructure.Spaces;

namespace CuidadosFinanceiros.Web.Models;

public sealed record CatalogSpace(Guid UserId, SpaceSummary Space)
{
    public Guid Id => Space.Id;
    public bool CanWrite => SpaceMembership.RoleAllows(Space.Role, SpacePermission.Write);
    public WorkspaceContext Workspace(string section) => new(WorkspaceNavigation.Find(section)!, Space.Name, Space.Id);
}

public sealed class AccountForm
{
    [Display(Name = "Nome"), Required(ErrorMessage = "Informe o nome.")]
    [StringLength(CatalogName.MaxLength, ErrorMessage = "Informe até 80 caracteres no nome.")]
    public string Name { get; set; } = "";

    [Display(Name = "Tipo de conta"), EnumDataType(typeof(AccountKind), ErrorMessage = "Selecione um tipo de conta válido.")]
    public AccountKind Kind { get; set; } = AccountKind.Checking;

    [Display(Name = "Instituição (opcional)")]
    [StringLength(FinancialAccount.MaxInstitutionLength, ErrorMessage = "Informe até 100 caracteres para a instituição.")]
    public string? Institution { get; set; }

    [Display(Name = "Cor"), EnumDataType(typeof(FinanceColor), ErrorMessage = "Selecione uma cor válida.")]
    public FinanceColor Color { get; set; } = FinanceColor.Green;

    [Display(Name = "Ícone"), EnumDataType(typeof(FinanceIcon), ErrorMessage = "Selecione um ícone válido.")]
    public FinanceIcon Icon { get; set; } = FinanceIcon.Wallet;

    [Display(Name = "Saldo inicial (R$)")]
    public string? OpeningBalance { get; set; }

    [Display(Name = "Data de abertura"), DataType(DataType.Date)]
    public DateOnly? OpeningDate { get; set; }

    public Guid RequestKey { get; set; }

    public AccountProfile Profile() => new(Name, Kind, Institution, Color, Icon);
}

public sealed class AdjustmentForm
{
    [Display(Name = "Diferença (R$)"), Required(ErrorMessage = "Informe a diferença de saldo.")]
    public string Difference { get; set; } = "";

    [Display(Name = "Justificativa"), Required(ErrorMessage = "Informe o motivo do ajuste.")]
    [StringLength(CashOperation.MaxReasonLength, ErrorMessage = "Informe até 250 caracteres para a justificativa.")]
    public string Reason { get; set; } = "";

    [Display(Name = "Data efetiva"), DataType(DataType.Date), Required(ErrorMessage = "Informe a data efetiva.")]
    public DateOnly? Date { get; set; }

    public Guid RequestKey { get; set; }
}

public sealed class CategoryForm
{
    [Display(Name = "Nome"), Required(ErrorMessage = "Informe o nome.")]
    [StringLength(CatalogName.MaxLength, ErrorMessage = "Informe até 80 caracteres no nome.")]
    public string Name { get; set; } = "";

    [Display(Name = "Classificação"), EnumDataType(typeof(CategoryKind), ErrorMessage = "Selecione receita ou despesa.")]
    public CategoryKind Kind { get; set; } = CategoryKind.Expense;

    [Display(Name = "Categoria principal")]
    public Guid? ParentId { get; set; }

    [Display(Name = "Cor"), EnumDataType(typeof(FinanceColor), ErrorMessage = "Selecione uma cor válida.")]
    public FinanceColor Color { get; set; } = FinanceColor.Green;

    [Display(Name = "Ícone"), EnumDataType(typeof(FinanceIcon), ErrorMessage = "Selecione um ícone válido.")]
    public FinanceIcon Icon { get; set; } = FinanceIcon.Tag;

    [Display(Name = "Essencialidade (apenas despesas)")]
    public bool? IsEssential { get; set; }

    public CategoryProfile Profile() => new(Name, Kind, ParentId, Color, Icon, IsEssential);
}

public sealed record AccountsPage(CatalogSpace Context, IReadOnlyList<AccountSummary> Accounts)
{
    public decimal Consolidated => Accounts.Where(account => !account.Archived).Sum(account => account.Balance);
}

public sealed record AccountPage(CatalogSpace Context, AccountDetails Details);
public sealed record AccountFormPage(CatalogSpace Context, AccountForm Form, Guid? Id, DateOnly Today);
public sealed record AdjustmentPage(CatalogSpace Context, AccountDetails Details, AdjustmentForm Form, DateOnly Today);
public sealed record CategoriesPage(CatalogSpace Context, IReadOnlyList<CategorySummary> Categories);
public sealed record CategoryFormPage(CatalogSpace Context, CategoryForm Form, Guid? Id, IReadOnlyList<CategorySummary> Parents);
public sealed record CatalogArchivePage(CatalogSpace Context, string Section, Guid Id, string Name, string Title, string Message, string? BackUrl);
public sealed record FinanceMark(FinanceColor Color, FinanceIcon Icon);
public sealed record CategoryRow(CatalogSpace Context, CategorySummary Category);

public static partial class FinanceUi
{
    private static readonly CultureInfo BrazilianCulture = CultureInfo.GetCultureInfo("pt-BR");

    public static string Currency(decimal amount) => amount.ToString("C", BrazilianCulture);

    public static bool TryMoney(string? input, out decimal amount)
    {
        amount = 0;
        input = input?.Trim();
        if (input?.StartsWith('−') == true)
            input = "-" + input[1..];
        return input is { Length: > 0 and <= 30 } && MoneyPattern().IsMatch(input) &&
            decimal.TryParse(input, NumberStyles.AllowLeadingSign | NumberStyles.AllowThousands | NumberStyles.AllowDecimalPoint,
                BrazilianCulture, out amount) && FinancialAmount.IsValid(amount);
    }

    public static string Label<T>(T value) where T : struct, Enum =>
        typeof(T).GetField(value.ToString())?.GetCustomAttribute<DisplayAttribute>()?.Name ?? value.ToString();

    public static string Icon(FinanceIcon icon) => icon switch
    {
        FinanceIcon.Card => "card",
        FinanceIcon.Cash => "cash",
        FinanceIcon.Tag => "tag",
        FinanceIcon.Home => "home",
        FinanceIcon.Basket => "basket",
        FinanceIcon.Transport => "arrows",
        FinanceIcon.Health => "health",
        FinanceIcon.Income => "incoming",
        FinanceIcon.Target => "target",
        _ => "wallet"
    };

    public static string BalanceTone(decimal amount) => amount switch
    {
        > 0 => "text-positive",
        < 0 => "text-negative",
        _ => ""
    };

    [GeneratedRegex(@"^[+-]?(?:[0-9]+|[1-9][0-9]{0,2}(?:\.[0-9]{3})+)(?:,[0-9]{1,2})?$")]
    private static partial Regex MoneyPattern();
}
