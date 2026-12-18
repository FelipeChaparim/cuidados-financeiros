using System.Globalization;

namespace CuidadosFinanceiros.Web.Models;

public sealed record DemoPeriod(string Key, string Label, string ShortName, int Month, decimal Balance,
    decimal Income, decimal Expenses, decimal[] Trend);

public sealed record DemoMovement(string Name, string Category, string Account, int Day, decimal Amount, string Icon);

public sealed record DemoPage(WorkspaceLink Section, DemoPeriod Period, string Search, string Kind, int Page,
    int Count, IReadOnlyList<DemoMovement> Movements)
{
    public const int PageSize = 6;
    public DateOnly Date(int day) => new(2026, Period.Month, day);
}

public static class DemoCatalog
{
    private static readonly CultureInfo BrazilianCulture = CultureInfo.GetCultureInfo("pt-BR");

    public static IReadOnlyList<DemoPeriod> Periods { get; } = Array.AsReadOnly<DemoPeriod>(
    [
        new("2026-10", "Outubro de 2026", "out", 10, 10960.20m, 6750m, 3390.24m, [8400, 9415, 9110, 10842, 10350, 10960.20m]),
        new("2026-11", "Novembro de 2026", "nov", 11, 12480.60m, 7840m, 4320.75m, [8900, 10545, 10230, 11820, 11320, 12480.60m]),
        new("2026-12", "Dezembro de 2026", "dez", 12, 13824.10m, 8100m, 3950.50m, [10150, 11410, 11280, 12654, 12360, 13824.10m])
    ]);

    public static IReadOnlyList<ProgressDisplay> Budgets { get; } = Array.AsReadOnly<ProgressDisplay>(
    [
        new("Alimentação", "R$ 920 de R$ 1.200", "77% do limite", 77),
        new("Transporte", "R$ 360 de R$ 650", "55% do limite", 55),
        new("Lazer", "R$ 380 de R$ 420", "90% do limite", 90, "warning")
    ]);

    public static IReadOnlyList<ProgressDisplay> Goals { get; } = Array.AsReadOnly<ProgressDisplay>(
    [
        new("Reserva de emergência", "R$ 7.500 de R$ 12.000", "63% da meta", 63),
        new("Viagem em família", "R$ 2.400 de R$ 6.000", "40% da meta", 40),
        new("Troca de notebook", "R$ 1.250 de R$ 3.000", "42% da meta", 42)
    ]);

    public static IReadOnlyList<MetricCard> Accounts { get; } = Array.AsReadOnly<MetricCard>(
    [
        new("Conta principal", "R$ 7.120,60", "Conta corrente", "wallet"),
        new("Reserva", "R$ 4.900,00", "Poupança", "target"),
        new("Carteira digital", "R$ 460,00", "Carteira", "wallet")
    ]);

    public static IReadOnlyList<ProgressDisplay> Cards { get; } = Array.AsReadOnly<ProgressDisplay>(
    [
        new("Cartão do dia a dia · 4182", "R$ 1.240 de R$ 5.000", "25% do limite", 25),
        new("Cartão da família · 7623", "R$ 890 de R$ 3.000", "30% do limite", 30)
    ]);

    private static readonly DemoMovement[] Movements =
    [
        new("Supermercado Vila", "Alimentação", "Conta principal", 28, -286.47m, "basket"),
        new("Salário mensal", "Receita", "Conta principal", 27, 6840m, "incoming"),
        new("Internet residencial", "Moradia", "Conta principal", 25, -119.90m, "wifi"),
        new("Café do bairro", "Alimentação", "Carteira digital", 23, -38.50m, "coffee"),
        new("Projeto de revisão", "Receita extra", "Conta principal", 21, 1000m, "incoming"),
        new("Combustível", "Transporte", "Conta principal", 19, -190m, "arrows"),
        new("Cinema", "Lazer", "Carteira digital", 16, -72m, "ticket"),
        new("Conta de energia", "Moradia", "Conta principal", 12, -180.20m, "bolt"),
        new("Padaria Aurora", "Alimentação", "Carteira digital", 8, -34.60m, "basket"),
        new("Passe mensal", "Transporte", "Conta principal", 4, -170m, "arrows"),
        new("Condomínio", "Moradia", "Conta principal", 3, -629.08m, "wallet"),
        new("Aluguel do mês", "Moradia", "Conta principal", 2, -2600m, "wallet")
    ];

    public static DemoPage Create(WorkspaceLink section, string? period, string? search, string? kind, int page)
    {
        var selected = Periods.FirstOrDefault(item => item.Key == period) ?? Periods[1];
        search = search?.Trim() ?? "";
        search = search[..Math.Min(search.Length, 80)];
        kind = kind is "receita" or "despesa" ? kind : "";
        var examples = Movements.Select(row => ForPeriod(row, selected.Key));
        var rows = section.Key == "movimentacoes"
            ? examples.Where(row => Matches(row, search, kind)).ToArray()
            : examples.Take(4).ToArray();
        var current = Math.Clamp(page, 1, Math.Max(1, (rows.Length + DemoPage.PageSize - 1) / DemoPage.PageSize));
        return new DemoPage(section, selected, search, kind, current, rows.Length,
            rows.Skip((current - 1) * DemoPage.PageSize).Take(DemoPage.PageSize).ToArray());
    }

    private static DemoMovement ForPeriod(DemoMovement row, string period) => (period, row.Name) switch
    {
        ("2026-10", "Salário mensal") => row with { Amount = 5850m },
        ("2026-10", "Projeto de revisão") => row with { Amount = 900m },
        ("2026-10", "Condomínio") => row with { Amount = -548.57m },
        ("2026-10", "Aluguel do mês") => row with { Amount = -1750m },
        ("2026-12", "Salário mensal") => row with { Amount = 7000m },
        ("2026-12", "Projeto de revisão") => row with { Amount = 1100m },
        ("2026-12", "Condomínio") => row with { Amount = -608.83m },
        ("2026-12", "Aluguel do mês") => row with { Amount = -2250m },
        _ => row
    };

    private static bool Matches(DemoMovement row, string search, string kind)
    {
        var correctKind = kind switch { "receita" => row.Amount > 0, "despesa" => row.Amount < 0, _ => true };
        return correctKind && (row.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase) ||
            row.Category.Contains(search, StringComparison.CurrentCultureIgnoreCase) ||
            row.Account.Contains(search, StringComparison.CurrentCultureIgnoreCase));
    }

    public static string Currency(decimal value) => value.ToString("C", BrazilianCulture);
}
