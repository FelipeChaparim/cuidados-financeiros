using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using CuidadosFinanceiros.Domain.Spaces;
using CuidadosFinanceiros.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CuidadosFinanceiros.Infrastructure.Finance;

public sealed class PlanningWrites(ApplicationDbContext database, CatalogWrites writes)
{
    internal Task<CatalogResult> RunAsync<T>(Guid actor, Guid space, Guid key, T command,
        Func<FinancialSpace, DateTimeOffset, Task<CatalogResult>> run, CancellationToken token) =>
        writes.RunAsync(actor, space, async (financialSpace, now) =>
        {
            if (key == Guid.Empty) return CatalogResult.Invalid("Atualize o formulário e tente novamente.");
            var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(command)));
            var receipt = await database.PlanningReceipts.AsNoTracking().SingleOrDefaultAsync(r =>
                r.SpaceId == space && r.ActorId == actor && r.Key == key, token);
            if (receipt is not null)
                return receipt.Hash == hash ? CatalogResult.Done(receipt.ResultId) : Conflict("Esta solicitação já foi usada com outros dados.");

            var result = await run(financialSpace, now);
            if (result.Outcome == CatalogOutcome.Success)
                database.PlanningReceipts.Add(new PlanningReceipt(space, actor, key, hash, result.ResourceId!.Value));
            return result;
        }, token);

    internal static string Money(decimal value) => value.ToString("G29", CultureInfo.InvariantCulture);
    internal static CatalogResult Conflict(string message) => new(CatalogOutcome.Conflict, Error: message);
}
