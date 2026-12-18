namespace CuidadosFinanceiros.Web.Models;

public sealed record WorkspaceLink(string Key, string Label, string Icon, string Group);

public static class WorkspaceNavigation
{
    public const string Overview = "visao-geral";
    public const string Movements = "movimentacoes";
    public const string Accounts = "contas-e-carteiras";
    public const string Cards = "cartoes-de-credito";
    public const string Categories = "categorias";
    public const string Calendar = "calendario";
    public const string Recurrences = "recorrencias";
    public const string Projection = "projecao";
    public const string Budgets = "orcamentos";
    public const string Goals = "metas-financeiras";
    public const string Reports = "relatorios";

    public static IReadOnlyList<WorkspaceLink> Links { get; } = Array.AsReadOnly<WorkspaceLink>(
    [
        new(Overview, "Visão geral", "dashboard", "Financeiro"),
        new(Movements, "Movimentações", "arrows", "Financeiro"),
        new(Accounts, "Contas e carteiras", "wallet", "Financeiro"),
        new(Cards, "Cartões de crédito", "card", "Financeiro"),
        new(Calendar, "Calendário", "calendar", "Planejamento"),
        new(Recurrences, "Recorrências", "repeat", "Planejamento"),
        new(Projection, "Projeção de saldo", "bars", "Planejamento"),
        new(Budgets, "Orçamentos", "pie", "Planejamento"),
        new(Goals, "Metas financeiras", "target", "Planejamento"),
        new(Reports, "Relatórios", "bars", "Gestão"),
        new(Categories, "Categorias", "tag", "Gestão"),
        new("configuracoes", "Configurações", "settings", "Gestão")
    ]);

    public static WorkspaceLink? Find(string key) => Links.FirstOrDefault(link => link.Key == key);
}

public sealed record WorkspaceContext(WorkspaceLink Active, string Name, Guid? SpaceId = null, string? Period = null)
{
    public bool IsDemo => SpaceId is null;
}

public sealed record MetricCard(string Label, string Value, string Note, string Icon, string Tone = "neutral");
public sealed record ProgressDisplay(string Label, string Value, string Detail, int Percent, string Tone = "positive");
public sealed record EmptyState(string Title, string Message, string Icon = "list", string? Action = null, string? Url = null);
public sealed record SimpleTable(string Title, string[] Columns, string[][] Rows);
public sealed record MenuOption(string Label, string? Url, bool Selected);
public sealed record OptionMenu(string Label, string AccessibleName, string Icon, IReadOnlyList<MenuOption> Options);

public sealed record PageNavigation(string AccessibleName, string ItemLabel, int Page, int PageSize, int Count, Func<int, string?> UrlFor)
{
    public int TotalPages => (Count + PageSize - 1) / PageSize;
    public int FirstResult => (Page - 1) * PageSize + 1;
    public int LastResult => Math.Min(Page * PageSize, Count);
}
