using System.ComponentModel.DataAnnotations;
using System.Text;

namespace CuidadosFinanceiros.Domain.Finance;

public sealed class CatalogRuleException(string message) : InvalidOperationException(message);

public enum AccountKind
{
    [Display(Name = "Conta corrente")] Checking = 1,
    [Display(Name = "Conta poupança")] Savings = 2,
    [Display(Name = "Carteira digital")] DigitalWallet = 3,
    [Display(Name = "Dinheiro físico")] Cash = 4,
    [Display(Name = "Outros")] Other = 5
}

public enum CategoryKind
{
    [Display(Name = "Receita")] Income = 1,
    [Display(Name = "Despesa")] Expense = 2
}

public enum FinanceColor
{
    [Display(Name = "Verde")] Green = 1,
    [Display(Name = "Azul")] Blue = 2,
    [Display(Name = "Roxo")] Violet = 3,
    [Display(Name = "Âmbar")] Amber = 4,
    [Display(Name = "Rosa")] Rose = 5,
    [Display(Name = "Cinza")] Slate = 6
}

public enum FinanceIcon
{
    [Display(Name = "Carteira")] Wallet = 1,
    [Display(Name = "Cartão")] Card = 2,
    [Display(Name = "Dinheiro")] Cash = 3,
    [Display(Name = "Etiqueta")] Tag = 4,
    [Display(Name = "Casa")] Home = 5,
    [Display(Name = "Compras")] Basket = 6,
    [Display(Name = "Transporte")] Transport = 7,
    [Display(Name = "Saúde")] Health = 8,
    [Display(Name = "Receita")] Income = 9,
    [Display(Name = "Meta")] Target = 10
}

public static class FinancialAmount
{
    public const decimal Maximum = 99_999_999_999_999_999.99m;

    public static bool IsValid(decimal amount) =>
        amount >= -Maximum && amount <= Maximum && decimal.Round(amount, 2) == amount;
}

public static class CatalogName
{
    public const int MaxLength = 80;
    public const int MaxKeyLength = 240;

    public static string Display(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new CatalogRuleException("Informe um nome.");
        var display = name.Trim().Normalize(NormalizationForm.FormC);
        if (display.Length > MaxLength)
            throw new CatalogRuleException("Informe um nome com até 80 caracteres.");

        return display;
    }

    public static string Key(string name) => string.Join(' ', Display(name)
        .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
}
