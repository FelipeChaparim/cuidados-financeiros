using CuidadosFinanceiros.Infrastructure.Persistence;
using CuidadosFinanceiros.Infrastructure.Finance;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace CuidadosFinanceiros.Web.Services;

public sealed class CardCloseWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<CardCloseWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(5), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try { await CloseAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (PostgresException error) when (error.SqlState == PostgresErrorCodes.UndefinedTable) { }
            catch (Exception error)
            {
                logger.LogWarning("O fechamento automático será tentado novamente. Tipo de falha {FailureType}.", error.GetType().Name);
            }
        }
    }

    private async Task CloseAsync(CancellationToken token)
    {
        await using var lookup = scopes.CreateAsyncScope();
        var database = lookup.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var now = clock.GetUtcNow();
        var utcLimit = DateOnly.FromDateTime(now.UtcDateTime).AddDays(1);
        var candidates = await database.CardInvoices.Where(i => i.ClosedAt == null && i.CloseDate < utcLimit)
            .Select(i => new { i.SpaceId, i.CardId }).Distinct().OrderBy(i => i.SpaceId).ThenBy(i => i.CardId).ToListAsync(token);

        foreach (var candidate in candidates)
        {
            token.ThrowIfCancellationRequested();
            await using var scope = scopes.CreateAsyncScope();
            try
            {
                var billing = scope.ServiceProvider.GetRequiredService<CardBilling>();
                await billing.CloseCardAsync(candidate.SpaceId, candidate.CardId, now, token);
            }
            catch (Exception error) when (!token.IsCancellationRequested)
            {
                logger.LogWarning("O fechamento de um cartão será tentado novamente. Tipo de falha {FailureType}.", error.GetType().Name);
            }
        }
    }
}
