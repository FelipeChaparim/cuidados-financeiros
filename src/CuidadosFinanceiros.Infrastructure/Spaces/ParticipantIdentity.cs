using System.Security.Cryptography;
using CuidadosFinanceiros.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CuidadosFinanceiros.Infrastructure.Spaces;

internal static class ParticipantIdentity
{
    internal static string Label(Guid space, Guid actor, string? name)
    {
        Span<byte> identity = stackalloc byte[32];
        space.TryWriteBytes(identity[..16]);
        actor.TryWriteBytes(identity[16..]);
        var code = Convert.ToHexString(SHA256.HashData(identity).AsSpan(0, 4));
        return string.IsNullOrWhiteSpace(name) ? $"Participante {code}" : $"{name} · {code}";
    }

    internal static async Task<Dictionary<Guid, string>> LabelsAsync(ApplicationDbContext database, Guid space,
        IEnumerable<Guid> actors, CancellationToken token)
    {
        var ids = actors.Distinct().ToArray();
        if (ids.Length == 0) return [];
        var names = await database.Memberships.AsNoTracking().Where(m => m.SpaceId == space && ids.Contains(m.UserId))
            .ToDictionaryAsync(m => m.UserId, m => m.DisplayName, token);
        return ids.ToDictionary(id => id, id => Label(space, id, names.GetValueOrDefault(id)));
    }
}
