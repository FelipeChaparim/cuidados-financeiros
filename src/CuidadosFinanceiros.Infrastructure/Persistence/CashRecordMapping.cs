using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Infrastructure.Finance;
using CuidadosFinanceiros.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace CuidadosFinanceiros.Infrastructure.Persistence;

internal static class CashRecordMapping
{
    internal static void Register(ModelBuilder builder)
    {
        builder.Entity<CashCommandReceipt>(receipt =>
        {
            receipt.ToTable("comando_caixa");
            receipt.HasKey(r => new { r.SpaceId, r.ActorId, r.Key });
            receipt.Property(r => r.SpaceId).HasColumnName("espaco_id");
            receipt.Property(r => r.ActorId).HasColumnName("autor_id");
            receipt.Property(r => r.Key).HasColumnName("chave");
            receipt.Property(r => r.Hash).HasColumnName("hash").HasMaxLength(64);
            receipt.Property(r => r.OperationId).HasColumnName("operacao_id");
            receipt.HasOne<CashOperation>().WithMany().HasForeignKey(r => new { r.SpaceId, r.OperationId }).OnDelete(DeleteBehavior.Restrict);
            receipt.HasOne<ApplicationUser>().WithMany().HasForeignKey(r => r.ActorId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<CashRevision>(revision =>
        {
            revision.ToTable("revisao_caixa");
            revision.HasKey(r => new { r.SpaceId, r.OperationId, r.Version });
            revision.Property(r => r.SpaceId).HasColumnName("espaco_id");
            revision.Property(r => r.OperationId).HasColumnName("operacao_id");
            revision.Property(r => r.Version).HasColumnName("versao");
            revision.Property(r => r.ActorId).HasColumnName("autor_id");
            revision.Property(r => r.RecordedAt).HasColumnName("registrado_em");
            revision.Property(r => r.Snapshot).HasColumnName("anterior").HasColumnType("jsonb");
            revision.Property(r => r.Action).HasColumnName("acao").HasMaxLength(24);
            revision.HasOne<CashOperation>().WithMany().HasForeignKey(r => new { r.SpaceId, r.OperationId }).OnDelete(DeleteBehavior.Restrict);
            revision.HasOne<ApplicationUser>().WithMany().HasForeignKey(r => r.ActorId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
