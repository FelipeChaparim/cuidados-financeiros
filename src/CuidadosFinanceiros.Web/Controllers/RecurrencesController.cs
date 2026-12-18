using System.Globalization;
using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Infrastructure.Finance;
using CuidadosFinanceiros.Infrastructure.Spaces;
using CuidadosFinanceiros.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace CuidadosFinanceiros.Web.Controllers;

[Route("espacos/{spaceId:guid}/recorrencias")]
public sealed class RecurrencesController(SpaceAccess access, RecurringEngine engine, RecurringQueries queries,
    MovementQueries movements, CardQueries cards, TimeProvider clock) : CatalogController(access)
{
    [HttpGet("")]
    public async Task<IActionResult> Index([FromRoute] Guid spaceId, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, false, token);
        return context is null ? error! : View(new RecurrencesPage(context, await queries.ListAsync(spaceId, token)));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Details([FromRoute] Guid spaceId, [FromRoute] Guid id, int pagina, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, false, token);
        if (context is null) return error!;
        var summary = await SummaryAsync(spaceId, id, token);
        if (summary is null) return NotFound();
        const int size = 25;
        var count = await queries.OccurrenceCountAsync(spaceId, id, token);
        var page = Math.Clamp(pagina, 1, Math.Max(1, (count + size - 1) / size));
        var rows = await queries.OccurrencesAsync(spaceId, id, (page - 1) * size, size, token);
        var today = Today(context);
        var editable = context.CanWrite && summary.Series.State != RecurrenceState.Cancelled &&
            await queries.EditPointAsync(summary.Series, null, today, token) is not null;
        return View(new RecurrencePage(context, summary, rows, today, page, count, size, editable));
    }

    [HttpGet("nova", Name = "RecurrenceNew")]
    [HttpGet("{id:guid}/futuras/{ordinal:int?}", Name = "RecurrenceFuture")]
    public async Task<IActionResult> Editor([FromRoute] Guid spaceId, [FromRoute] Guid? id, [FromRoute] int? ordinal,
        CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, token);
        if (context is null) return error!;
        var today = Today(context);
        var form = new RecurrenceForm { Start = today, RequestKey = Guid.NewGuid() };
        if (id is { } seriesId)
        {
            var series = await queries.SeriesAsync(spaceId, seriesId, token);
            if (series is null || series.State == RecurrenceState.Cancelled) return NotFound();
            var point = await queries.EditPointAsync(series, ordinal, today, token);
            if (point is null) return NotFound();
            ordinal = point.Ordinal;
            var rule = point.Rule;
            form = new RecurrenceForm
            {
                Version = series.Version, Kind = series.Kind, Subscription = rule.Subscription, Description = rule.Description,
                Amount = Money(rule.Amount), CategoryId = rule.CategoryId, AccountId = rule.AccountId, CardId = rule.CardId,
                Start = point.Date ?? today, End = point.Date is null ? null : rule.End,
                Count = point.Date is null || rule.Count is not { } count ? null : count - (ordinal - rule.FromOrdinal),
                Frequency = rule.Frequency, Interval = rule.Interval
            };
        }
        return await EditorPageAsync(context, id, ordinal, form, token);
    }

    [HttpPost("nova", Name = "RecurrenceCreate")]
    [HttpPost("{id:guid}/futuras/{ordinal:int}", Name = "RecurrenceUpdateFuture")]
    public async Task<IActionResult> Save([FromRoute] Guid spaceId, [FromRoute] Guid? id, [FromRoute] int? ordinal,
        [Bind(Prefix = "Form")] RecurrenceForm form, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, token);
        if (context is null) return error!;
        if (!FinanceUi.TryMoney(form.Amount, out var amount))
            ModelState.AddModelError("Form.Amount", "Informe o valor em reais com até duas casas decimais.");
        if (ModelState.IsValid)
        {
            var result = id is { } seriesId && ordinal is { } from
                ? await engine.EditFutureAsync(context.UserId, spaceId, seriesId, from, form.Version, form.Input(amount), token)
                : await engine.CreateAsync(context.UserId, spaceId, form.RequestKey, form.Input(amount), token);
            if (result.Outcome == CatalogOutcome.Success)
                return RedirectToAction(nameof(Details), new { spaceId, id = result.ResourceId });
            if (Rejection(result) is { } rejected) return rejected;
        }
        if (id is { } existing && await queries.SeriesAsync(spaceId, existing, token) is null) return NotFound();
        return await EditorPageAsync(context, id, ordinal, form, token);
    }

    [HttpGet("{id:guid}/ocorrencias/{ordinal:int}/{mode}")]
    public async Task<IActionResult> Occurrence([FromRoute] Guid spaceId, [FromRoute] Guid id, [FromRoute] int ordinal,
        [FromRoute] string mode, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, token);
        if (context is null) return error!;
        var item = await queries.OccurrenceAsync(spaceId, id, ordinal, token);
        if (item is null || !item.Editable || !AllowedMode(mode, item)) return NotFound();
        var today = Today(context);
        var date = item.Occurrence.ExpectedDate;
        var form = new OccurrenceForm { Version = item.Occurrence.Version, Amount = Money(item.Occurrence.Amount),
            Date = mode == "confirmar" && date > today ? today : date };
        return View(new OccurrenceEditor(context, item, form, mode, today));
    }

    [HttpPost("{id:guid}/ocorrencias/{ordinal:int}/{mode}")]
    public async Task<IActionResult> UpdateOccurrence([FromRoute] Guid spaceId, [FromRoute] Guid id, [FromRoute] int ordinal,
        [FromRoute] string mode, [Bind(Prefix = "Form")] OccurrenceForm form, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, token);
        if (context is null) return error!;
        var item = await queries.OccurrenceAsync(spaceId, id, ordinal, token);
        if (item is null || !AllowedMode(mode, item)) return NotFound();
        var amount = 0m;
        if (mode != "pular")
        {
            if (!FinanceUi.TryMoney(form.Amount, out amount)) ModelState.AddModelError("Form.Amount", "Informe um valor em reais.");
            if (form.Date is null) ModelState.AddModelError("Form.Date", "Informe a data.");
        }
        if (ModelState.IsValid)
        {
            var result = mode == "confirmar"
                ? await engine.ConfirmCardAsync(context.UserId, spaceId, id, ordinal, form.Version, amount, form.Date!.Value, token)
                : await engine.EditOccurrenceAsync(context.UserId, spaceId, id, ordinal, form.Version, amount,
                    form.Date.GetValueOrDefault(), mode == "pular", token);
            if (result.Outcome == CatalogOutcome.Success) return RedirectToAction(nameof(Details), new { spaceId, id });
            if (Rejection(result) is { } rejected) return rejected;
        }
        return View(nameof(Occurrence), new OccurrenceEditor(context, item, form, mode, Today(context)));
    }

    [HttpGet("{id:guid}/situacao/{target}")]
    public async Task<IActionResult> State([FromRoute] Guid spaceId, [FromRoute] Guid id, [FromRoute] string target,
        CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, token);
        if (context is null) return error!;
        var summary = await SummaryAsync(spaceId, id, token);
        var next = Target(target);
        return summary is null || next is null || summary.Series.State == next || summary.Series.State == RecurrenceState.Cancelled
            ? NotFound() : View(new RecurrenceStateReview(context, summary, next.Value, summary.Series.Version));
    }

    [HttpPost("{id:guid}/situacao/{target}")]
    public async Task<IActionResult> SetState([FromRoute] Guid spaceId, [FromRoute] Guid id, [FromRoute] string target,
        [FromForm] int version, CancellationToken token)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, token);
        if (context is null) return error!;
        if (Target(target) is not { } next) return NotFound();
        if (!ModelState.IsValid) return BadRequest();
        var result = await engine.ChangeStateAsync(context.UserId, spaceId, id, version, next, token);
        if (result.Outcome == CatalogOutcome.Success) return RedirectToAction(nameof(Details), new { spaceId, id });
        if (Rejection(result) is { } rejected) return rejected;
        var summary = await SummaryAsync(spaceId, id, token);
        return summary is null ? NotFound() : View(nameof(State), new RecurrenceStateReview(context, summary, next, version));
    }

    private async Task<RecurrenceSummary?> SummaryAsync(Guid space, Guid id, CancellationToken token)
    {
        var series = await queries.SeriesAsync(space, id, token);
        if (series is null) return null;
        var plan = await queries.PlanAsync(space, id, token);
        return new(series, plan[^1]);
    }

    private async Task<IActionResult> EditorPageAsync(CatalogSpace context, Guid? id, int? ordinal, RecurrenceForm form,
        CancellationToken token) => View(nameof(Editor), new RecurrenceEditor(context, id, ordinal, form,
            await cards.AccountsAsync(context.Id, token), (await movements.OptionsAsync(context.Id, token)).Categories.Where(c => !c.Archived).ToArray(),
            await cards.ListAsync(context.Id, token)));

    private static bool AllowedMode(string mode, RecurringOccurrenceView item) =>
        mode is "editar" or "pular" || mode == "confirmar" && item.Rule.CardId is not null;
    private static RecurrenceState? Target(string target) => target switch
    {
        "pausar" => RecurrenceState.Paused, "reativar" => RecurrenceState.Active, "encerrar" => RecurrenceState.Cancelled, _ => null
    };
    private DateOnly Today(CatalogSpace context) => FinancialDates.LocalDate(clock.GetUtcNow(), context.Space.TimeZone);
    private static string Money(decimal amount) => amount.ToString("0.00", CultureInfo.GetCultureInfo("pt-BR"));
}
