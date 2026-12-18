using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Domain.Spaces;
using CuidadosFinanceiros.Infrastructure.Finance;
using CuidadosFinanceiros.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace CuidadosFinanceiros.Infrastructure.Persistence;

internal static class RecurringMapping
{
    internal static void Register(ModelBuilder builder)
    {
        builder.Entity<RecurringSeries>(series =>
        {
            series.ToTable("serie_recorrente", table =>
            {
                table.HasCheckConstraint("ck_serie_estado", "(situacao = 1 AND suspensa_desde IS NULL) OR " +
                    "(situacao IN (2, 3) AND suspensa_desde IS NOT NULL)");
                table.HasCheckConstraint("ck_serie_tipo", "tipo IN (1, 2, 3)");
                table.HasCheckConstraint("ck_serie_sequencia", "proxima_sequencia >= 0 AND versao >= 0");
            });
            series.HasKey(s => new { s.SpaceId, s.Id });
            series.Property(s => s.SpaceId).HasColumnName("espaco_id");
            series.Property(s => s.Id).HasColumnName("id");
            series.Property(s => s.ActorId).HasColumnName("autor_id");
            series.Property(s => s.Kind).HasColumnName("tipo");
            series.Property(s => s.RequestHash).HasColumnName("hash_solicitacao").HasMaxLength(64);
            series.Property(s => s.State).HasColumnName("situacao");
            series.Property(s => s.NextOrdinal).HasColumnName("proxima_sequencia");
            series.Property(s => s.NextDate).HasColumnName("proxima_data");
            series.Property(s => s.StoppedFrom).HasColumnName("suspensa_desde");
            series.Property(s => s.LastProcessedAt).HasColumnName("processada_em");
            series.Property(s => s.Version).HasColumnName("versao");
            series.HasOne<FinancialSpace>().WithMany().HasForeignKey(s => s.SpaceId).OnDelete(DeleteBehavior.Restrict);
            series.HasOne<ApplicationUser>().WithMany().HasForeignKey(s => s.ActorId).OnDelete(DeleteBehavior.Restrict);
            series.HasIndex(s => new { s.SpaceId, s.NextDate }).HasFilter("proxima_data IS NOT NULL");
        });

        builder.Entity<RecurrenceRevision>(revision =>
        {
            revision.ToTable("versao_serie", table =>
            {
                table.HasCheckConstraint("ck_versao_serie_valor", "valor > 0");
                table.HasCheckConstraint("ck_versao_serie_origem", "(conta_id IS NULL) <> (cartao_id IS NULL)");
                table.HasCheckConstraint("ck_versao_serie_calendario",
                    "sequencia_inicial >= 0 AND (data_final IS NULL OR data_final >= data_inicial) AND " +
                    "(quantidade IS NULL OR quantidade > 0) AND (dia_ancora IS NULL OR dia_ancora BETWEEN 1 AND 31) AND " +
                    "((frequencia BETWEEN 1 AND 7 AND intervalo IS NULL) OR " +
                    "(frequencia IN (8, 9) AND intervalo IS NOT NULL AND intervalo > 0))");
            });
            revision.HasKey(r => new { r.SpaceId, r.SeriesId, r.Id });
            revision.Property(r => r.SpaceId).HasColumnName("espaco_id");
            revision.Property(r => r.SeriesId).HasColumnName("serie_id");
            revision.Property(r => r.Id).HasColumnName("id");
            revision.Property(r => r.ActorId).HasColumnName("autor_id");
            revision.Property(r => r.FromOrdinal).HasColumnName("sequencia_inicial");
            revision.Property(r => r.RestatedAtVersion).HasColumnName("substituida_na_versao");
            revision.Property(r => r.Subscription).HasColumnName("assinatura");
            revision.Property(r => r.Description).HasColumnName("descricao").HasMaxLength(CashOperation.MaxDescriptionLength);
            revision.Property(r => r.Amount).HasColumnName("valor").HasPrecision(19, 2);
            revision.Property(r => r.CategoryId).HasColumnName("categoria_id");
            revision.Property(r => r.AccountId).HasColumnName("conta_id");
            revision.Property(r => r.CardId).HasColumnName("cartao_id");
            revision.Property(r => r.Start).HasColumnName("data_inicial");
            revision.Property(r => r.End).HasColumnName("data_final");
            revision.Property(r => r.Count).HasColumnName("quantidade");
            revision.Property(r => r.Frequency).HasColumnName("frequencia");
            revision.Property(r => r.Interval).HasColumnName("intervalo");
            revision.Property(r => r.AnchorDay).HasColumnName("dia_ancora");
            revision.HasOne<RecurringSeries>().WithMany().HasForeignKey(r => new { r.SpaceId, r.SeriesId }).OnDelete(DeleteBehavior.Restrict);
            revision.HasOne<FinancialAccount>().WithMany().HasForeignKey(r => new { r.SpaceId, r.AccountId }).OnDelete(DeleteBehavior.Restrict);
            revision.HasOne<FinancialCategory>().WithMany().HasForeignKey(r => new { r.SpaceId, r.CategoryId }).OnDelete(DeleteBehavior.Restrict);
            revision.HasOne<CreditCard>().WithMany().HasForeignKey(r => new { r.SpaceId, r.CardId }).OnDelete(DeleteBehavior.Restrict);
            revision.HasOne<ApplicationUser>().WithMany().HasForeignKey(r => r.ActorId).OnDelete(DeleteBehavior.Restrict);
            revision.HasIndex(r => new { r.SpaceId, r.SeriesId, r.FromOrdinal }).IsUnique()
                .HasFilter("substituida_na_versao IS NULL");
        });

        builder.Entity<RecurrenceOccurrence>(occurrence =>
        {
            occurrence.ToTable("ocorrencia_recorrente", table =>
            {
                table.HasCheckConstraint("ck_ocorrencia_sequencia", "sequencia >= 0 AND versao >= 0");
                table.HasCheckConstraint("ck_ocorrencia_valor", "valor > 0");
                table.HasCheckConstraint("ck_ocorrencia_vinculo", "(operacao_id IS NULL OR compra_id IS NULL) AND " +
                    "((operacao_id IS NULL) = (versao_operacao IS NULL))");
                table.HasCheckConstraint("ck_ocorrencia_excecao", "NOT pulada OR (manual AND compra_id IS NULL)");
            });
            occurrence.HasKey(o => new { o.SpaceId, o.SeriesId, o.Ordinal });
            occurrence.Property(o => o.SpaceId).HasColumnName("espaco_id");
            occurrence.Property(o => o.SeriesId).HasColumnName("serie_id");
            occurrence.Property(o => o.Ordinal).HasColumnName("sequencia");
            occurrence.Property(o => o.RevisionId).HasColumnName("versao_serie_id");
            occurrence.Property(o => o.ScheduledDate).HasColumnName("data_programada");
            occurrence.Property(o => o.ExpectedDate).HasColumnName("data_prevista");
            occurrence.Property(o => o.Amount).HasColumnName("valor").HasPrecision(19, 2);
            occurrence.Property(o => o.Suppressed).HasColumnName("suspensa");
            occurrence.Property(o => o.Manual).HasColumnName("manual");
            occurrence.Property(o => o.Skipped).HasColumnName("pulada");
            occurrence.Property(o => o.CashId).HasColumnName("operacao_id");
            occurrence.Property(o => o.CashVersion).HasColumnName("versao_operacao");
            occurrence.Property(o => o.PurchaseId).HasColumnName("compra_id");
            occurrence.Property(o => o.Version).HasColumnName("versao");
            occurrence.HasOne<RecurrenceRevision>().WithMany().HasForeignKey(o => new { o.SpaceId, o.SeriesId, o.RevisionId })
                .OnDelete(DeleteBehavior.Restrict);
            occurrence.HasOne<CashOperation>().WithMany().HasForeignKey(o => new { o.SpaceId, o.CashId }).OnDelete(DeleteBehavior.Restrict);
            occurrence.HasOne<CardPurchase>().WithMany().HasForeignKey(o => new { o.SpaceId, o.PurchaseId }).OnDelete(DeleteBehavior.Restrict);
            occurrence.HasIndex(o => new { o.SpaceId, o.CashId }).IsUnique();
            occurrence.HasIndex(o => new { o.SpaceId, o.PurchaseId }).IsUnique();
            occurrence.HasIndex(o => new { o.SpaceId, o.ExpectedDate })
                .HasFilter("operacao_id IS NULL AND compra_id IS NULL AND NOT pulada AND NOT suspensa");
        });
    }
}
