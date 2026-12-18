using CuidadosFinanceiros.Infrastructure.Finance;
using CuidadosFinanceiros.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CuidadosFinanceiros.Web.Services;

public sealed class RecurringWorker(IServiceScopeFactory scopes, TimeProvider clock,
    IOptions<RecurringOptions> options, ILogger<RecurringWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(options.Value.PollMinutes), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await ProcessAsync(stoppingToken);
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Falha ao localizar recorrências. Nova tentativa no próximo ciclo. Tipo {ErrorType}.",
                    error.GetType().Name);
            }
        }
    }

    private async Task ProcessAsync(CancellationToken token)
    {
        using var lookup = scopes.CreateScope();
        var database = lookup.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var through = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime).AddDays(options.Value.HorizonDays + 1);
        var spaces = await database.RecurringSeries.AsNoTracking().Where(s => s.NextDate <= through &&
            (s.StoppedFrom == null || s.NextDate < s.StoppedFrom)).Select(s => s.SpaceId).Distinct().ToListAsync(token);
        foreach (var space in spaces)
        {
            using var scope = scopes.CreateScope();
            try
            {
                await scope.ServiceProvider.GetRequiredService<RecurringEngine>().ProcessSpaceAsync(space, token);
            }
            catch (Exception error) when (!token.IsCancellationRequested)
            {
                logger.LogWarning("Falha ao processar recorrências de um espaço. Nova tentativa no próximo ciclo. Tipo {ErrorType}.",
                    error.GetType().Name);
            }
        }
    }
}
