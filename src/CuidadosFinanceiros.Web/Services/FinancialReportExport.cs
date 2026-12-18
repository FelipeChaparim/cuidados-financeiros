using System.Globalization;
using System.Text;
using CuidadosFinanceiros.Infrastructure.Finance;
using CuidadosFinanceiros.Web.Models;

namespace CuidadosFinanceiros.Web.Services;

public static class FinancialReportExport
{
    private static readonly CultureInfo Brazilian = CultureInfo.GetCultureInfo("pt-BR");

    public static byte[] Csv(FinancialReport report, ReportExportSection section)
    {
        var sheet = Sheets(report).Single(tab => tab.Section == section);
        using var data = new MemoryStream();
        using (var writer = new StreamWriter(data, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), leaveOpen: true))
        {
            writer.NewLine = "\r\n";
            WriteCsvRow(writer, sheet.Headers.Select(Text));
            foreach (var row in sheet.Rows) WriteCsvRow(writer, row);
        }
        return data.ToArray();
    }

    public static byte[] Excel(FinancialReport report) => ReportWorkbook.Write(Sheets(report));

    private static void WriteCsvRow(StreamWriter writer, IEnumerable<ReportCell> cells)
    {
        var delimiter = "";
        foreach (var cell in cells)
        {
            writer.Write(delimiter);
            var text = cell.Style == ReportCellStyle.Text ? SafeCsvText(cell.Display) : cell.Display;
            writer.Write('"');
            writer.Write(text.Replace("\"", "\"\""));
            writer.Write('"');
            delimiter = ";";
        }
        writer.WriteLine();
    }

    private static string SafeCsvText(string value)
    {
        var first = value.AsSpan();
        while (!first.IsEmpty && (char.IsWhiteSpace(first[0]) ||
            char.GetUnicodeCategory(first[0]) is UnicodeCategory.Control or UnicodeCategory.Format))
        {
            if (first[0] is '\t' or '\r' or '\n') return "'" + value;
            first = first[1..];
        }
        return !first.IsEmpty && first[0] is '=' or '+' or '-' or '@' or '＝' or '＋' or '－' or '＠'
            ? "'" + value : value;
    }

    private static ReportSheet[] Sheets(FinancialReport report)
    {
        var labels = new ReportLabels(report.Options);
        var filter = report.Filter;
        var periods = new[] { "Período", "Receitas realizadas", "Despesas realizadas", "Resultado", "Receitas previstas",
            "Despesas previstas", "Taxa de economia", "Comprometimento da renda", "Limite de orçamento", "Variação de caixa" };
        return
        [
            new(ReportExportSection.Criteria, "Critérios", ["Critério", "Valor"], new ReportCell[][]
            {
                [Text("Espaço"), Text(report.Space.Name)],
                [Text("Regime"), Text(FinanceUi.Label(filter.Basis))],
                [Text("De"), Date(filter.From!.Value)], [Text("Até"), Date(filter.To!.Value)],
                [Text("Conta"), Text(filter.AccountId == null ? "Todas" : labels.Account(filter.AccountId))],
                [Text("Cartão"), Text(filter.CardId == null ? "Todos" : labels.Card(filter.CardId))],
                [Text("Categoria"), Text(filter.CategoryId == null ? "Todas" : labels.Category(filter.CategoryId))],
                [Text("Situação"), Text(filter.Status is { } status ? FinanceUi.Label(status) : "Todas")],
                [Text("Tipo"), Text(filter.Kind is { } kind ? FinanceUi.Label(kind) : "Todos")],
                [Text("Caixa"), Text("Efetivação das entradas e saídas. Pagamentos líquidos de fatura entram como saídas de cartão.")],
                [Text("Competência"), Text("Data de competência em conta e vencimento das parcelas e estornos no cartão.")],
                [Text("Patrimônio"), Text("Caixa menos dívida líquida de cartões, no recorte das contas e cartões.")],
                [Text("Parcelamentos"), Text("Histórico por vencimento, com situação da parcela e da quitação.")],
                [Text("Valores previstos"), Text(report.ProcessingPending ? "Há recorrências em processamento. Totais previstos parciais." :
                    "Previsões originais preservadas e compromissos em aberto.")],
            }),
            new(ReportExportSection.Entries, "Lançamentos",
                ["Data de referência", "Descrição", "Tipo", "Situação", "Conta", "Cartão", "Categoria", "Valor assinado",
                 "Receita realizada", "Despesa realizada", "Receita prevista", "Despesa prevista"],
                report.Facts.Select(row => new ReportCell[]
                {
                    Date(row.Date), Text(row.Description), Text(FinanceUi.Label(row.Kind)), Text(FinanceUi.Label(row.Scenario)),
                    Text(labels.Account(row.AccountId)), Text(labels.Card(row.CardId)), Text(labels.Category(row.CategoryId)), Money(row.Amount),
                    Money(row.Scenario == ReportScenario.Actual ? row.Income : null), Money(row.Scenario == ReportScenario.Actual ? row.Expense : null),
                    Money(row.Planned ? row.Income : null), Money(row.Planned ? row.Expense : null)
                })),
            new(ReportExportSection.Monthly, "Comparativo mensal", periods, report.Months.Select(month =>
                Period(month, month.Period.ToString("MM/yyyy", Brazilian), filter.Basis))),
            new(ReportExportSection.Annual, "Comparativo anual", periods, report.Years.Select(year =>
                Period(year, year.Period.Year.ToString(Brazilian), filter.Basis))),
            new(ReportExportSection.Expenses, "Despesas por dimensão", ["Dimensão", "Grupo", "Realizado", "Previsto"],
                report.Expenses.SelectMany(group => group.Rows.Select(row => new ReportCell[]
                { Text(group.Label), Text(row.Label), Money(row.Actual), Money(row.Planned) }))),
            new(ReportExportSection.Positions, "Patrimônio", ["Data da posição", "Caixa realizado", "Dívida líquida dos cartões", "Patrimônio financeiro"],
                report.Positions.Select(row => new ReportCell[] { Date(row.Date), Money(row.Cash), Money(row.CardDebt), Money(row.NetWorth) })),
            new(ReportExportSection.Installments, "Parcelamentos",
                ["Data da compra", "Vencimento", "Compra", "Cartão", "Conta indicada", "Categoria", "Parcela", "Total de parcelas", "Valor", "Situação"],
                report.Installments.Select(row => new ReportCell[]
                {
                    Date(row.PurchaseDate), Date(row.Due), Text(row.Description), Text(labels.Card(row.CardId)),
                    Text(labels.Account(row.AccountId)), Text(labels.Category(row.CategoryId)), Integer(row.Number), Integer(row.Count),
                    Money(row.Amount), Text(row.Cancelled ? "Cancelada" : row.Paid ? "Fatura quitada" : "Fatura em aberto")
                }))
        ];
    }

    private static ReportCell[] Period(ReportPeriod row, string label, AccountingBasis basis) =>
        [Text(label), Money(row.Totals.Income), Money(row.Totals.Expense), Money(row.Totals.Net),
         Money(row.Totals.PlannedIncome), Money(row.Totals.PlannedExpense), Percent(row.Totals.SavingsRate),
         Percent(row.Totals.IncomeCommitment), Money(row.Budget), Money(basis == AccountingBasis.Cash ? row.Totals.CashFlow : null)];
    private static ReportCell Text(string value) => new(value);
    private static ReportCell Money(decimal? value) => new(value?.ToString("0.00", Brazilian) ?? "", value, ReportCellStyle.Money);
    private static ReportCell Percent(decimal? value) => new(value?.ToString("P2", Brazilian) ?? "", value, ReportCellStyle.Percent);
    private static ReportCell Integer(int value) => new(value.ToString(Brazilian), value, ReportCellStyle.Integer);
    private static ReportCell Date(DateOnly value)
    {
        var display = value.ToString("dd/MM/yyyy", Brazilian);
        return value < new DateOnly(1900, 3, 1) ? Text(display) :
            new(display, value.DayNumber - new DateOnly(1899, 12, 30).DayNumber, ReportCellStyle.Date);
    }
}

internal sealed record ReportSheet(ReportExportSection Section, string Name, string[] Headers, IEnumerable<ReportCell[]> Rows);
internal enum ReportCellStyle { Text = 0, Header = 1, Money = 2, Percent = 3, Date = 4, Integer = 5 }
internal readonly record struct ReportCell(string Display, decimal? Number = null, ReportCellStyle Style = ReportCellStyle.Text);
